using System.IO;
using System.Text.RegularExpressions;
using System.Text.Json;

namespace SentenceGym;

/// <summary>
/// 高频词训练的数据与出题逻辑。
/// 设计要点：词表按频率梯队组织，覆盖率按 Nation 的口语语料曲线插值估算，
/// 出题一律“有语境”（例句挖空 / 易混词辨析），不用裸词卡。
/// </summary>
public static class VocabStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly List<WordBandFile> Bands = LoadBands();
    private static readonly List<ConfusableGroup> Groups = LoadGroups();

    private static readonly Random Rng = new();

    /// <summary>
    /// 可出题的核心词（例句里能找到原形或其屈折形态、语境够完整的词），按梯队分组。
    /// 用 Lazy 而不是字段初始化器：构造过程会用到后面才声明的 Irregular 和变形规则，
    /// 直接写 `= BuildQuizReady()` 会在静态构造阶段拿到 null。
    /// </summary>
    private static readonly Lazy<Dictionary<int, List<CoreWord>>> QuizReadyLazy = new(BuildQuizReady);

    private static Dictionary<int, List<CoreWord>> QuizReady => QuizReadyLazy.Value;

    /// <summary>
    /// 入门课程用词：可出题词按梯队顺序取前 1000 个（100 课 × 10 词）。
    /// 只要这里不变，课号对应的词就固定，换电脑也能重建出同一套课程。
    /// </summary>
    private static readonly Lazy<List<CoreWord>> CourseWordsLazy = new(() =>
        QuizReady.Where(pair => pair.Key <= 3)   // 入门课程只取高频三档，四级是另一条轨道
                 .OrderBy(pair => pair.Key)
                 .SelectMany(pair => pair.Value)
                 .Take(1000)
                 .ToList());

    public static IReadOnlyList<CoreWord> CourseWords => CourseWordsLazy.Value;

    /// <summary>生活场景轨道：第 2 档“生活词”，够撑起日常话题，又不会像四级那样一眼望不到头。</summary>
    private static readonly Lazy<List<CoreWord>> DailyWordsLazy = new(() =>
        QuizReady.TryGetValue(2, out List<CoreWord>? words)
            ? words.OrderBy(w => w.Band).ToList()
            : new List<CoreWord>());

    public static IReadOnlyList<CoreWord> DailyWords => DailyWordsLazy.Value;

    /// <summary>全量词条（含例句不够、不能出题的词）。查词索引与关系图用，按梯队排。</summary>
    private static readonly Lazy<List<CoreWord>> AllWordsLazy = new(() =>
    {
        var list = new List<CoreWord>();
        foreach (WordBandFile band in Bands)
        {
            foreach (CoreWord word in band.Words)
            {
                word.Band = band.Band;
                list.Add(word);
            }
        }
        return list;
    });

    public static IReadOnlyList<CoreWord> AllWords => AllWordsLazy.Value;

    /// <summary>
    /// 四级全量词（按四级序号排）。注意这是跨档的视图：
    /// 其中一部分词本来就收在 band1-3 里，这里照常出现，但记忆键还是原来那个。
    /// </summary>
    private static readonly Lazy<List<CoreWord>> Cet4WordsLazy = new(() =>
        AllWords.Where(w => w.Cet4Rank > 0).OrderBy(w => w.Cet4Rank).ToList());

    public static IReadOnlyList<CoreWord> Cet4Words => Cet4WordsLazy.Value;

    /// <summary>可出题的四级词：跨档取词时仍保留原来那条记忆键。</summary>
    private static readonly Lazy<HashSet<string>> QuizReadyIdsLazy = new(() =>
        QuizReady.Values.SelectMany(list => list).Select(word => word.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase));

    private static HashSet<string> QuizReadyIds => QuizReadyIdsLazy.Value;

    public static int Cet4Total => Cet4Words.Count;

    public static int Cet4Mastered => Cet4Words.Count(w => IsMastered(w.Id));

    public static IReadOnlyList<WordBandFile> AllBands => Bands;
    public static IReadOnlyList<ConfusableGroup> AllGroups => Groups;
    public static bool HasContent => QuizReady.Values.Any(list => list.Count > 0) || Groups.Count > 0;

    public static int TotalWords => QuizReady.Values.Sum(list => list.Count);

    /// <summary>高频三档的可出题词数（不含四级轨道），高频词页的统计口径用它。</summary>
    public static int StarterTotal => QuizReady.Where(pair => pair.Key <= 3).Sum(pair => pair.Value.Count);
    public static int TotalGroups => Groups.Count;

    // ---------------------------------------------------------------- 加载

    private static string WordsDirectory =>
        Path.Combine(AppContext.BaseDirectory, "Resources", "words");

    private static List<WordBandFile> LoadBands()
    {
        var result = new List<WordBandFile>();
        try
        {
            string dir = WordsDirectory;
            if (!Directory.Exists(dir)) return result;
            foreach (string file in Directory.GetFiles(dir, "band*.json").OrderBy(f => f))
            {
                try
                {
                    var band = JsonSerializer.Deserialize<WordBandFile>(File.ReadAllText(file), JsonOptions);
                    if (band is { Words.Count: > 0 }) result.Add(band);
                }
                catch { /* 单个文件损坏跳过 */ }
            }
        }
        catch { /* 目录不可读时返回空，界面提示重装 */ }
        return Deduplicate(result.OrderBy(b => b.Band).ToList());
    }

    /// <summary>
    /// 跨档去重：同一个词只保留最先出现的那一档（band 小的优先）。
    /// 四级词表里已有的高频词不再重复收录，只把四级序号回填过去——
    /// 否则同一个词会有两个记忆键（Id 带 Band），进度会被劈成两半。
    /// </summary>
    private static List<WordBandFile> Deduplicate(List<WordBandFile> bands)
    {
        var seen = new Dictionary<string, CoreWord>(StringComparer.OrdinalIgnoreCase);
        foreach (WordBandFile band in bands)
        {
            var kept = new List<CoreWord>(band.Words.Count);
            foreach (CoreWord word in band.Words)
            {
                if (string.IsNullOrWhiteSpace(word.Word)) continue;
                string key = word.Word.Trim().ToLowerInvariant();
                if (seen.TryGetValue(key, out CoreWord? first))
                {
                    if (word.Cet4Rank > 0 && first.Cet4Rank == 0) first.Cet4Rank = word.Cet4Rank;
                    continue;
                }
                seen[key] = word;
                kept.Add(word);
            }
            band.Words.Clear();
            band.Words.AddRange(kept);
        }
        return bands;
    }

    private static List<ConfusableGroup> LoadGroups()
    {
        var groups = new List<ConfusableGroup>();
        try
        {
            string dir = WordsDirectory;
            foreach (string name in new[] { "pairs.json", "pairs_cet4.json" })
            {
                string file = Path.Combine(dir, name);
                if (!File.Exists(file)) continue;
                var payload = JsonSerializer.Deserialize<ConfusableFile>(File.ReadAllText(file), JsonOptions);
                if (payload == null) continue;
                groups.AddRange(payload.Groups.Where(g => g.Quiz.Options.Count >= 2));
            }
        }
        catch
        {
            return new List<ConfusableGroup>();
        }

        // 每个词在词表里的序号越小越常见；一组取组内最靠前的那个词。
        // band1-3 是入门三档（功能词/生活词/表达词），没有四级序号，用档位和档内顺序补一个名次；
        // band4 用真实四级序号。这样“说 / 看 / 做”这类最基础的组自然排前面，生僻辨析沉到后面。
        var rankByWord = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (WordBandFile band in Bands)
        {
            int offset = band.Band switch
            {
                1 => 0,
                2 => 300,
                3 => 1000,
                _ => 0
            };
            for (int index = 0; index < band.Words.Count; index++)
            {
                CoreWord word = band.Words[index];
                int rank = word.Cet4Rank > 0 ? word.Cet4Rank : offset + index + 1;
                if (!rankByWord.TryGetValue(word.Word, out int current) || rank < current)
                    rankByWord[word.Word] = rank;
            }
        }

        foreach (ConfusableGroup group in groups)
        {
            var ranks = new List<int>();
            var stopWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "a", "an", "the", "be", "is", "are", "was", "were", "to", "of", "in", "on",
                "at", "for", "and", "or", "it", "this", "that", "with", "as", "by", "from",
                "do", "does", "did", "have", "has", "had"
            };
            foreach (ConfusableItem item in group.Items)
            {
                var tokens = Regex.Split(item.Word.ToLowerInvariant(), @"[^a-z]+")
                    .Where(token => token.Length > 0)
                    .ToList();
                var meaningful = tokens.Where(token => !stopWords.Contains(token)).ToList();
                foreach (string token in meaningful.Count > 0 ? meaningful : tokens)
                {
                    if (rankByWord.TryGetValue(token, out int rank)) ranks.Add(rank);
                }
            }
            if (ranks.Count > 0) group.Rank = ranks.Min();
        }

        return groups
            .OrderBy(group => group.Rank)
            .ThenBy(group => group.Title, StringComparer.CurrentCulture)
            .ToList();
    }

    private static Dictionary<int, List<CoreWord>> BuildQuizReady()
    {
        var map = new Dictionary<int, List<CoreWord>>();
        foreach (WordBandFile band in Bands)
        {
            var list = new List<CoreWord>();
            foreach (CoreWord word in band.Words)
            {
                word.Band = band.Band;
                if (!CanCloze(word)) continue;
                // 这里必然成功：CanCloze 已经跑过一次同样的匹配
                if (TryBlank(word.Example, word.Word, out _, out string answerForm, out string formType))
                {
                    word.AnswerForm = answerForm;
                    word.FormType = formType;
                }
                list.Add(word);
            }
            map[band.Band] = list;
        }
        return map;
    }

    // ---------------------------------------------------------------- 覆盖率

    /// <summary>Nation 的口语覆盖率经验曲线：已知词族数 → 听懂日常对话的比例。</summary>
    private static readonly double[] RankAnchors = { 0, 10, 50, 100, 300, 500, 1000, 2000, 3000, 5000, 8000 };
    private static readonly double[] CoverageAnchors = { 0, 22, 38, 50, 68, 74, 85, 90, 95, 97, 98.5 };

    private static double CoverageAtRank(double rank)
    {
        if (rank <= 0) return 0;
        if (rank >= RankAnchors[^1]) return CoverageAnchors[^1];
        for (int i = 1; i < RankAnchors.Length; i++)
        {
            if (rank > RankAnchors[i]) continue;
            double span = RankAnchors[i] - RankAnchors[i - 1];
            double ratio = span <= 0 ? 0 : (rank - RankAnchors[i - 1]) / span;
            return CoverageAnchors[i - 1] + (CoverageAnchors[i] - CoverageAnchors[i - 1]) * ratio;
        }
        return CoverageAnchors[^1];
    }

    /// <summary>已掌握词数直接换算覆盖率。这几个词本身就是高频词，按数量折算已经偏保守。</summary>
    public static double EstimatedCoverage() => CoverageAtRank(LearnedWordCount());

    /// <summary>把这个梯队及其前面几档都学完时的覆盖率（按词表实际收录量算，不按梯队名义容量算）。</summary>
    public static double BandCoverageTarget(int band)
    {
        int cumulative = QuizReady.Where(pair => pair.Key <= band).Sum(pair => pair.Value.Count);
        return CoverageAtRank(cumulative);
    }

    public static List<BandProgressItem> GetBandProgress()
    {
        var items = new List<BandProgressItem>();
        foreach (WordBandFile band in Bands)
        {
            // 四级是独立模块（课程页的第二条轨道），不混进高频词的三档进度里
            if (band.Band >= 4) continue;
            if (!QuizReady.TryGetValue(band.Band, out List<CoreWord>? words) || words.Count == 0) continue;
            int learned = words.Count(w => IsLearned(w.Id));
            int known = words.Count(w => GetMemory(w.Id).Level >= 3);
            items.Add(new BandProgressItem
            {
                Band = band.Band,
                Label = band.Label,
                Note = band.Note,
                CoverageHint = $"本档学完（累计 {QuizReady.Where(p => p.Key <= band.Band).Sum(p => p.Value.Count)} 词）≈ 覆盖 {BandCoverageTarget(band.Band):0}%",
                Learned = known,
                Total = words.Count,
                Percent = words.Count == 0 ? 0 : known * 100.0 / words.Count
            });
        }
        return items;
    }

    /// <summary>
    /// 四级词库按序号切成 4 段：1–1000、1001–2000、2001–3000、3001–4451。
    /// 背单词页不再把四级只当一行说明，而是和高频三档一样可以按段练。
    /// </summary>
    public static List<BandProgressItem> GetCet4Chunks()
    {
        const int chunkSize = 1000;
        var items = new List<BandProgressItem>();
        int total = Cet4Words.Count;
        for (int start = 0, index = 1; start < total; start += chunkSize, index++)
        {
            var chunk = Cet4Words.Skip(start).Take(chunkSize).ToList();
            int mastered = chunk.Count(w => IsMastered(w.Id));
            int fromRank = chunk.Count == 0 ? start + 1 : chunk[0].Cet4Rank;
            int toRank = chunk.Count == 0 ? start : chunk[^1].Cet4Rank;
            items.Add(new BandProgressItem
            {
                Band = index,
                Label = $"第 {fromRank:N0}–{toRank:N0} 位",
                Note = index == 1
                    ? "四级最常用的前 1000 词；先从这儿把日常阅读的地基铺平。"
                    : index == 5
                        ? "四级尾段，生词密度最高；按需补，不要求一次刷完。"
                        : "四级中段；按序号顺着走，阅读和听力里的熟脸会越来越多。",
                CoverageHint = $"四级序号 {fromRank:N0}–{toRank:N0} · 共 {chunk.Count:N0} 词",
                Learned = mastered,
                Total = chunk.Count,
                Percent = chunk.Count == 0 ? 0 : mastered * 100.0 / chunk.Count
            });
        }
        return items;
    }

    /// <summary>挑一段四级词里适合上学习卡的词：跳过纯功能词，优先没掌握的词。</summary>
    public static List<CoreWord> PickCet4Words(int chunk, int count)
    {
        const int chunkSize = 1000;
        int start = Math.Max(0, (chunk - 1) * chunkSize);
        return Cet4Words.Skip(start).Take(chunkSize)
            .Where(w => QuizReadyIds.Contains(w.Id) && IsMemoryCandidate(w))
            .OrderBy(w => GetMemory(w.Id).Level)
            .ThenBy(w => w.Cet4Rank)
            .ThenBy(_ => Rng.Next())
            .Take(count)
            .ToList();
    }

    public static List<WordPracticeItem> BuildCet4Practice(int chunk, int count) =>
        BuildPracticeForWords(PickCet4Words(chunk, count));

    /// <summary>四级词卡的记忆组：到期词优先，再补本段里还没掌握的词。</summary>
    public static List<CoreWord> BuildCet4MemorySession(int chunk, int count)
    {
        const int chunkSize = 1000;
        int start = Math.Max(0, (chunk - 1) * chunkSize);
        var pool = Cet4Words.Skip(start).Take(chunkSize)
            .Where(w => QuizReadyIds.Contains(w.Id) && IsMemoryCandidate(w))
            .ToList();
        var due = pool.Where(w => GetMemory(w.Id).DueDate is { } date && date <= DateTime.Today).ToList();
        var rest = pool.Except(due).OrderBy(w => GetMemory(w.Id).Level)
            .ThenBy(w => w.Cet4Rank).ToList();
        return due.Concat(rest).Take(count).ToList();
    }

    public static int LearnedWordCount() =>
        QuizReady.Values.Sum(list => list.Count(w => GetMemory(w.Id).Level >= 3));

    public static int SeenWordCount() =>
        QuizReady.Values.Sum(list => list.Count(w => GetMemory(w.Id).Seen > 0));

    // ---------------------------------------------------------------- 记忆

    private static WordMemory GetMemory(string key)
    {
        if (!DataStore.Data.Words.TryGetValue(key, out WordMemory? memory))
        {
            memory = new WordMemory();
            DataStore.Data.Words[key] = memory;
        }
        return memory;
    }

    private static bool IsLearned(string key) =>
        DataStore.Data.Words.TryGetValue(key, out WordMemory? memory) && memory.Level >= 3;

    /// <summary>当前词记忆等级（未学过为 0），练习页用它决定是否自动提高难度。</summary>
    public static int GetLevel(string key) =>
        DataStore.Data.Words.TryGetValue(key, out WordMemory? memory) ? memory.Level : 0;

    /// <summary>这个词累计答错次数，用于自动降难度与复习排序。</summary>
    public static int GetLapses(string key) =>
        DataStore.Data.Words.TryGetValue(key, out WordMemory? memory) ? memory.Lapses : 0;

    /// <summary>
    /// 记录一次作答：更新词记忆、经验值与今日进度。
    /// markMastered 用于入门课程——课程是精学，一次拼对即过掌握线（Level 3），
    /// 这样课程完成、高频词页进度、覆盖率三处是同一份账；同时给出 4 天后的复习日期。
    /// </summary>
    public static int RecordAnswer(
        string key, bool correct, bool markMastered = false, double responseSeconds = 0,
        string reason = "", string courseId = "", string courseTitle = "")
    {
        DataStore.NormalizeToday();
        CoreWord? word = AllWords.FirstOrDefault(candidate => candidate.Id == key);
        if (correct)
            MistakeBook.MarkCorrect(MistakeBook.Word, key);
        else
            MistakeBook.RecordWrong(MistakeBook.Word, key, courseId, courseTitle,
                word?.Meaning ?? key, word?.Word ?? key, reason);

        WordMemory memory = GetMemory(key);
        memory.Seen++;
        memory.LastSeen = DateTime.Now;
        memory.LastResponseSeconds = responseSeconds;
        if (correct)
        {
            memory.Correct++;
            int newLevel = markMastered
                ? Math.Max(memory.Level, 3)
                : Math.Min(5, memory.Level + 1);

            // Level 5 进入 30 天维持；课程精学仍按达到的等级排，避免一次跳满。
            double baseDays = newLevel >= 5
                ? ReviewIntervals[^1]
                : ReviewIntervals[Math.Clamp(newLevel - 1, 0, ReviewIntervals.Length - 1)];
            if (memory.IntervalDays > baseDays)
            {
                baseDays = Math.Min(memory.IntervalDays * 1.2, 180);
            }

            double speedFactor = responseSeconds <= 0 ? 1.0
                : responseSeconds <= 12 ? 1.25
                : responseSeconds >= 40 ? 0.8
                : 1.0;
            double lapseFactor = memory.Lapses >= 2 ? 0.85 : 1.0;

            memory.Level = newLevel;
            memory.IntervalDays = Math.Round(Math.Clamp(baseDays * speedFactor * lapseFactor, 1, 180), 2);
            memory.DueDate = DateTime.Now.AddDays(memory.IntervalDays);
        }
        else
        {
            // 答错就回炉：今天再来一次，不该还按等级往后排
            memory.Level = Math.Max(0, memory.Level - 1);
            memory.Lapses++;
            memory.IntervalDays = 1;
            memory.DueDate = DateTime.Today;
        }
        if (memory.IntroducedAt == null) memory.IntroducedAt = DateTime.Now;

        AppData data = DataStore.Data;
        DateTime today = DateTime.Today;
        DataStore.RegisterStudyDay();

        int xp = correct ? 6 : 0;
        data.TotalXp += xp;
        data.TodaySentences++;

        string dateKey = today.ToString("yyyy-MM-dd");
        DayRecord? record = data.History.FirstOrDefault(r => r.Date == dateKey);
        if (record == null)
        {
            record = new DayRecord { Date = dateKey };
            data.History.Add(record);
        }
        record.Count++;
        record.Total++;
        record.Xp += xp;
        if (correct) record.Correct++;

        DataStore.Save();
        return xp;
    }

    // ---------------------------------------------------------------- 间隔复习

    /// <summary>与句子复习同一张间隔表：Level 1→1 天、2→2 天、3→4 天、4→7 天、5→30 天。</summary>
    private static readonly int[] ReviewIntervals = { 1, 2, 4, 7, 15, 30 };

    private static DateTime NextDue(int level)
    {
        int index = level >= 5
            ? ReviewIntervals.Length - 1
            : Math.Clamp(level - 1, 0, ReviewIntervals.Length - 1);
        return DateTime.Today.AddDays(ReviewIntervals[index]);
    }

    /// <summary>学过这张词卡了（认识/不认识都算）。学习页据此决定要不要先讲一遍。</summary>
    public static void MarkIntroduced(string key)
    {
        WordMemory memory = GetMemory(key);
        memory.IntroducedAt ??= DateTime.Now;
        DataStore.Save();
    }

    public static bool IsIntroduced(string key) =>
        DataStore.Data.Words.TryGetValue(key, out WordMemory? memory) && memory.IntroducedAt != null;

    /// <summary>一批词是否全部学过——决定点课时先讲词卡还是直接测。</summary>
    public static bool IsIntroducedAll(IEnumerable<CoreWord> words) => words.All(w => IsIntroduced(w.Id));

    /// <summary>
    /// 句子账 → 词账回填：一句答对，句子里被认出来的每个词条都算「在语境里过了一遍」。
    /// 只把等级抬到 2，不越掌握线——听懂一句不等于能默写其中每个词。
    /// 答错则这些词今天回炉，下次优先出现。返回受影响的词条数。
    /// </summary>
    public static int ApplySentenceFeedback(string sentenceText, bool correct)
    {
        IReadOnlyList<CoreWord> words = SentenceIndex.WordsIn(sentenceText);
        if (words.Count == 0) return 0;

        foreach (CoreWord word in words)
        {
            WordMemory memory = GetMemory(word.Id);
            memory.Seen++;
            memory.LastSeen = DateTime.Now;
            memory.IntroducedAt ??= DateTime.Now;
            if (correct)
            {
                memory.Correct++;
                memory.Level = Math.Max(memory.Level, Math.Min(2, memory.Level + 1));
                memory.IntervalDays = ReviewIntervals[Math.Clamp(Math.Max(1, memory.Level) - 1, 0, ReviewIntervals.Length - 1)];
                memory.DueDate = NextDue(Math.Max(1, memory.Level));
            }
            else
            {
                memory.Level = Math.Max(0, memory.Level - 1);
                memory.IntervalDays = 1;
                memory.DueDate = DateTime.Today;
            }
        }
        DataStore.Save();
        return words.Count;
    }

    /// <summary>
    /// 到期待复习的词：练过（Seen&gt;0）、有到期日、且已到期。
    /// 按到期日升序（拖得最久的先来），同一天内等级低的先来。
    /// </summary>
    public static List<CoreWord> GetDueWords(int max = 30)
    {
        DateTime today = DateTime.Today;
        var due = new List<(CoreWord Word, DateTime Due, int Level, int Lapses)>();
        foreach (CoreWord word in QuizReady.Values.SelectMany(list => list))
        {
            if (!DataStore.Data.Words.TryGetValue(word.Id, out WordMemory? memory)) continue;
            if (memory.Seen <= 0 || memory.DueDate is not DateTime date || date > today) continue;
            due.Add((word, date, memory.Level, memory.Lapses));
        }
        return due
            .OrderBy(t => t.Due)
            .ThenByDescending(t => t.Lapses)
            .ThenBy(t => t.Level)
            .Take(max)
            .Select(t => t.Word)
            .ToList();
    }

    /// <summary>已进入复习循环的词总数（练过且有到期日），用于复习页显示规模。</summary>
    public static int ReviewPoolCount() =>
        QuizReady.Values.SelectMany(list => list)
            .Count(w => DataStore.Data.Words.TryGetValue(w.Id, out WordMemory? m) && m.Seen > 0 && m.DueDate != null);

    /// <summary>学过但还没练熟的词数——学习页与课程页的「已学」口径。</summary>
    public static int IntroducedWordCount() =>
        QuizReady.Values.Sum(list => list.Count(w => IsIntroduced(w.Id)));

    /// <summary>今天到期的词数（不受 GetDueWords 的单次上限影响）。</summary>
    public static int DueWordCount() => GetDueWords(int.MaxValue).Count;

    /// <summary>到期词里能进背单词卡片的数量（过滤骨架词）。</summary>
    public static int MemoryDueCount() => GetDueWords(int.MaxValue).Count(IsMemoryCandidate);

    /// <summary>还没在词卡里见过的新词数。</summary>
    public static int NewWordCount() =>
        QuizReady.Values.SelectMany(list => list).Count(w => !IsIntroduced(w.Id) && IsMemoryCandidate(w));

    /// <summary>
    /// 背单词默认跳过冠词、代词、介词、连词、助动词这些「骨架词」——
    /// 它们适合在句子里见，不适合当独立词卡背。想专项过骨架词，走词库的梯队入口。
    /// </summary>
    private static bool IsMemoryCandidate(CoreWord word)
    {
        if (string.IsNullOrWhiteSpace(word.Meaning)) return false;
        string pos = word.PartOfSpeech.Trim().ToLowerInvariant();
        return pos is not ("art." or "pron." or "prep." or "conj." or "aux." or "det." or "int.");
    }

    /// <summary>
    /// 背单词的一组词：默认先排到期词，再用低等级/新词补满；
    /// dueOnly 只取到期，newOnly 只取没学过的新词。
    /// 和拼写测试共用同一个词账，背完的评级会直接写进 WordMemory。
    /// </summary>
    public static List<CoreWord> BuildMemorySession(int count, bool dueOnly = false, bool newOnly = false)
    {
        var picked = new List<CoreWord>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (!newOnly)
        {
            foreach (CoreWord word in GetDueWords(count))
            {
                if (IsMemoryCandidate(word) && seen.Add(word.Id)) picked.Add(word);
            }
        }

        if (!dueOnly)
        {
            IEnumerable<CoreWord> pool = QuizReady.Values.SelectMany(list => list)
                .Where(w => !seen.Contains(w.Id) && IsMemoryCandidate(w)
                            && (!newOnly || !IsIntroduced(w.Id)))
                .OrderBy(w => GetMemory(w.Id).Level)
                .ThenBy(w => w.Band)
                .ThenBy(_ => Rng.Next());

            foreach (CoreWord word in pool)
            {
                if (picked.Count >= count) break;
                if (seen.Add(word.Id)) picked.Add(word);
            }
        }

        return picked.Take(count).ToList();
    }

    // ---------------------------------------------------------------- 学习卡（只讲不考）

    private static LearnCard ToLearnCard(CoreWord word, string tag) => new()
    {
        Key = word.Id,
        Word = word.Word,
        Phonetic = word.Phonetic,
        PartOfSpeech = PosLabelFull(word.PartOfSpeech),
        Meaning = word.Meaning,
        Example = word.Example,
        ExampleZh = word.ExampleZh,
        Tag = tag,
        Morphology = Morphology.Describe(word.Word),
        Introduced = IsIntroduced(word.Id)
    };

    /// <summary>一整课/一批词的学习卡，保持传入顺序（课程顺序）。</summary>
    public static List<LearnCard> BuildLearnCards(IEnumerable<CoreWord> words, string tag = "高频词") =>
        words.Select(w => ToLearnCard(w, CardTag(w, tag))).ToList();

    /// <summary>四级轨道的卡片标签用「四级 · No.N」，高频档仍按梯队标。</summary>
    private static string CardTag(CoreWord word, string tag) =>
        tag == "四级词汇"
            ? (word.Cet4Rank > 0 ? $"四级 · No.{word.Cet4Rank}" : "四级词汇")
            : $"{tag} · 第 {word.Band} 档";

    public static LearnCard? BuildLearnCard(string wordId, string tag = "高频词")
    {
        CoreWord? word = AllWords.FirstOrDefault(w => w.Id == wordId);
        return word == null ? null : ToLearnCard(word, $"{tag} · 第 {word.Band} 档");
    }

    // ---------------------------------------------------------------- 出题

    private static bool CanCloze(CoreWord word)
    {
        if (string.IsNullOrWhiteSpace(word.Example) || string.IsNullOrWhiteSpace(word.Word)) return false;
        // 例句太短就没有语境，挖空会变成四选一的猜谜，宁可不出这道题
        if (word.Example.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length < 4) return false;
        if (!TryBlank(word.Example, word.Word, out _, out _, out _)) return false;
        return CountPosPool(word) >= 3;
    }

    /// <summary>
    /// 统计同词性的干扰项库存。注意：这个方法被 BuildQuizReady 调用，
    /// 此时 QuizReady 还没赋值，所以只能直接扫原始词表，不能读缓存。
    /// </summary>
    private static int CountPosPool(CoreWord word)
    {
        string bucket = PosBucket(word.PartOfSpeech);
        int same = Bands.SelectMany(b => b.Words)
            .Count(w => !SameWord(w, word) && PosBucket(w.PartOfSpeech) == bucket);
        return same >= 3 ? same : Bands.SelectMany(b => b.Words).Count(w => !SameWord(w, word));
    }

    // ---------------------------------------------------------------- 词形

    /// <summary>
    /// 屈折形态统一由 WordForms 提供（句法分析也用同一套，避免两处规则打架）。
    /// </summary>
    private static IEnumerable<WordForms.Inflection> Inflections(string word) => WordForms.Inflections(word);


    public static bool TryBlank(string sentence, string word, out string blanked,
        out string answerForm, out string formType)
    {
        blanked = sentence;
        answerForm = word;
        formType = "base";
        if (string.IsNullOrWhiteSpace(sentence) || string.IsNullOrWhiteSpace(word)) return false;

        var candidates = new List<WordForms.Inflection> { new(word, "base") };
        if (WordForms.Irregular.TryGetValue(word.ToLowerInvariant(), out var irregular)) candidates.AddRange(irregular);
        candidates.AddRange(Inflections(word).Where(pair => !string.Equals(pair.Form, word, StringComparison.OrdinalIgnoreCase)));

        Match? best = null;
        string bestForm = word, bestType = "base";
        foreach (WordForms.Inflection candidate in candidates)
        {
            string form = candidate.Form, type = candidate.Type;
            if (form.Length < 2) continue;
            Match match = Regex.Match(sentence, $@"\b{Regex.Escape(form)}\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!match.Success) continue;
            // 取句中最先出现的那个形态，避免 "mean" 抢了 "means" 的位置
            if (best != null && match.Index >= best.Index) continue;
            best = match;
            bestForm = match.Value.ToLowerInvariant();
            bestType = type;
        }

        if (best == null) return false;
        blanked = sentence[..best.Index] + "____" + sentence[(best.Index + best.Length)..];
        answerForm = bestForm;
        formType = bestType;
        return true;
    }

    /// <summary>给干扰项套上与答案相同的词形；不规则词或可疑结果返回 null（该候选作废）。</summary>
    private static string? ApplyForm(CoreWord candidate, string formType) =>
        WordForms.Apply(candidate.Word, formType);

    private static string PosBucket(string pos)
    {
        string raw = (pos ?? "").Split('/', '；')[0].Trim().TrimEnd('.').ToLowerInvariant();
        return raw switch
        {
            "modal" => "modal",
            "v" => "v",
            "n" => "n",
            "adj" => "adj",
            "adv" => "adv",
            "pron" => "pron",
            "prep" => "prep",
            "conj" => "conj",
            "det" => "det",
            "art" => "art",
            _ => "other"
        };
    }

    /// <summary>
    /// 挑干扰项：优先「同档 + 同词性 + 同词形」，这样选项在语法形态上看不出破绽。
    /// 找不到同形态的，才退到别的形态并强行补上一样的词尾。
    /// </summary>
    private static List<string> PickDistractors(CoreWord word, int count)
    {
        string bucket = PosBucket(word.PartOfSpeech);
        List<CoreWord> all = QuizReady.Values.SelectMany(list => list)
            .Where(w => !SameWord(w, word)).ToList();

        var pool = all.Where(w => w.FormType == word.FormType
                                  && PosBucket(w.PartOfSpeech) == bucket
                                  && w.Band == word.Band).ToList();
        if (pool.Count < count)
            pool = all.Where(w => w.FormType == word.FormType && PosBucket(w.PartOfSpeech) == bucket).ToList();
        if (pool.Count < count)
            pool = all.Where(w => PosBucket(w.PartOfSpeech) == bucket).ToList();
        if (pool.Count < count) pool = all;

        var picked = new List<string>();
        foreach (CoreWord candidate in pool.OrderBy(_ => Rng.Next()))
        {
            string form = candidate.FormType == word.FormType
                ? candidate.AnswerForm
                : ApplyForm(candidate, word.FormType) ?? "";
            if (string.IsNullOrWhiteSpace(form)) continue;
            if (picked.Any(p => string.Equals(p, form, StringComparison.OrdinalIgnoreCase))) continue;
            if (string.Equals(form, word.AnswerForm, StringComparison.OrdinalIgnoreCase)) continue;
            picked.Add(form);
            if (picked.Count >= count) break;
        }
        return picked;
    }

    private static bool SameWord(CoreWord a, CoreWord b) =>
        string.Equals(a.Word, b.Word, StringComparison.OrdinalIgnoreCase);

    private static WordQuiz? MakeWordQuiz(CoreWord word)
    {
        if (!TryBlank(word.Example, word.Word, out string prompt, out string answerForm, out _)) return null;
        List<string> distractors = PickDistractors(word, 3);
        if (distractors.Count < 3) return null;

        var options = distractors.Append(answerForm).OrderBy(_ => Rng.Next()).ToList();
        string formNote = string.Equals(answerForm, word.Word, StringComparison.OrdinalIgnoreCase)
            ? ""
            : $"　（例句中作 {answerForm}）";
        return new WordQuiz
        {
            Key = word.Id,
            Kind = "word",
            Tag = $"核心词 · 第 {word.Band} 档",
            Prompt = prompt,
            ChineseHint = word.ExampleZh,
            Answer = answerForm,
            Options = options,
            Explain = $"{word.Word}  {word.Phonetic}  {word.PartOfSpeech} {word.Meaning}".Trim() + formNote,
            ExampleLine = word.Example
        };
    }

    private static WordQuiz? MakePairQuiz(ConfusableGroup group)
    {
        if (string.IsNullOrWhiteSpace(group.Quiz.Stem) || group.Quiz.Options.Count < 2) return null;
        return new WordQuiz
        {
            Key = "p:" + group.Id,
            Kind = "pair",
            Tag = "辨析 · " + group.Title,
            Prompt = group.Quiz.Stem,
            ChineseHint = group.Quiz.Chinese,
            Answer = group.Quiz.Answer,
            Options = group.Quiz.Options.OrderBy(_ => Rng.Next()).ToList(),
            Explain = group.Tip,
            ExampleLine = string.Join("　", group.Items.Select(i => $"{i.Word}：{i.Difference}"))
        };
    }

    /// <summary>按给定顺序把若干词做成输出式拼词题（入门课程用，保持课程词序）。</summary>
    public static List<WordQuiz> BuildQuizForWords(IEnumerable<CoreWord> words)
    {
        var result = new List<WordQuiz>();
        foreach (CoreWord word in words)
        {
            WordQuiz? quiz = MakeWordQuiz(word);
            if (quiz != null) result.Add(quiz);
        }
        return result;
    }

    /// <summary>某个词是否已掌握（课程进度与高频词页共用同一口径）。</summary>
    public static bool IsMastered(string wordId) => IsLearned(wordId);

    /// <summary>某个词是否练过（答过一次就算，含订正）。</summary>
    public static bool IsSeen(string wordId) =>
        DataStore.Data.Words.TryGetValue(wordId, out WordMemory? memory) && memory.Seen > 0;

    /// <summary>标记已掌握（词账版）：等级拉满，课程与覆盖率立刻同步，下次复习排到 30 天后。</summary>
    public static void MarkMastered(string wordId)
    {
        WordMemory memory = GetMemory(wordId);
        memory.Level = 5;
        memory.Seen = Math.Max(1, memory.Seen);
        memory.Correct = Math.Max(1, memory.Correct);
        memory.LastSeen = DateTime.Now;
        memory.IntroducedAt ??= DateTime.Now;
        memory.IntervalDays = ReviewIntervals[^1];
        memory.DueDate = NextDue(5);
        DataStore.Save();
    }

    /// <summary>标记生词（词账版）：等级归零、今天就到期，下次优先出现。</summary>
    public static void MarkNew(string wordId)
    {
        WordMemory memory = GetMemory(wordId);
        memory.Level = 0;
        memory.LastSeen = DateTime.Now;
        memory.IntroducedAt ??= DateTime.Now;
        memory.IntervalDays = 1;
        memory.DueDate = DateTime.Today;
        DataStore.Save();
    }

    // ---------------------------------------------------------------- 词题（走句子练习引擎）

    /// <summary>英文词性缩写转中文，用于答案页词卡下方彩色下划线。</summary>
    public static string PosLabel(string pos)
    {
        string raw = (pos ?? "").Split('/', '；')[0].Trim().TrimEnd('.').ToLowerInvariant();
        return raw switch
        {
            "n" => "名词", "v" or "vt" or "vi" => "动词", "adj" => "形容词", "adv" => "副词",
            "pron" => "代词", "prep" => "介词", "conj" => "连词",
            "art" => "冠词", "det" => "限定词",
            "modal" => "情态动词", "num" => "数词", "int" => "感叹词", "aux" => "助动词",
            "phr" => "短语", _ => pos ?? ""
        };
    }

    /// <summary>一个词可能同时是名词和动词；学习卡要保留全部词性，词形才不会只显示一半。</summary>
    public static string PosLabelFull(string pos)
    {
        var parts = (pos ?? "").Split(new[] { '/', '；', ';' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(part => PosLabel(part).Trim())
            .Where(part => part.Length > 0)
            .Distinct()
            .ToList();
        return parts.Count > 0 ? string.Join(" / ", parts) : (pos ?? "");
    }

    /// <summary>
    /// 词题：题干优先用「能抓到多个词的句子」，让一个词挂在一句真实语境上，
    /// 而不是孤零零一个单词。挖空只挖目标词，其余词全部保留——语境给足，考点只有一个。
    /// </summary>
    private static WordPracticeItem ToPractice(CoreWord word)
    {
        SentenceRef? best = SentenceIndex.BestFor(word.Id, word);
        string full = string.IsNullOrWhiteSpace(best?.Text) ? word.Example : best!.Text;
        string zh = best is { HasChinese: true } ? best.Chinese : word.ExampleZh;

        string blank = full;
        string answerForm = word.Word;
        if (!string.IsNullOrWhiteSpace(full) && TryBlank(full, word.Word, out string blanked, out string af, out _))
        {
            blank = blanked;
            answerForm = af;
        }

        // 同句词按「句中实际形态」报，不要报原形——句子写的是 is，列表里写 be 会让人以为是另一个词
        var peerLabels = new List<string>();
        if (best != null)
        {
            string targetCore = CoreOf(answerForm);
            foreach (WordToken token in SentenceIndex.Describe(best.Text))
            {
                string core = CoreOf(token.Text);
                if (core.Length == 0 || core == targetCore) continue;
                if (string.IsNullOrWhiteSpace(token.Meaning)) continue;
                string label = $"{token.Text} {TrimMeaning(token.Meaning)}";
                if (peerLabels.Contains(label)) continue;
                peerLabels.Add(label);
                if (peerLabels.Count >= 5) break;
            }
        }
        string peersLine = string.Join("　", peerLabels);

        IReadOnlyList<SentenceRef> more = SentenceIndex.SentencesFor(word.Id, 4)
            .Where(s => !string.Equals(s.Text, full, StringComparison.OrdinalIgnoreCase))
            .Take(2).ToList();

        return new WordPracticeItem
        {
            Key = word.Id,
            Word = word.Word,
            Chinese = word.Meaning,
            Phonetic = word.Phonetic,
            PartOfSpeech = PosLabel(word.PartOfSpeech),
            Example = full,
            ExampleZh = zh,
            Grammar = word.Cet4Rank > 0 ? $"四级第 {word.Cet4Rank} 词" : $"第 {word.Band} 档高频词",
            Tag = word.Cet4Rank > 0 ? "四级词汇" : $"高频词 · 第 {word.Band} 档",
            SentenceBlank = blank,
            SentenceFull = full,
            SentenceZh = zh,
            PeersLine = peersLine,
            PeerCount = peerLabels.Count + 1,
            MoreSentences = more.ToList(),
            SentencePool = SentenceIndex.SentenceCountFor(word.Id)
        };
    }

    /// <summary>只留字母并转小写，用来比对「这个词是不是目标词」。</summary>
    private static string CoreOf(string text) =>
        new string((text ?? "").Where(char.IsLetter).ToArray()).ToLowerInvariant();

    /// <summary>
    /// 释义太长会把同句词条挤成一行字，只取第一个义项就够起提示作用。
    /// 顺手清掉括号里的补充说明（「(宾格)我」→「我」），否则一排词里夹着半个括号很脏。
    /// </summary>
    private static string TrimMeaning(string meaning)
    {
        string text = (meaning ?? "").Trim();
        text = Regex.Replace(text, @"[（(][^）)]*[）)]", "");
        int cut = text.IndexOfAny(new[] { '；', ';', '，' });
        if (cut > 0) text = text[..cut];
        text = text.Trim();
        return text.Length > 10 ? text[..10] : text;
    }

    private static WordPracticeItem ToPractice(ConfusableGroup group) => new()
    {
        Key = "p:" + group.Id,
        Word = group.Quiz.Answer,
        Chinese = group.Quiz.Chinese,
        Phonetic = "",
        PartOfSpeech = "辨析词",
        Example = string.Join("　", group.Items.Select(i => $"{i.Word}：{i.Difference}")),
        ExampleZh = group.Tip,
        Grammar = group.Title,
        Tag = "易混辨析"
    };

    /// <summary>按给定顺序把若干词做成词题（入门课程用，保持课序）。</summary>
    public static List<WordPracticeItem> BuildPracticeForWords(IEnumerable<CoreWord> words) =>
        words.Select(ToPractice).ToList();

    /// <summary>
    /// 挑出这一批要练的词——学习页和拼写测试拿的是同一批、同一顺序，
    /// 所以学完直接测，不会出现「刚讲过的词没考」。
    /// 排序规则和 BuildPractice 一致：等级低的先上场。
    /// </summary>
    public static List<CoreWord> PickWords(int band, int count)
    {
        List<CoreWord> pool = band == 0
            ? QuizReady.Values.SelectMany(list => list).ToList()
            : QuizReady.TryGetValue(band, out List<CoreWord>? bandWords) ? bandWords : new List<CoreWord>();
        return pool.OrderBy(w => GetMemory(w.Id).Level)
                   .ThenBy(_ => Rng.Next())
                   .Take(count)
                   .ToList();
    }

    /// <summary>生成一次词题训练：band=0 混合；pairOnly 只练易混词。</summary>
    public static List<WordPracticeItem> BuildPractice(int band, int count, bool pairOnly = false)
    {
        var result = new List<WordPracticeItem>();
        if (pairOnly)
        {
            foreach (ConfusableGroup group in Groups.OrderBy(_ => Rng.Next()))
            {
                result.Add(ToPractice(group));
                if (result.Count >= count) break;
            }
            return result;
        }

        List<CoreWord> pool = band == 0
            ? QuizReady.Values.SelectMany(list => list).ToList()
            : QuizReady.TryGetValue(band, out List<CoreWord>? bandWords) ? bandWords : new List<CoreWord>();
        foreach (CoreWord word in pool.OrderBy(w => GetMemory(w.Id).Level).ThenBy(_ => Rng.Next()))
        {
            if (result.Count >= count) break;
            result.Add(ToPractice(word));
        }
        if (band == 0 && Groups.Count > 0)
        {
            for (int i = result.Count - 1; i > 0; i--)
            {
                if (i % 5 != 0) continue;
                result.Insert(i, ToPractice(Groups[Rng.Next(Groups.Count)]));
            }
            return result.Take(count).ToList();
        }
        return result;
    }

    /// <summary>只练查词图里选中的那一个词。</summary>
    public static List<WordPracticeItem> BuildSinglePractice(string wordId)
    {
        CoreWord? word = AllWords.FirstOrDefault(w => w.Id == wordId);
        return word == null ? new List<WordPracticeItem>() : new List<WordPracticeItem> { ToPractice(word) };
    }

    /// <summary>只练查词图里选中的那一个词（例句挖空输出式拼词）。</summary>
    public static List<WordQuiz> BuildSingleWordSession(string wordId)
    {
        var word = AllWords.FirstOrDefault(w => w.Id == wordId);
        if (word == null) return new List<WordQuiz>();
        WordQuiz? quiz = MakeWordQuiz(word);
        return quiz == null ? new List<WordQuiz>() : new List<WordQuiz> { quiz };
    }

    /// <summary>生成一次训练：band=0 表示混合；pairOnly 表示只练易混词辨析。</summary>
    public static List<WordQuiz> BuildSession(int band, int count, bool pairOnly = false)
    {
        var result = new List<WordQuiz>();

        if (pairOnly)
        {
            foreach (ConfusableGroup group in Groups.OrderBy(_ => Rng.Next()))
            {
                WordQuiz? quiz = MakePairQuiz(group);
                if (quiz != null) result.Add(quiz);
                if (result.Count >= count) break;
            }
            return result;
        }

        List<CoreWord> pool = band == 0
            ? QuizReady.Values.SelectMany(list => list).ToList()
            : QuizReady.TryGetValue(band, out List<CoreWord>? bandWords) ? bandWords : new List<CoreWord>();

        // 少见的词优先，让“没掌握”的词先上场
        foreach (CoreWord word in pool
                     .OrderBy(w => GetMemory(w.Id).Level)
                     .ThenBy(_ => Rng.Next()))
        {
            if (result.Count >= count) break;
            WordQuiz? quiz = MakeWordQuiz(word);
            if (quiz != null) result.Add(quiz);
        }

        // 每 5 题插一道辨析，让“词”和“词之间的差别”交替出现
        if (band == 0 && Groups.Count > 0)
        {
            for (int i = result.Count - 1; i > 0; i--)
            {
                if (i % 5 != 0) continue;
                ConfusableGroup group = Groups[Rng.Next(Groups.Count)];
                WordQuiz? pairQuiz = MakePairQuiz(group);
                if (pairQuiz != null) result.Insert(i, pairQuiz);
            }
            return result.Take(count).ToList();
        }

        return result;
    }
}
