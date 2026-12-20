using System.Text.RegularExpressions;

namespace SentenceGym;

/// <summary>
/// 一句话，以及这句话里能抓到的词库词条。
/// 一个句子往往同时承载好几个词（The bus is late. → the / bus / late），
/// 这就是「句学词」能成立的前提：词不是孤立的词卡，而是从句子里被认出来的。
/// </summary>
public sealed class SentenceRef
{
    public required string Text { get; init; }
    public string Chinese { get; init; } = "";

    /// <summary>own = 这个词自己的例句；peer = 别的词的例句里正好含它；deck = 课程/自定义句子。</summary>
    public string Source { get; init; } = "own";

    /// <summary>这个句子是谁的例句（deck 句子为空）。用来判断「这句本来就是给它配的」。</summary>
    public string OwnerKey { get; init; } = "";

    /// <summary>句子里命中的词条（不含标点），按出现顺序。</summary>
    public IReadOnlyList<CoreWord> Words { get; init; } = Array.Empty<CoreWord>();

    /// <summary>来源标签，答案页用来交代「这句哪来的」。</summary>
    public string Origin { get; init; } = "";

    public int WordCount => Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;

    public bool HasChinese => !string.IsNullOrWhiteSpace(Chinese);
}

/// <summary>
/// 句-词倒排索引：句子 → 句中含哪些词条，以及反过来 词条 → 哪些句子能复现它。
/// 建索引只做一次（Lazy），之后练习页每次取例句都是字典查询。
/// </summary>
public static class SentenceIndex
{
    private sealed class Index
    {
        public Dictionary<string, List<SentenceRef>> ByWord { get; } = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>每个词能复现的句子总数（不受展示上限截断，界面报数用它）。</summary>
        public Dictionary<string, int> Counts { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<SentenceRef> All { get; } = new();

        /// <summary>词形 → 词条。逐词渲染卡片时按 token 查它，避免每句重建一遍。</summary>
        public Dictionary<string, CoreWord> FormMap { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>原形 → 词条。is / was 这类自己就是词条的，别被 be 的形态表抢走音标。</summary>
        public Dictionary<string, CoreWord> ExactMap { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private static Lazy<Index> _lazy = new(Build);

    /// <summary>导入新课程后要重建，否则新句子进不了倒排表。</summary>
    public static void Invalidate() => _lazy = new Lazy<Index>(Build);

    private static Index Cached => _lazy.Value;

    // ---------------------------------------------------------------- 建索引

    private static readonly Regex TokenPattern =
        new(@"[A-Za-z][A-Za-z'\-]*", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static Index Build()
    {
        var index = new Index();
        var formMap = BuildFormMap();
        foreach (var pair in formMap) index.FormMap[pair.Key] = pair.Value;
        foreach (CoreWord word in VocabStore.AllWords)
            if (!string.IsNullOrWhiteSpace(word.Word) && word.Word.Trim().Length >= 1)
                index.ExactMap.TryAdd(word.Word.Trim(), word);

        // 每个词条自己的例句：归属明确，答案可以带上整句中文
        foreach (CoreWord word in VocabStore.AllWords)
        {
            if (string.IsNullOrWhiteSpace(word.Example)) continue;
            Add(index, formMap, word.Example, word.ExampleZh, "own",
                OriginOf(word), force: word);
        }

        // 课程句子（含自定义导入）：句子账与词账在这里接上。
        // easy-path 是 easy-01/02/03 的虚拟拼课，句子 Id 与原课共用，跳过以免重复计数。
        foreach (Deck deck in DataStore.AllDecks)
        {
            if (deck.Id == "easy-path") continue;
            foreach (SentenceItem sentence in deck.Sentences)
            {
                if (string.IsNullOrWhiteSpace(sentence.English)) continue;
                Add(index, formMap, sentence.English, sentence.Chinese, "deck", deck.Title, force: null);
            }
        }

        return index;
    }

    private static string OriginOf(CoreWord word) =>
        word.Cet4Rank > 0 ? $"四级 No.{word.Cet4Rank}" : $"第 {word.Band} 档高频词";

    /// <summary>词形 → 词条。原形和屈折形态都登记，句子里的 works / went / studying 才认得出。</summary>
    private static Dictionary<string, CoreWord> BuildFormMap()
    {
        var map = new Dictionary<string, CoreWord>(StringComparer.OrdinalIgnoreCase);
        foreach (CoreWord word in VocabStore.AllWords)
        {
            string baseForm = word.Word.Trim();
            if (baseForm.Length < 2) continue;
            map.TryAdd(baseForm, word);

            if (WordForms.Irregular.TryGetValue(baseForm.ToLowerInvariant(), out var irregular))
                foreach (WordForms.Inflection form in irregular)
                    map.TryAdd(form.Form, word);

            foreach (WordForms.Inflection form in WordForms.Inflections(baseForm))
                map.TryAdd(form.Form, word);
        }
        return map;
    }

    private static void Add(Index index, Dictionary<string, CoreWord> formMap, string text,
        string chinese, string source, string origin, CoreWord? force)
    {
        var hits = new List<CoreWord>();
        if (force != null) hits.Add(force);

        foreach (Match match in TokenPattern.Matches(text))
        {
            if (!formMap.TryGetValue(match.Value, out CoreWord? word)) continue;
            if (hits.Any(h => SameKey(h, word))) continue;
            hits.Add(word);
        }
        if (hits.Count == 0) return;

        var sentence = new SentenceRef
        {
            Text = text.Trim(),
            Chinese = (chinese ?? "").Trim(),
            Source = source,
            Origin = origin,
            OwnerKey = force?.Id ?? "",
            Words = hits
        };
        index.All.Add(sentence);

        foreach (CoreWord word in hits)
        {
            index.Counts[word.Id] = index.Counts.TryGetValue(word.Id, out int seen) ? seen + 1 : 1;

            if (!index.ByWord.TryGetValue(word.Id, out List<SentenceRef>? list))
            {
                list = new List<SentenceRef>();
                index.ByWord[word.Id] = list;
            }
            // 每个词留几条候选就够排序用了，不至于把内存堆成句子仓库
            if (list.Count < 8) list.Add(sentence);
        }
    }

    private static bool SameKey(CoreWord a, CoreWord b) =>
        string.Equals(a.Id, b.Id, StringComparison.OrdinalIgnoreCase);

    // ---------------------------------------------------------------- 查询

    /// <summary>
    /// 把一句话拆成逐词卡：每个词都带上音标 / 词性 / 中文，查不到就留空——卡片照样画。
    /// 输入页与答案页共用它，保证同一个词在两边长得一模一样。
    /// Text 保留原片（含句点、问号），查词用片内的字母部分。
    /// </summary>
    public static List<WordToken> Describe(string text)
    {
        var result = new List<WordToken>();
        if (string.IsNullOrWhiteSpace(text)) return result;

        foreach (string piece in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var token = new WordToken { Text = piece };
            Match match = TokenPattern.Match(piece);
            CoreWord? word = null;
            if (match.Success)
            {
                // 先认原形：is / was / does 自己就是词条，不能被 be / do 的形态表抢走音标
                Cached.ExactMap.TryGetValue(match.Value, out word);
                if (word == null) Cached.FormMap.TryGetValue(match.Value, out word);
            }

            if (word != null)
            {
                token.Phonetic = word.Phonetic;
                token.PartOfSpeech = VocabStore.PosLabel(word.PartOfSpeech);
                token.Meaning = word.Meaning;
            }
            else if (match.Success)
            {
                var detail = Lexicon.GetDetail(match.Value);
                token.Phonetic = detail.Phonetic;
                token.PartOfSpeech = detail.PartOfSpeech;
                token.Meaning = detail.Meaning;
            }
            result.Add(token);
        }
        return result;
    }

    /// <summary>这个句子能抓到哪些词条（句子账回填词账时用）。</summary>
    public static IReadOnlyList<CoreWord> WordsIn(string sentenceText)
    {
        string text = (sentenceText ?? "").Trim();
        if (text.Length == 0) return Array.Empty<CoreWord>();
        SentenceRef? hit = Cached.All.FirstOrDefault(s => string.Equals(s.Text, text, StringComparison.OrdinalIgnoreCase));
        if (hit != null) return hit.Words;

        // 没在索引里（比如临时输入的新句子），现场解析一次
        var formMap = BuildFormMap();
        var hits = new List<CoreWord>();
        foreach (Match match in TokenPattern.Matches(text))
        {
            if (!formMap.TryGetValue(match.Value, out CoreWord? word)) continue;
            if (hits.Any(h => SameKey(h, word))) continue;
            hits.Add(word);
        }
        return hits;
    }

    /// <summary>能复现某个词的所有句子，按「语境好坏」排序。</summary>
    public static IReadOnlyList<SentenceRef> SentencesFor(string wordKey, int max = 4)
    {
        if (string.IsNullOrWhiteSpace(wordKey)) return Array.Empty<SentenceRef>();
        if (!Cached.ByWord.TryGetValue(wordKey, out List<SentenceRef>? list)) return Array.Empty<SentenceRef>();
        return list.OrderByDescending(Score).Take(max).ToList();
    }

    /// <summary>
    /// 首选例句：优先这个词自己配的、长度够撑语境的句子；
    /// 自己的句子太短（比如 The bus is late. 只有 4 词）就退到别人的句子里挑最丰富的。
    /// 这样连续练两个词时不容易撞上同一句。
    /// </summary>
    public static SentenceRef? BestFor(string wordKey, CoreWord? word = null)
    {
        IReadOnlyList<SentenceRef> candidates = SentencesFor(wordKey, 8);
        if (candidates.Count == 0) return null;

        SentenceRef? own = candidates
            .Where(s => string.Equals(s.OwnerKey, wordKey, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(s => Math.Min(s.Words.Count, 5))
            .ThenByDescending(Score)
            .FirstOrDefault();
        if (own != null && own.WordCount >= 4) return own;

        if (word != null)
        {
            // 挑「这句里除了它还能抓到别的词」的句子——一句多词才是句子记忆
            SentenceRef? richest = candidates
                .Where(s => s.Words.Any(w => SameKey(w, word)))
                .OrderByDescending(s => Math.Min(s.Words.Count, 5))
                .ThenByDescending(Score)
                .FirstOrDefault();
            if (richest != null) return richest;
        }
        return own ?? candidates[0];
    }

    /// <summary>
    /// 一句话里除了目标词之外还能顺带收的词条。
    /// is / be 这种同一词位的不同词形不算「另一个词」，否则「同句还能收 N 词」会虚高。
    /// </summary>
    public static IReadOnlyList<CoreWord> PeersOf(SentenceRef sentence, CoreWord target) =>
        sentence.Words
            .Where(w => !SameKey(w, target) && !SharesLexeme(w, target))
            .ToList();

    /// <summary>两个词条是不是同一个词的不同形态（is / be、meet / meeting）。</summary>
    private static bool SharesLexeme(CoreWord a, CoreWord b)
    {
        if (string.Equals(a.Word, b.Word, StringComparison.OrdinalIgnoreCase)) return true;
        return FormsOf(a.Word).Contains(b.Word) || FormsOf(b.Word).Contains(a.Word);
    }

    private static HashSet<string> FormsOf(string word)
    {
        var forms = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { word };
        if (WordForms.Irregular.TryGetValue(word.ToLowerInvariant(), out var irregular))
            foreach (WordForms.Inflection form in irregular) forms.Add(form.Form);
        foreach (WordForms.Inflection form in WordForms.Inflections(word)) forms.Add(form.Form);
        return forms;
    }

    /// <summary>语境分：6–14 词的句子最好读，太短没语境，太长记不住。</summary>
    private static double Score(SentenceRef sentence)
    {
        double baseScore = sentence.Source switch
        {
            "deck" => 30,
            "own" => 20,
            _ => 10
        };
        // 词卡里的“再见到它”优先给轻松入门的短句，避免初学者点开词卡先看到长句。
        if (sentence.Origin.Contains("轻松入门", StringComparison.OrdinalIgnoreCase))
            baseScore += 12;
        int n = sentence.WordCount;
        double lengthBonus = n switch
        {
            <= 3 => -6,
            <= 5 => 2,
            <= 12 => 6,
            <= 18 => 1,
            _ => -8
        };
        return baseScore + lengthBonus + Math.Min(sentence.Words.Count, 4);
    }

    public static int SentenceCount => Cached.All.Count;

    /// <summary>某个词能复现它的句子总数（真数，不按展示上限截断）。</summary>
    public static int SentenceCountFor(string wordKey) =>
        wordKey != null && Cached.Counts.TryGetValue(wordKey, out int count) ? count : 0;
}
