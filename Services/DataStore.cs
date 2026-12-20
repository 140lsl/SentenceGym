using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SentenceGym.Services;

namespace SentenceGym;

public static class DataStore
{
    private static readonly string DataDirectory = AppPaths.DataRoot;

    private static readonly string StateFile = Path.Combine(DataDirectory, "state.json");
    /// <summary>覆盖前保留的上一份完整状态，用于写入中断后恢复。</summary>
    public static readonly string PreviousStateFile = Path.Combine(DataDirectory, "state.prev.json");
    /// <summary>每天首次保存时留一份当日快照，按日期命名，同名覆盖，不自动删除任何文件。</summary>
    public static readonly string SnapshotDirectory = Path.Combine(DataDirectory, "snapshots");
    public static string DataFilePath => StateFile;

    /// <summary>
    /// 自动化管道投递卡组的收件箱目录。定时任务只往这里写 .json/.txt 文件，
    /// 应用自己轮询导入并存档，state.json 永远只有应用一个写入者，避免竞态覆盖。
    /// </summary>
    public static readonly string InboxDirectory = Path.Combine(DataDirectory, "Inbox");
    public static readonly string InboxArchiveDirectory = Path.Combine(InboxDirectory, "archive");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private static readonly int[] ReviewIntervals = { 1, 2, 4, 7, 15, 30 };

    public static AppData Data { get; private set; } = new();

    public static IReadOnlyList<Deck> AllDecks => BuiltInDecks.Concat(Data.CustomDecks).ToList();

    /// <summary>课程难度排序：A0 最短句 → A1 → A2 → B1 → B2，自定课程排在最后。</summary>
    public static int LevelRank(string? level) => level?.Trim().ToUpperInvariant() switch
    {
        "A0" => 0,
        "A1" => 1,
        "A2" => 2,
        "B1" => 3,
        "B2" => 4,
        "C1" => 5,
        "C2" => 6,
        _ => 90
    };

    /// <summary>
    /// 由简入难的统一课程顺序。同级别内先排「入门」阶梯，再排场景课和考试课，
    /// 避免文件名或导入顺序把四六级、考研排在初学者面前。
    /// </summary>
    public static IEnumerable<Deck> OrderByLevel(IEnumerable<Deck> decks)
    {
        return decks
            .OrderBy(deck => LevelRank(deck.Level))
            .ThenBy(deck => deck.Id == "easy-path" ? -2
                : deck.Id == "chat-path" ? -1
                : deck.IsCustom ? 3 : deck.Id.StartsWith("starter-", StringComparison.Ordinal) ? 0
                : deck.Id.StartsWith("scene-", StringComparison.Ordinal) ? 1
                : deck.Id.StartsWith("exam-", StringComparison.Ordinal) ? 2 : 1)
            .ThenBy(deck => deck.Id, StringComparer.Ordinal);
    }

    /// <summary>
    /// 内置卡组：优先从 Resources/decks/*.json 加载（外置精标数据，可生成可维护），
    /// 加载失败时回退到代码内兜底卡组，保证应用永远有内容可练。
    /// </summary>
    private static List<Deck> LoadBuiltInDecks()
    {
        try
        {
            string dir = Path.Combine(AppContext.BaseDirectory, "Resources", "decks");
            if (Directory.Exists(dir))
            {
                var decks = new List<Deck>();
                foreach (string file in Directory.GetFiles(dir, "*.json").OrderBy(f => f))
                {
                    try
                    {
                        var deck = JsonSerializer.Deserialize<Deck>(File.ReadAllText(file), JsonOptions);
                        if (deck != null && deck.Sentences.Count > 0)
                        {
                            deck.IsCustom = false;
                            decks.Add(deck);
                        }
                    }
                    catch { /* 单个卡组文件损坏则跳过 */ }
                }
                if (decks.Count > 0)
                {
                    Deck? easyPath = BuildEasyPath(decks);
                    if (easyPath != null) decks.Add(easyPath);
                    Deck? chatPath = BuildChatPath(decks);
                    if (chatPath != null) decks.Add(chatPath);
                    return OrderByLevel(decks).ToList();
                }
            }
        }
        catch { /* 读取失败则回退兜底 */ }
        return FallbackDecks;
    }

    /// <summary>
    /// 新手主线：不改动原 easy-01/02/03，三门各取 100 句拼成 300 句。
    /// 保持由短到长的顺序，句子 Id 与原课共用，所以主线和加练池共享同一份学习进度。
    /// </summary>
    private static Deck? BuildEasyPath(List<Deck> decks)
    {
        Deck? easy01 = decks.FirstOrDefault(d => d.Id == "easy-01");
        Deck? easy02 = decks.FirstOrDefault(d => d.Id == "easy-02");
        Deck? easy03 = decks.FirstOrDefault(d => d.Id == "easy-03");
        if (easy01 == null || easy02 == null || easy03 == null) return null;

        var sentences = new List<SentenceItem>();
        sentences.AddRange(easy01.Sentences.Take(100));
        sentences.AddRange(easy02.Sentences.Take(100));
        sentences.AddRange(easy03.Sentences.Where(s => WordCount(s) == 5).Take(50));
        sentences.AddRange(easy03.Sentences.Where(s => WordCount(s) == 6).Take(50));
        if (sentences.Count != 300) return null;

        return new Deck
        {
            Id = "easy-path",
            Title = "新手主线 · 300 句",
            Subtitle = "2–3 词 → 4 词 → 5–6 词；每天 8 句，约 38 天走完",
            Level = "A0",
            AccentKey = "lime",
            IsCustom = false,
            Sentences = sentences
        };
    }

    /// <summary>
    /// 聊天主线：从 5 门聊天课各取前 30 对问答（60 句），拼成 300 句。
    /// 句子 Id 与原课共用，聊天线和单课共享学习进度；先练短问答，再把话题接长。
    /// </summary>
    private static Deck? BuildChatPath(List<Deck> decks)
    {
        string[] ids = { "chat-01-hello", "chat-02-needs", "chat-03-smalltalk", "chat-04-repair", "chat-05-life" };
        var sentences = new List<SentenceItem>();
        foreach (string id in ids)
        {
            Deck? deck = decks.FirstOrDefault(d => d.Id == id);
            if (deck == null || deck.Sentences.Count < 60) return null;
            sentences.AddRange(deck.Sentences.Take(60));
        }
        if (sentences.Count != 300) return null;

        return new Deck
        {
            Id = "chat-path",
            Title = "聊天主线 · 300 句",
            Subtitle = "5 个聊天场景各取前 30 对问答；每天 8 句，约 38 天接长话题",
            Level = "A1",
            AccentKey = "coral",
            IsCustom = false,
            Sentences = sentences
        };
    }

    private static int WordCount(SentenceItem sentence) =>
        sentence.English.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;

    /// <summary>
    /// 把一篇今日新闻归档为「我的课程」。只保存用户主动选的文章；
    /// 未保存的新闻刷新时会被替换，不会悄悄进入课程库。
    /// </summary>
    public static bool SaveNewsArticle(NewsArticle article)
    {
        Deck deck = NewsService.ToArticleDeck(article, saved: true);
        if (deck.Sentences.Count == 0) return false;
        if (Data.CustomDecks.Any(d => string.Equals(d.Id, deck.Id, StringComparison.OrdinalIgnoreCase)))
            return false;

        Data.CustomDecks.Add(deck);
        Save();
        return true;
    }

    public static bool IsNewsSaved(NewsArticle article) =>
        Data.CustomDecks.Any(d => string.Equals(
            d.Id, NewsService.ToArticleDeck(article, saved: true).Id, StringComparison.OrdinalIgnoreCase));

    /// <summary>最近一次加载是否走了备份恢复，供界面提示用；正常为 ""。</summary>
    public static string LastLoadIssue { get; private set; } = "";
    /// <summary>主状态是否损坏。损坏时 Save 不能用它覆盖唯一可用的备份。</summary>
    private static bool _mainStateCorrupt;

    /// <summary>
    /// 依次尝试 主状态 → 上一份 → 每日快照。任何一层读通就用，绝不因为一次读取失败就静默归零。
    /// </summary>
    public static void Load()
    {
        LastLoadIssue = "";
        _mainStateCorrupt = false;

        AppData? primary = TryRead(StateFile);
        if (primary != null && LooksUnstarted(primary))
        {
            AppData? previous = TryRead(PreviousStateFile);
            if (previous != null && !LooksUnstarted(previous))
            {
                // 主状态被一次异常写入清空时，不能把它当成“新用户”，否则学习记录会永久归零
                Data = previous;
                _mainStateCorrupt = true;
                LastLoadIssue = "检测到空状态，已从上一份完整记录恢复。";
                Save();
                _mainStateCorrupt = false;
                FinishLoad();
                return;
            }
        }

        Data = primary
               ?? TryRead(PreviousStateFile)
               ?? TryReadNewestSnapshot()
               ?? new AppData();

        if (LastLoadIssue.Length > 0)
        {
            // 恢复成功也要立刻落盘，把备份重新写回主文件，避免下次再从备份读
            Save();
        }
        else if (!_mainStateCorrupt && File.Exists(StateFile) && !File.Exists(PreviousStateFile))
        {
            // 首次启动即建立基线备份，不必等到第一次答题
            try { File.Copy(StateFile, PreviousStateFile, overwrite: false); } catch { }
        }

        FinishLoad();
    }

    private static bool LooksUnstarted(AppData data) =>
        data.TotalXp == 0 && data.StreakDays == 0 && data.TodaySentences == 0
        && (data.History == null || data.History.Count == 0)
        && (data.Memory == null || data.Memory.Count == 0);

    private static void FinishLoad()
    {
        Data.Memory ??= new Dictionary<string, SentenceMemory>();
        Data.Words ??= new Dictionary<string, WordMemory>();
        Data.Pronunciation ??= new Dictionary<string, PronunciationProgress>();
        Data.GrammarLessons ??= new Dictionary<string, GrammarProgress>();
        Data.GrammarDrill ??= new GrammarDrillProgress();
        Data.GrammarDrill.Mistakes ??= new Dictionary<string, GrammarDrillMistake>();
        Data.GrammarSpeak ??= new GrammarSpeakProgress();
        Data.CustomDecks ??= new List<Deck>();
        Data.History ??= new List<DayRecord>();
        Data.Notes ??= new Dictionary<string, string>();
        Data.DeckSeen ??= new Dictionary<string, HashSet<string>>();
        Data.StationChecks ??= new Dictionary<string, StationCheckResult>();
        Data.Mistakes ??= new Dictionary<string, MistakeRecord>();
        ApplyCanonicalSentenceIds();
        MistakeBook.ImportLegacy();
        MistakeBook.EnsureScheduled();
        NormalizeToday();
    }

    /// <summary>
    /// 同一句英文可能出现在 2 门以上课程里。句子的记忆键统一按规范化文本生成，
    /// 而不是「卡组-序号」，这样间隔复习不会把同一句排两次，换课也能接着原来的记忆。
    /// </summary>
    public static string CanonicalSentenceId(string english)
    {
        string normalized = NormalizeSentence(english);
        byte[] hash = SHA1.HashData(Encoding.UTF8.GetBytes(normalized));
        return "s-" + Convert.ToHexString(hash)[..16].ToLowerInvariant();
    }

    private static string NormalizeSentence(string text)
    {
        var builder = new StringBuilder(text.Length);
        bool pendingSpace = false;
        foreach (char raw in text.Normalize(NormalizationForm.FormKC))
        {
            char ch = char.ToLowerInvariant(raw);
            if (char.IsLetterOrDigit(ch))
            {
                if (pendingSpace && builder.Length > 0) builder.Append(' ');
                builder.Append(ch);
                pendingSpace = false;
            }
            else if (ch is '\'' or '’')
            {
                builder.Append('\'');
                pendingSpace = false;
            }
            else if (char.IsWhiteSpace(ch) || char.IsPunctuation(ch) || char.IsSymbol(ch))
            {
                pendingSpace = true;
            }
        }
        return builder.ToString();
    }

    /// <summary>
    /// 启动时把旧版「卡组-序号」的记忆键迁移到规范化文本键。迁移只做一次；
    /// 旧键不存在时直接改句子的 Id，下一次保存就只留新键。
    /// </summary>
    private static void ApplyCanonicalSentenceIds()
    {
        bool changed = false;
        if (!Data.DeckSeenMigrated)
        {
            // 旧版没有卡组曝光账本。按句子原来的归属（旧 Id 前缀）补一次，
            // 最后练过的那门课也整门补上，避免升级后所有课程进度忽然归零。
            foreach (Deck deck in BuiltInDecks.Concat(Data.CustomDecks))
            {
                var seeded = new HashSet<string>(StringComparer.Ordinal);
                bool isLast = string.Equals(Data.LastDeckId, deck.Id, StringComparison.Ordinal);
                foreach (SentenceItem sentence in deck.Sentences)
                {
                    string oldId = sentence.Id;
                    if (oldId.Length == 0 || !Data.Memory.ContainsKey(oldId)) continue;
                    bool home = oldId.StartsWith(deck.Id + "-", StringComparison.OrdinalIgnoreCase);
                    if (isLast || deck.IsCustom || home)
                        seeded.Add(CanonicalSentenceId(sentence.English));
                }
                if (seeded.Count == 0) continue;
                if (Data.DeckSeen.TryGetValue(deck.Id, out HashSet<string>? existing))
                    existing.UnionWith(seeded);
                else
                    Data.DeckSeen[deck.Id] = seeded;
            }
            Data.DeckSeenMigrated = true;
            changed = true;
        }

        foreach (Deck deck in BuiltInDecks.Concat(Data.CustomDecks))
        {
            foreach (SentenceItem sentence in deck.Sentences)
            {
                string canonical = CanonicalSentenceId(sentence.English);
                if (string.Equals(sentence.Id, canonical, StringComparison.Ordinal)) continue;

                string oldId = sentence.Id;
                sentence.Id = canonical;
                changed = true;
                if (oldId.Length == 0) continue;

                if (Data.Memory.TryGetValue(oldId, out SentenceMemory? oldMemory))
                {
                    Data.Memory.Remove(oldId);
                    if (Data.Memory.TryGetValue(canonical, out SentenceMemory? existing))
                        MergeMemory(oldMemory, existing);
                    else
                        Data.Memory[canonical] = oldMemory;
                }

                if (Data.Notes.TryGetValue(oldId, out string? oldNote))
                {
                    Data.Notes.Remove(oldId);
                    if (!Data.Notes.TryGetValue(canonical, out string? existingNote)
                        || existingNote.Length < oldNote.Length)
                        Data.Notes[canonical] = oldNote;
                }
            }
        }
        if (changed) Save();
    }

    /// <summary>同一句在两门课都学过时，保留进度更靠前的一份，错题次数取并集，到期时间取更早。</summary>
    private static void MergeMemory(SentenceMemory source, SentenceMemory target)
    {
        SentenceMemory keep = source.Seen > target.Seen
            || (source.Seen == target.Seen && source.Level > target.Level)
            ? source : target;

        target.Level = keep.Level;
        target.Seen = Math.Max(source.Seen, target.Seen);
        target.Correct = Math.Max(source.Correct, target.Correct);
        target.Lapses = Math.Max(source.Lapses, target.Lapses);
        target.IntervalDays = Math.Max(source.IntervalDays, target.IntervalDays);
        target.LastResponseSeconds = keep.LastResponseSeconds;
        target.LastSeen = Later(source.LastSeen, target.LastSeen);
        target.DueDate = Earlier(source.DueDate, target.DueDate);
    }

    private static DateTime? Later(DateTime? a, DateTime? b) =>
        a == null ? b : b == null ? a : (a > b ? a : b);

    private static DateTime? Earlier(DateTime? a, DateTime? b) =>
        a == null ? b : b == null ? a : (a < b ? a : b);

    private static AppData? TryRead(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            string json = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(json))
            {
                if (string.Equals(path, StateFile, StringComparison.OrdinalIgnoreCase)) _mainStateCorrupt = true;
                return null;
            }
            AppData? data = JsonSerializer.Deserialize<AppData>(json, JsonOptions);
            if (data == null)
            {
                if (string.Equals(path, StateFile, StringComparison.OrdinalIgnoreCase)) _mainStateCorrupt = true;
                return null;
            }
            if (!string.Equals(path, StateFile, StringComparison.OrdinalIgnoreCase))
                LastLoadIssue = $"主状态读取失败，已从 {Path.GetFileName(path)} 恢复。";
            return data;
        }
        catch
        {
            if (string.Equals(path, StateFile, StringComparison.OrdinalIgnoreCase)) _mainStateCorrupt = true;
            return null;
        }
    }

    private static AppData? TryReadNewestSnapshot()
    {
        try
        {
            if (!Directory.Exists(SnapshotDirectory)) return null;
            foreach (string file in Directory.GetFiles(SnapshotDirectory, "state-*.json")
                         .OrderByDescending(f => f))
            {
                AppData? data = TryRead(file);
                if (data != null) return data;
            }
        }
        catch { /* 快照目录不可读不算错误 */ }
        return null;
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(DataDirectory);

            string json = JsonSerializer.Serialize(Data, JsonOptions);
            // 覆盖前保留上一份完整状态 + 当日快照；写失败也不影响 tmp 的原子替换
            try
            {
                if (File.Exists(StateFile) && !_mainStateCorrupt)
                {
                    File.Copy(StateFile, PreviousStateFile, overwrite: true);
                    string daily = Path.Combine(SnapshotDirectory, "state-" + DateTime.Today.ToString("yyyy-MM-dd") + ".json");
                    Directory.CreateDirectory(SnapshotDirectory);
                    if (!File.Exists(daily)) File.Copy(StateFile, daily, overwrite: true);
                }
            }
            catch { /* 备份失败不阻断主状态保存 */ }

            string temp = StateFile + ".tmp";
            File.WriteAllText(temp, json);
            File.Move(temp, StateFile, overwrite: true);
        }
        catch
        {
            // 学习进度保存失败不应打断练习
        }
    }

    public static void ResetAll()
    {
        Data = new AppData();
        Save();
    }

    public static void NormalizeToday()
    {
        DateTime today = DateTime.Today;
        if (Data.GoalDate.Date != today)
        {
            Data.GoalDate = today;
            Data.TodaySentences = 0;
            Data.TodayBareSentences = 0;
            Data.TodaySaySmooth = 0;
            Data.TodaySayStuck = 0;
        }
    }

    /// <summary>记一次学习日；每周允许 1 天休息，不把连续记录清零。</summary>
    public static void RegisterStudyDay()
    {
        DateTime today = DateTime.Today;
        if (Data.LastStudyDate?.Date == today) return;

        DateTime? last = Data.LastStudyDate?.Date;
        DateTime weekStart = GetWeekStart(today);
        bool restAvailable = Data.LastRestDate == null || Data.LastRestDate.Value.Date < weekStart;

        bool continued = last == today.AddDays(-1)
                         || (last == today.AddDays(-2) && restAvailable);

        if (last == today.AddDays(-2) && restAvailable)
        {
            // 本周的休息日用在这次回来的时候，连击保留
            Data.LastRestDate = today;
        }

        Data.StreakDays = continued ? Math.Max(1, Data.StreakDays + 1) : 1;
        Data.LastStudyDate = today;
    }

    public static SentenceMemory GetMemory(string sentenceId)
    {
        if (!Data.Memory.TryGetValue(sentenceId, out SentenceMemory? memory))
        {
            memory = new SentenceMemory();
            Data.Memory[sentenceId] = memory;
        }
        return memory;
    }

    public static int RecordAnswer(
        SentenceItem sentence, bool correct, int combo, double responseSeconds = 0,
        string reason = "", string courseId = "", string courseTitle = "", bool bareSay = false)
    {
        DateTime today = DateTime.Today;
        NormalizeToday();

        if (correct && bareSay)
        {
            Data.TodayBareSentences++;
            string bareKey = today.ToString("yyyy-MM-dd");
            Data.BareHistory[bareKey] = (Data.BareHistory.TryGetValue(bareKey, out int bareDone) ? bareDone : 0) + 1;
            if (Data.BareHistory.Count > 200)
            {
                Data.BareHistory = Data.BareHistory
                    .Where(pair => DateTime.TryParse(pair.Key, out DateTime day) && day >= today.AddDays(-120))
                    .ToDictionary(pair => pair.Key, pair => pair.Value);
            }
        }

        if (correct)
            MistakeBook.MarkCorrect(MistakeBook.Sentence, sentence.Id);
        else
            MistakeBook.RecordWrong(MistakeBook.Sentence, sentence.Id, courseId, courseTitle,
                sentence.Chinese, sentence.English, reason);

        int xp = correct ? 10 + Math.Min(Math.Max(combo - 1, 0), 5) * 2 : 0;
        Data.TotalXp += xp;
        Data.TodaySentences++;

        RegisterStudyDay();

        SentenceMemory memory = GetMemory(sentence.Id);
        memory.Seen++;
        memory.LastSeen = DateTime.Now;
        memory.LastResponseSeconds = responseSeconds;

        if (correct)
        {
            memory.Correct++;
            int newLevel = Math.Min(5, memory.Level + 1);
            // Level 5 是“已经稳定”，直接进入 30 天维持，而不是停在 15 天。
            double baseDays = newLevel >= 5
                ? ReviewIntervals[^1]
                : ReviewIntervals[Math.Max(0, newLevel - 1)];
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
            memory.Level = Math.Max(0, memory.Level - 1);
            memory.Lapses++;
            memory.IntervalDays = 1;
            memory.DueDate = DateTime.Today;
        }

        string dateKey = today.ToString("yyyy-MM-dd");
        DayRecord? record = Data.History.FirstOrDefault(r => r.Date == dateKey);
        if (record == null)
        {
            record = new DayRecord { Date = dateKey };
            Data.History.Add(record);
        }
        record.Count++;
        record.Xp += xp;
        record.Total++;
        if (correct) record.Correct++;

        Data.History = Data.History
            .Where(r => DateTime.TryParse(r.Date, out DateTime date) && date >= today.AddDays(-120))
            .ToList();

        Save();
        return xp;
    }

    /// <summary>
    /// 语法刷题只记“刷了几题、连对多少、错了哪几道”，不写句子记忆、不增加今日句数。
    /// 答错也给 2 XP 参与奖，保证无痛模式不会因为错题掉积极性。
    /// 错题连续回炉答对两次才移出队列，避免蒙对一次就被清掉。
    /// </summary>
    public static int RecordGrammarDrill(string itemId, bool correct, int streak)
    {
        NormalizeToday();
        GrammarDrillProgress progress = Data.GrammarDrill;
        DateTime today = DateTime.Today;
        if (progress.Today?.Date != today)
        {
            progress.Today = today;
            progress.TodayCount = 0;
        }

        progress.Mistakes ??= new Dictionary<string, GrammarDrillMistake>();
        if (!string.IsNullOrWhiteSpace(itemId))
        {
            GrammarDrillMistake? mistake = progress.Mistakes.TryGetValue(itemId, out var existing)
                ? existing
                : null;
            if (correct && mistake != null)
            {
                mistake.Clears++;
                mistake.LastClearAt = DateTime.Now;
                if (mistake.Clears >= 2)
                    progress.Mistakes.Remove(itemId);
                else
                    mistake.DueAt = today.AddDays(1);
            }
            else if (!correct)
            {
                if (mistake == null)
                {
                    mistake = new GrammarDrillMistake();
                    progress.Mistakes[itemId] = mistake;
                }
                mistake.Misses++;
                mistake.Clears = 0;
                mistake.LastWrongAt = DateTime.Now;
                mistake.DueAt = today;
            }
        }

        progress.Total++;
        progress.TodayCount++;
        if (correct) progress.Correct++;
        progress.CurrentStreak = correct ? Math.Max(1, streak) : 0;
        progress.BestStreak = Math.Max(progress.BestStreak, progress.CurrentStreak);
        progress.LastAt = DateTime.Now;

        GrammarDrillItem? drillItem = GrammarDrillBank.Items
            .FirstOrDefault(candidate => string.Equals(candidate.Id, itemId, StringComparison.Ordinal));
        if (drillItem != null)
        {
            string answer = drillItem.AnswerIndex >= 0 && drillItem.AnswerIndex < drillItem.Options.Count
                ? drillItem.Options[drillItem.AnswerIndex]
                : "";
            if (correct)
                MistakeBook.MarkCorrect(MistakeBook.Grammar, drillItem.Id);
            else
                MistakeBook.RecordWrong(MistakeBook.Grammar, drillItem.Id, drillItem.LessonId,
                    drillItem.LessonTitle,
                    drillItem.Sentence.Length > 0 ? drillItem.Sentence : drillItem.Prompt,
                    answer, MistakeBook.ReasonGrammar);

            progress.LessonStats ??= new Dictionary<string, GrammarLessonStat>();
            GrammarLessonStat stat = progress.LessonStats.TryGetValue(drillItem.LessonId, out var existingStat)
                ? existingStat
                : new GrammarLessonStat();
            stat.Attempts++;
            if (correct) stat.Correct++;
            stat.LastAt = DateTime.Now;
            progress.LessonStats[drillItem.LessonId] = stat;
        }

        int xp = correct ? 8 + Math.Min(progress.CurrentStreak, 10) : 2;
        Data.TotalXp += xp;
        RegisterStudyDay();
        Save();
        return xp;
    }

    /// <summary>把课末自己写的那句留在该课统计里，回来还能看到，不用重打。</summary>
    public static void SaveGrammarSentence(string lessonId, string sentence)
    {
        if (string.IsNullOrWhiteSpace(lessonId) || string.IsNullOrWhiteSpace(sentence)) return;
        GrammarDrillProgress progress = Data.GrammarDrill;
        progress.LessonStats ??= new Dictionary<string, GrammarLessonStat>();
        GrammarLessonStat stat = progress.LessonStats.TryGetValue(lessonId, out var existing)
            ? existing
            : new GrammarLessonStat();
        stat.LastSentence = sentence.Trim();
        stat.LastSentenceAt = DateTime.Now;
        progress.LessonStats[lessonId] = stat;
        Save();
    }

    /// <summary>今天到期、值得回炉的错题 ID；按最久没碰的排前面。</summary>
    public static List<string> DueGrammarDrillMistakeIds()
    {
        GrammarDrillProgress progress = Data.GrammarDrill;
        if (progress.Mistakes == null || progress.Mistakes.Count == 0) return new List<string>();
        DateTime today = DateTime.Today;
        return progress.Mistakes
            .Where(pair => pair.Value.DueAt == null || pair.Value.DueAt.Value.Date <= today)
            .OrderBy(pair => pair.Value.LastWrongAt ?? DateTime.MinValue)
            .Select(pair => pair.Key)
            .ToList();
    }

    /// <summary>错题队列里还剩多少道，用于界面提示。</summary>
    public static int GrammarDrillMistakeCount() => Data.GrammarDrill.Mistakes?.Count ?? 0;

    /// <summary>
    /// 开口练只记“说了几句、几句说顺”，不做语音识别，不写句子记忆、不增加今日句数。
    /// 说顺 6 XP，跳过也给 2 XP 参与奖，避免开口变成压力。
    /// </summary>
    public static int RecordGrammarSpeak(bool smooth)
    {
        NormalizeToday();
        GrammarSpeakProgress progress = Data.GrammarSpeak;
        DateTime today = DateTime.Today;
        if (progress.Today?.Date != today)
        {
            progress.Today = today;
            progress.TodayCount = 0;
        }

        progress.Total++;
        progress.TodayCount++;
        if (smooth) progress.Smooth++;
        progress.LastAt = DateTime.Now;

        int xp = smooth ? 6 : 2;
        Data.TotalXp += xp;
        RegisterStudyDay();
        Save();
        return xp;
    }

    /// <summary>标记为生词：立即回炉、记忆等级归零（快捷键 Ctrl+N）。</summary>
    public static void MarkNew(string sentenceId)
    {
        SentenceMemory memory = GetMemory(sentenceId);
        memory.Level = 0;
        memory.DueDate = DateTime.Today;
        memory.LastSeen = DateTime.Now;
        Save();
    }

    /// <summary>标记为已掌握：记忆等级拉满、30 天后再见（快捷键 Ctrl+M）。</summary>
    public static void MarkMastered(string sentenceId)
    {
        SentenceMemory memory = GetMemory(sentenceId);
        memory.Level = 5;
        memory.DueDate = DateTime.Now.AddDays(ReviewIntervals[^1]);
        memory.LastSeen = DateTime.Now;
        memory.Seen = Math.Max(1, memory.Seen);
        Save();
    }

    /// <summary>读取答案页笔记（仅存本机）。</summary>
    public static string GetNote(string sentenceId) =>
        Data.Notes.TryGetValue(sentenceId, out string? note) ? note : "";

    /// <summary>保存答案页笔记（仅存本机）。</summary>
    public static void SetNote(string sentenceId, string note)
    {
        if (string.IsNullOrWhiteSpace(note)) Data.Notes.Remove(sentenceId);
        else Data.Notes[sentenceId] = note;
        Save();
    }

    /// <summary>按句乐部规则把得分率换算为评级：C→B→A→S→SS→SSS（SSS 需 ≥95%）。</summary>
    public static string GradeFor(double accuracyPercent)
    {
        if (accuracyPercent >= 95) return "SSS";
        if (accuracyPercent >= 88) return "SS";
        if (accuracyPercent >= 80) return "S";
        if (accuracyPercent >= 70) return "A";
        if (accuracyPercent >= 60) return "B";
        return "C";
    }

    public static List<SentenceItem> BuildDeckSession(Deck deck, int count = 8)
    {
        DateTime now = DateTime.Now;
        var due = deck.Sentences
            .Where(s => Data.Memory.TryGetValue(s.Id, out SentenceMemory? memory)
                        && memory.Seen > 0
                        && memory.DueDate is DateTime dueDate
                        && dueDate <= now)
            .OrderBy(s => Data.Memory[s.Id].DueDate)
            .ThenByDescending(s => Data.Memory[s.Id].Lapses)
            .Take(Math.Min(2, count))
            .ToList();

        var dueIds = new HashSet<string>(due.Select(s => s.Id));
        // 新句按课内顺序出：课程已经按“由短到长”排好，先练前面的短句，
        // 不再在全部新句里随机抽，避免第一句就跳到长句/难词。
        var fresh = deck.Sentences
            .Where(s => !dueIds.Contains(s.Id))
            .Select((s, index) => new { Sentence = s, Index = index })
            .OrderBy(x =>
            {
                SentenceMemory memory = GetMemory(x.Sentence.Id);
                if (memory.Seen == 0) return 0;
                return 1 + memory.Level;
            })
            .ThenBy(x => x.Index)
            .Select(x => x.Sentence)
            .Take(count - due.Count)
            .ToList();

        var mixed = new List<SentenceItem>(fresh);
        int insertIndex = Math.Min(2, mixed.Count);
        foreach (SentenceItem item in due)
        {
            mixed.Insert(Math.Min(insertIndex, mixed.Count), item);
            insertIndex += 3;
        }
        return mixed.Take(count).ToList();
    }

    public static List<(Deck Deck, SentenceItem Sentence)> GetDueItems(int max = 50)
    {
        DateTime now = DateTime.Now;
        var result = new List<(Deck, SentenceItem)>();
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Deck deck in AllDecks)
        {
            foreach (SentenceItem sentence in deck.Sentences)
            {
                if (Data.Memory.TryGetValue(sentence.Id, out SentenceMemory? memory)
                    && memory.Seen > 0
                    && memory.DueDate is DateTime due
                    && due <= now
                    && seenIds.Add(sentence.Id))
                {
                    result.Add((deck, sentence));
                }
            }
        }
        return result
            .OrderBy(x => Data.Memory[x.Item2.Id].DueDate)
            .ThenByDescending(x => Data.Memory[x.Item2.Id].Lapses)
            .Take(max)
            .ToList();
    }

    /// <summary>
    /// 巩固池：已经到较高等级、但还没到下次复习的句子。
    /// 只抽少量回炉，避免把“已掌握”全量铺成新的复习债。
    /// </summary>
    public static List<(Deck Deck, SentenceItem Sentence)> GetConsolidationItems(int max = 2)
    {
        if (max <= 0) return new List<(Deck, SentenceItem)>();
        DateTime now = DateTime.Now;
        var result = new List<(Deck Deck, SentenceItem Sentence, SentenceMemory Memory)>();
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Deck deck in AllDecks)
        {
            foreach (SentenceItem sentence in deck.Sentences)
            {
                if (!seenIds.Add(sentence.Id)) continue;
                if (!Data.Memory.TryGetValue(sentence.Id, out SentenceMemory? memory)) continue;
                if (memory.Seen <= 0 || memory.Level < 4) continue;
                if (memory.DueDate is not DateTime due || due <= now) continue;
                result.Add((deck, sentence, memory));
            }
        }
        return result
            .OrderByDescending(x => x.Memory.Level)
            .ThenBy(x => x.Memory.LastSeen ?? DateTime.MinValue)
            .Take(max)
            .Select(x => (x.Deck, x.Sentence))
            .ToList();
    }

    /// <summary>
    /// 只数不建列表：首页和复习页每次加载都要这个数，走 GetConsolidationItems(int.MaxValue)
    /// 会把全库 15,080 句次排序一遍再丢掉，纯浪费。
    /// </summary>
    public static int ConsolidationCount()
    {
        DateTime now = DateTime.Now;
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int count = 0;
        foreach (Deck deck in AllDecks)
        {
            foreach (SentenceItem sentence in deck.Sentences)
            {
                if (!seenIds.Add(sentence.Id)) continue;
                if (!Data.Memory.TryGetValue(sentence.Id, out SentenceMemory? memory)) continue;
                if (memory.Seen <= 0 || memory.Level < 4) continue;
                if (memory.DueDate is not DateTime due || due <= now) continue;
                count++;
            }
        }
        return count;
    }

    private static DateTime GetWeekStart(DateTime date)
    {
        int daysSinceMonday = ((int)date.DayOfWeek + 6) % 7;
        return date.Date.AddDays(-daysSinceMonday);
    }

    public static DateTime? GetNextDueDate()
    {
        DateTime now = DateTime.Now;
        DateTime? next = null;
        foreach (SentenceMemory memory in Data.Memory.Values)
        {
            if (memory.Seen == 0 || memory.DueDate is not DateTime due || due <= now) continue;
            if (next == null || due < next) next = due;
        }
        return next;
    }

    /// <summary>记一次“这句是在这门课里练的”。句子记忆仍是全库共享，卡组进度只看这本账。</summary>
    public static void MarkDeckSeen(string? deckId, string sentenceId)
    {
        if (string.IsNullOrWhiteSpace(deckId)) return;
        if (!Data.DeckSeen.TryGetValue(deckId, out HashSet<string>? seen))
        {
            seen = new HashSet<string>(StringComparer.Ordinal);
            Data.DeckSeen[deckId] = seen;
        }
        seen.Add(sentenceId);
    }

    public static StationCheckResult? GetStationCheck(string deckId, int station)
    {
        string key = $"{deckId}:{station}";
        return Data.StationChecks.TryGetValue(key, out StationCheckResult? result) ? result : null;
    }

    /// <summary>记录段末检查成绩；Passed 一旦为 true 不会因为补考失手而回退。</summary>
    public static void RecordStationCheck(string deckId, int station, int score, int total, IEnumerable<string> wrongIds)
    {
        string key = $"{deckId}:{station}";
        if (!Data.StationChecks.TryGetValue(key, out StationCheckResult? result))
        {
            result = new StationCheckResult();
            Data.StationChecks[key] = result;
        }
        result.Attempts++;
        result.LastScore = score;
        result.BestScore = Math.Max(result.BestScore, score);
        result.Passed |= score * 1.0 / Math.Max(1, total) >= 0.8;
        result.LastAt = DateTime.Now;
        result.WrongIds = wrongIds.ToList();
        Save();
    }

    public static (int Learned, int Mastered, int Total) GetDeckProgress(Deck deck)
    {
        int learned = 0;
        int mastered = 0;
        HashSet<string>? exposure = Data.DeckSeen.TryGetValue(deck.Id, out HashSet<string>? seen) ? seen : null;
        foreach (SentenceItem sentence in deck.Sentences)
        {
            if (exposure == null || !exposure.Contains(sentence.Id)) continue;
            learned++;
            if (Data.Memory.TryGetValue(sentence.Id, out SentenceMemory? memory) && memory.Level >= 4)
                mastered++;
        }
        return (learned, mastered, deck.Sentences.Count);
    }

    public static (int Learned, int Mastered, int Total) GetOverallProgress()
    {
        int learned = 0;
        int mastered = 0;
        int total = 0;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Deck deck in AllDecks)
        {
            foreach (SentenceItem sentence in deck.Sentences)
            {
                if (!seen.Add(sentence.Id)) continue;
                total++;
                if (!Data.Memory.TryGetValue(sentence.Id, out SentenceMemory? memory) || memory.Seen == 0) continue;
                learned++;
                if (memory.Level >= 4) mastered++;
            }
        }
        return (learned, mastered, total);
    }

    public static double GetAccuracy()
    {
        int correct = Data.History.Sum(r => r.Correct);
        int total = Data.History.Sum(r => r.Total);
        return total == 0 ? 0 : correct * 100.0 / total;
    }

    public static List<WeekBarItem> GetWeekBars()
    {
        var items = new List<WeekBarItem>();
        string[] labels = { "日", "一", "二", "三", "四", "五", "六" };
        DateTime today = DateTime.Today;
        int max = 1;
        var counts = new List<(DateTime Date, int Count)>();

        for (int offset = 6; offset >= 0; offset--)
        {
            DateTime date = today.AddDays(-offset);
            string key = date.ToString("yyyy-MM-dd");
            int count = Data.History.FirstOrDefault(r => r.Date == key)?.Count ?? 0;
            counts.Add((date, count));
            max = Math.Max(max, count);
        }

        foreach ((DateTime date, int count) in counts)
        {
            // 用平方根压缩极值：66 句仍然最高，但 1 句不会缩成一条看不见的小横线。
            double height = count == 0 ? 6 : 8 + Math.Sqrt(count / (double)max) * 72;
            bool isToday = date == today;
            items.Add(new WeekBarItem
            {
                DayLabel = isToday ? "今天" : labels[(int)date.DayOfWeek],
                Count = count,
                BarHeight = height,
                BarBrush = count == 0 ? Palette.Soft : isToday ? Palette.Coral : Palette.Lime,
                CountBrush = count == 0 ? Palette.Muted : isToday ? Palette.Coral : Palette.Ink,
                DayBrush = isToday ? Palette.Ink : Palette.Muted
            });
        }
        return items;
    }

    public static List<Deck> GetRecommendedDecks(int count = 3)
    {
        // 先推还没刷完的课，再按由简入难排；入门课全部完成后自然轮到场景课。
        var ordered = OrderByLevel(AllDecks).Where(deck => deck.Sentences.Count > 0).ToList();
        var unfinished = ordered.Where(deck =>
        {
            var progress = GetDeckProgress(deck);
            return progress.Learned < progress.Total;
        }).ToList();
        return unfinished.Concat(ordered.Except(unfinished)).Take(count).ToList();
    }

    public static Deck? GetRecommendedDeck()
    {
        // 「今日推荐」从最简单且还没学完的课开始，不把四六级/考研顶到初学者面前。
        var ordered = OrderByLevel(AllDecks).Where(deck => deck.Sentences.Count > 0).ToList();
        return ordered.FirstOrDefault(deck =>
        {
            var progress = GetDeckProgress(deck);
            return progress.Learned < progress.Total;
        }) ?? ordered.FirstOrDefault();
    }

    public static void AddCustomDeck(string title, List<SentenceItem> sentences)
    {
        string deckId = "custom-" + Guid.NewGuid().ToString("N")[..8];
        var deck = new Deck
        {
            Id = deckId,
            Title = title,
            Subtitle = "由你导入的专属练习",
            Level = "自定",
            AccentKey = "purple",
            IsCustom = true,
            Sentences = sentences.Select(sentence =>
            {
                sentence.Id = CanonicalSentenceId(sentence.English);
                return sentence;
            }).ToList()
        };
        Data.CustomDecks.Add(deck);
        Save();
    }

    public static void DeleteCustomDeck(Deck deck)
    {
        Data.DeckSeen.Remove(deck.Id);
        HashSet<string> usedElsewhere = IdsUsedOutside(deck);
        foreach (SentenceItem sentence in deck.Sentences)
        {
            if (!usedElsewhere.Contains(sentence.Id)) Data.Memory.Remove(sentence.Id);
        }
        Data.CustomDecks.Remove(deck);
        if (Data.LastDeckId == deck.Id) Data.LastDeckId = null;
        Save();
    }

    /// <summary>取消在学：清掉本课的曝光进度；只有本课独有的句子才清记忆，共享句保留在别的课里。</summary>
    public static void ResetDeckProgress(Deck deck)
    {
        Data.DeckSeen.Remove(deck.Id);
        HashSet<string> usedElsewhere = IdsUsedOutside(deck);
        foreach (SentenceItem sentence in deck.Sentences)
        {
            if (!usedElsewhere.Contains(sentence.Id)) Data.Memory.Remove(sentence.Id);
        }
        if (Data.LastDeckId == deck.Id) Data.LastDeckId = null;
        Save();
    }

    private static HashSet<string> IdsUsedOutside(Deck deck)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (Deck other in BuiltInDecks.Concat(Data.CustomDecks))
        {
            if (ReferenceEquals(other, deck)) continue;
            foreach (SentenceItem sentence in other.Sentences) ids.Add(sentence.Id);
        }
        return ids;
    }

    public static (List<SentenceItem> Items, int Invalid) ParseImport(string text)
    {
        var items = new List<SentenceItem>();
        int invalid = 0;
        foreach (string rawLine in text.Split('\n'))
        {
            string line = rawLine.Trim();
            if (line.Length == 0) continue;

            string[] parts = line.Split(new[] { '|', '\t' }, 2);
            if (parts.Length < 2 || parts[0].Trim().Length == 0 || parts[1].Trim().Length == 0)
            {
                invalid++;
                continue;
            }

            items.Add(new SentenceItem
            {
                Id = Guid.NewGuid().ToString("N"),
                English = parts[0].Trim(),
                Chinese = parts[1].Trim()
            });
        }
        return (items, invalid);
    }

    /// <summary>
    /// 扫描收件箱，把自动化管道投递的卡组导入 CustomDecks，并把处理过的文件移入 archive。
    /// 返回本次新导入的卡组标题列表（供 UI 提示）。重复投递按卡组 Id 去重。
    /// </summary>
    public static List<string> ImportInbox()
    {
        var imported = new List<string>();
        try
        {
            Directory.CreateDirectory(InboxDirectory);
            Directory.CreateDirectory(InboxArchiveDirectory);

            foreach (string file in Directory.GetFiles(InboxDirectory, "*.*")
                         .Where(f => f.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                                  || f.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                         .OrderBy(f => f))
            {
                try
                {
                    string content = File.ReadAllText(file);
                    Deck? deck = TryParseDeckFile(content);
                    if (deck != null && deck.Sentences.Count > 0)
                    {
                        // 去重：同 Id 或同标题的卡组已存在则跳过
                        bool exists = Data.CustomDecks.Any(d =>
                            d.Id == deck.Id ||
                            string.Equals(d.Title, deck.Title, StringComparison.OrdinalIgnoreCase));
                        if (!exists)
                        {
                            deck.Id = string.IsNullOrWhiteSpace(deck.Id)
                                ? "article-" + Guid.NewGuid().ToString("N")[..8]
                                : deck.Id;
                            deck.IsCustom = true;
                            foreach (var s in deck.Sentences)
                                s.Id = CanonicalSentenceId(s.English);
                            Data.CustomDecks.Add(deck);
                            imported.Add(deck.Title);
                        }
                    }

                    // 无论成功与否都归档，避免反复重试卡死收件箱
                    string archived = Path.Combine(InboxArchiveDirectory,
                        Path.GetFileNameWithoutExtension(file) + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + Path.GetExtension(file));
                    File.Move(file, archived, overwrite: true);
                }
                catch
                {
                    // 单个文件损坏不影响其他文件与正常运行
                }
            }

            if (imported.Count > 0) Save();
        }
        catch
        {
            // 收件箱目录不可访问时静默跳过，不影响应用
        }
        return imported;
    }

    /// <summary>解析卡组文件：优先 JSON（完整音标/词性/成分），兼容 TXT 的 英文|中文 行。</summary>
    public static Deck? TryParseDeckFile(string content)
    {
        string trimmed = content.Trim();
        if (trimmed.StartsWith("{"))
        {
            try
            {
                var payload = JsonSerializer.Deserialize<Deck>(trimmed, JsonOptions);
                if (payload != null && payload.Sentences.Count > 0) return payload;
            }
            catch { /* 落到 TXT 解析 */ }
        }

        // TXT：每行 英文|中文，首行 # 开头作为标题
        var (items, _) = ParseImport(trimmed);
        if (items.Count == 0) return null;
        string title = trimmed.Split('\n')
            .Select(l => l.Trim())
            .FirstOrDefault(l => l.StartsWith("#"))?.TrimStart('#').Trim()
            ?? "每日文章 · " + DateTime.Today.ToString("yyyy-MM-dd");
        return new Deck
        {
            Id = "article-" + DateTime.Today.ToString("yyyyMMdd") + "-" + Guid.NewGuid().ToString("N")[..6],
            Title = title,
            Subtitle = "自动抓取分析 · " + DateTime.Today.ToString("yyyy-MM-dd"),
            Level = "B1",
            AccentKey = "violet",
            Sentences = items.Take(12).ToList(),
            IsCustom = true
        };
    }

    private static readonly List<Deck> FallbackDecks = new()
    {
        new Deck
        {
            Id = "daily-openers",
            Title = "日常开口",
            Subtitle = "10 句高频生活表达，开口不再卡壳",
            Level = "A1",
            AccentKey = "lime",
            Sentences = new List<SentenceItem>
            {
                new() { Id = "daily-1", English = "Could you say that again, please?", Chinese = "你能再说一遍吗？", Hint = "Could you... 是礼貌请求的万能开头。" },
                new() { Id = "daily-2", English = "I'm just looking, thanks.", Chinese = "我只是随便看看，谢谢。", Hint = "逛店时不想被打扰，用这句最自然。" },
                new() { Id = "daily-3", English = "What do you do for fun?", Chinese = "你平时喜欢做什么？", Hint = "比 What's your hobby 更口语。" },
                new() { Id = "daily-4", English = "Let me think about it.", Chinese = "让我考虑一下。", Hint = "委婉拖延，不急着答应。" },
                new() { Id = "daily-5", English = "I'll be there in five minutes.", Chinese = "我五分钟后到。", Hint = "in + 时间段，表示多久之后。" },
                new() { Id = "daily-6", English = "That sounds like a great idea.", Chinese = "听起来是个好主意。", Hint = "sound like + 名词，表示听起来像。" },
                new() { Id = "daily-7", English = "How was your day?", Chinese = "你今天过得怎么样？", Hint = "见面寒暄的高频句。" },
                new() { Id = "daily-8", English = "I couldn't agree more.", Chinese = "我完全同意。", Hint = "couldn't agree more 是最高程度的赞同。" },
                new() { Id = "daily-9", English = "It's up to you.", Chinese = "由你决定。", Hint = "把选择权交给对方。" },
                new() { Id = "daily-10", English = "Can I get a glass of water?", Chinese = "可以给我一杯水吗？", Hint = "点单时 Can I get... 最常用。" }
            }
        },
        new Deck
        {
            Id = "travel-survival",
            Title = "旅行生存",
            Subtitle = "机场、酒店、餐厅，10 句够用",
            Level = "A2",
            AccentKey = "sky",
            Sentences = new List<SentenceItem>
            {
                new() { Id = "travel-1", English = "How do I get to the station?", Chinese = "去车站怎么走？", Hint = "问路时 get to 表示到达。" },
                new() { Id = "travel-2", English = "I'd like to check in, please.", Chinese = "我想办理入住。", Hint = "I'd like to... 比 I want 更礼貌。" },
                new() { Id = "travel-3", English = "Is breakfast included?", Chinese = "包含早餐吗？", Hint = "被动语态 be + included。" },
                new() { Id = "travel-4", English = "Could you recommend a good restaurant?", Chinese = "能推荐一家不错的餐厅吗？", Hint = "recommend + 名词，直接给建议。" },
                new() { Id = "travel-5", English = "I'm staying for two nights.", Chinese = "我住两晚。", Hint = "stay for + 时间段。" },
                new() { Id = "travel-6", English = "Where can I buy a ticket?", Chinese = "我在哪里可以买票？", Hint = "疑问词 + can I + 动词原形。" },
                new() { Id = "travel-7", English = "Could we have the bill, please?", Chinese = "请结账。", Hint = "英式用 bill，美式常用 check。" },
                new() { Id = "travel-8", English = "Do you accept credit cards?", Chinese = "你们接受信用卡吗？", Hint = "accept 表示接受某种支付方式。" },
                new() { Id = "travel-9", English = "I think I left my bag here.", Chinese = "我想我把包落在这里了。", Hint = "leave 的过去式 left，表示遗落。" },
                new() { Id = "travel-10", English = "What time does it open?", Chinese = "它几点开门？", Hint = "第三人称单数用 does + 动词原形。" }
            }
        },
        new Deck
        {
            Id = "sentence-boost",
            Title = "句子加油站",
            Subtitle = "8 句短句，练完很上头",
            Level = "B1",
            AccentKey = "coral",
            Sentences = new List<SentenceItem>
            {
                new() { Id = "boost-1", English = "The best way out is always through.", Chinese = "最好的出路永远是穿过。", Hint = "through 既指穿过，也指熬过去。" },
                new() { Id = "boost-2", English = "What we think, we become.", Chinese = "我们想什么，就会成为什么。", Hint = "what 引导主语从句。" },
                new() { Id = "boost-3", English = "Small steps every day.", Chinese = "每天迈出一小步。", Hint = "省略句，适合当座右铭。" },
                new() { Id = "boost-4", English = "Fall seven times, stand up eight.", Chinese = "七次跌倒，八次站起。", Hint = "祈使句并列，节奏感强。" },
                new() { Id = "boost-5", English = "Done is better than perfect.", Chinese = "完成胜过完美。", Hint = "done 作主语，表示做完的事。" },
                new() { Id = "boost-6", English = "The journey is the reward.", Chinese = "旅程本身就是奖赏。", Hint = "抽象名词作表语。" },
                new() { Id = "boost-7", English = "Make it count.", Chinese = "让它有意义。", Hint = "it 指当下这件事。" },
                new() { Id = "boost-8", English = "Stay hungry, stay foolish.", Chinese = "求知若饥，虚心若愚。", Hint = "stay + 形容词，保持某种状态。" }
            }
        },
        new Deck
        {
            Id = "exam-upgrade",
            Title = "专升本高频",
            Subtitle = "四川专升本英语，基础句打底",
            Level = "A2",
            AccentKey = "purple",
            Sentences = new List<SentenceItem>
            {
                new() { Id = "up-1", English = "I get up early every day.", Chinese = "我每天早起。", Hint = "get up 起床；every day 每天。" },
                new() { Id = "up-2", English = "We help each other.", Chinese = "我们互相帮助。", Hint = "each other 互相，固定搭配。" },
                new() { Id = "up-3", English = "She is my good friend.", Chinese = "她是我的好朋友。", Hint = "系动词 is + 名词短语作表语。" },
                new() { Id = "up-4", English = "English is not hard.", Chinese = "英语不难。", Hint = "not + 形容词，构成否定。" },
                new() { Id = "up-5", English = "I like reading books.", Chinese = "我喜欢读书。", Hint = "like + 动名词 reading，表示爱好。" },
                new() { Id = "up-6", English = "Time is money.", Chinese = "时间就是金钱。", Hint = "系动词 is 连接两个抽象名词。" },
                new() { Id = "up-7", English = "Where there is a will, there is a way.", Chinese = "有志者事竟成。", Hint = "where 引导地点状语从句，固定谚语。" },
                new() { Id = "up-8", English = "Practice makes perfect.", Chinese = "熟能生巧。", Hint = "make + 宾语 + 形容词，表示“使……”。" },
                new() { Id = "up-9", English = "Believe in yourself.", Chinese = "相信你自己。", Hint = "believe in 相信；yourself 反身代词。" },
                new() { Id = "up-10", English = "Never stop learning.", Chinese = "永不停止学习。", Hint = "stop + 动名词，表示停止正在做的事。" }
            }
        },
        new Deck
        {
            Id = "exam-cet",
            Title = "四六级核心",
            Subtitle = "高频句型，写作口语都能用",
            Level = "B1",
            AccentKey = "yellow",
            Sentences = new List<SentenceItem>
            {
                new() { Id = "cet-1", English = "We should protect the environment.", Chinese = "我们应该保护环境。", Hint = "should + 动词原形，表建议。" },
                new() { Id = "cet-2", English = "It is important to learn English well.", Chinese = "学好英语很重要。", Hint = "It is + 形容词 + to do，形式主语结构。" },
                new() { Id = "cet-3", English = "Hard work leads to success.", Chinese = "努力带来成功。", Hint = "lead to 导致；to 是介词。" },
                new() { Id = "cet-4", English = "Reading helps me relax.", Chinese = "阅读帮我放松。", Hint = "help sb (to) do，to 可省略。" },
                new() { Id = "cet-5", English = "I look forward to your reply.", Chinese = "期待你的回复。", Hint = "look forward to 中 to 是介词，后接名词。" },
                new() { Id = "cet-6", English = "Success needs time and patience.", Chinese = "成功需要时间和耐心。", Hint = "need + 名词作宾语。" },
                new() { Id = "cet-7", English = "We must work together as a team.", Chinese = "我们必须团队协作。", Hint = "as a team 作为一个团队。" },
                new() { Id = "cet-8", English = "Little by little, day by day.", Chinese = "一点一点，日积月累。", Hint = "by 表示逐步，重复结构加强语气。" }
            }
        },
        new Deck
        {
            Id = "exam-kaoyan",
            Title = "考研进阶",
            Subtitle = "长难句拆解，练出语感",
            Level = "B2",
            AccentKey = "coral",
            Sentences = new List<SentenceItem>
            {
                new() { Id = "ky-1", English = "The more you practice, the better you get.", Chinese = "练得越多越好。", Hint = "the + 比较级…, the + 比较级…，越……越……。" },
                new() { Id = "ky-2", English = "What matters most is attitude.", Chinese = "最重要的是态度。", Hint = "what 引导主语从句。" },
                new() { Id = "ky-3", English = "Only in this way can we succeed.", Chinese = "唯此方能成功。", Hint = "only + 状语置于句首，主句部分倒装。" },
                new() { Id = "ky-4", English = "We should think before we act.", Chinese = "三思而后行。", Hint = "before 引导时间状语从句。" },
                new() { Id = "ky-5", English = "It takes years to master a skill.", Chinese = "掌握一门技能需要多年。", Hint = "It takes + 时间 + to do，做某事花费多久。" },
                new() { Id = "ky-6", English = "Never give up on your dreams.", Chinese = "永远别放弃梦想。", Hint = "give up on 放弃；祈使句表劝勉。" }
            }
        }
    };

    // 在 FallbackDecks 之后声明，保证加载失败回退时它已初始化
    private static readonly List<Deck> BuiltInDecks = LoadBuiltInDecks();
}
