using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;

namespace SentenceGym;

/// <summary>词与词之间的两种关系：易混词组、例句中同现。</summary>
public enum GraphRelation
{
    Confusable,
    CoOccurrence
}

public sealed class GraphLink
{
    public required string From { get; init; }
    public required string To { get; init; }
    public required GraphRelation Kind { get; init; }
    public required string Label { get; init; }
    public int Weight { get; init; } = 1;
}

public sealed class GraphNeighbor
{
    public required string Word { get; init; }
    public required GraphRelation Kind { get; init; }
    public required string Label { get; init; }
    public int Weight { get; init; }
}

/// <summary>左侧单词索引的一行。</summary>
public sealed class WordIndexItem
{
    public required string Word { get; init; }
    public required string Meaning { get; init; }
    public int Band { get; init; }
    public required string Mastery { get; init; }
    public Brush MasteryColor { get; init; } = Brushes.Transparent;
    public bool Confusable { get; init; }
    public string BandText => $"第 {Band} 档" + (Confusable ? " · 易混" : "");
}

/// <summary>
/// 词汇关系图的数据层。关系来源：
/// 1) pairs.json 的易混词组（组内两两相连）；
/// 2) 每个词条例句里共同出现的其他词表词（屈折形态还原后连边）。
/// 惰性构建一次，界面搜索/点击只做查询。
/// </summary>
public static class VocabGraph
{
    private static readonly Regex TokenRegex = new(@"[A-Za-z][A-Za-z'-]*", RegexOptions.Compiled);

    /// <summary>这些词几乎出现在每个例句里，连边只会把图糊成一团，不作为邻居展示。</summary>
    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "a", "an", "and", "or", "but", "of", "to", "in", "on", "at", "for", "with",
        "is", "are", "was", "were", "be", "been", "it", "its", "this", "that", "these", "those",
        "i", "you", "he", "she", "we", "they", "me", "him", "her", "us", "them",
        "my", "your", "his", "our", "their", "as", "from", "by", "not", "no", "if", "so"
    };

    private sealed class GraphData
    {
        public readonly Dictionary<string, CoreWord> Entries = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, string> Canonical = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, List<GraphLink>> Adj = new(StringComparer.OrdinalIgnoreCase);
        public readonly HashSet<string> ConfusableWords = new(StringComparer.OrdinalIgnoreCase);
    }

    private static readonly Lazy<GraphData> DataLazy = new(BuildGraph);
    private static GraphData Data => DataLazy.Value;

    private static GraphData BuildGraph()
    {
        var data = new GraphData();

        foreach (CoreWord word in VocabStore.AllWords)
        {
            if (string.IsNullOrWhiteSpace(word.Word)) continue;
            data.Entries[word.Word] = word;
            data.Canonical[word.Word] = word.Word;
            data.Adj[word.Word] = new List<GraphLink>();
        }

        // 易混词组：组内的词两两相连，标签保留整组标题，点线就知道是哪一组
        foreach (ConfusableGroup group in VocabStore.AllGroups)
        {
            var names = group.Items.Select(item => item.Word)
                .Where(name => data.Canonical.ContainsKey(name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(name => data.Canonical[name])
                .ToList();
            foreach (string name in names) data.ConfusableWords.Add(name);
            for (int i = 0; i < names.Count; i++)
                for (int j = i + 1; j < names.Count; j++)
                    AddLink(data, names[i], names[j], GraphRelation.Confusable, group.Title, 1);
        }

        // 例句同现：token 先还原成词典里的原形，再在两端之间连一条带权重的边
        var formToBase = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string baseWord in data.Canonical.Values)
        {
            foreach (string form in WordForms.Candidates(baseWord))
                if (form.Length > 1) formToBase.TryAdd(form, baseWord);
        }

        var counts = new Dictionary<(string, string), int>();
        foreach (CoreWord word in VocabStore.AllWords)
        {
            if (string.IsNullOrWhiteSpace(word.Example) || string.IsNullOrWhiteSpace(word.Word)) continue;
            var tokens = TokenRegex.Matches(word.Example)
                .Select(match => match.Value.ToLowerInvariant())
                .Where(token => token.Length > 1 && !StopWords.Contains(token))
                .Distinct(StringComparer.OrdinalIgnoreCase);

            foreach (string token in tokens)
            {
                if (!formToBase.TryGetValue(token, out string? other)) continue;
                if (string.Equals(other, word.Word, StringComparison.OrdinalIgnoreCase)) continue;
                (string, string) pair = Pair(word.Word, other);
                counts[pair] = counts.GetValueOrDefault(pair) + 1;
            }
        }

        foreach (var (pair, weight) in counts)
            AddLink(data, pair.Item1, pair.Item2, GraphRelation.CoOccurrence, "例句中同现", weight);

        return data;
    }

    private static (string, string) Pair(string a, string b) =>
        string.Compare(a, b, StringComparison.OrdinalIgnoreCase) <= 0
            ? (a.ToLowerInvariant(), b.ToLowerInvariant())
            : (b.ToLowerInvariant(), a.ToLowerInvariant());

    private static void AddLink(GraphData data, string a, string b, GraphRelation kind, string label, int weight)
    {
        if (!data.Canonical.TryGetValue(a, out string? from) ||
            !data.Canonical.TryGetValue(b, out string? to) ||
            string.Equals(from, to, StringComparison.OrdinalIgnoreCase)) return;

        List<GraphLink> links = data.Adj[from];
        if (links.Any(link => link.Kind == kind &&
                              string.Equals(link.To, to, StringComparison.OrdinalIgnoreCase))) return;

        var linkBothWays = new GraphLink { From = from, To = to, Kind = kind, Label = label, Weight = weight };
        links.Add(linkBothWays);
        data.Adj[to].Add(new GraphLink { From = to, To = from, Kind = kind, Label = label, Weight = weight });
    }

    /// <summary>索引：英文片段或中文释义命中即可，按梯队排。</summary>
    public static IReadOnlyList<WordIndexItem> Index(string query = "")
    {
        string q = (query ?? "").Trim();
        return Data.Entries.Values
            .Where(word => q.Length == 0 ||
                           word.Word.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                           word.Meaning.Contains(q, StringComparison.Ordinal))
            .OrderBy(word => word.Band)
            .ThenBy(word => word.Word, StringComparer.OrdinalIgnoreCase)
            .Select(word => new WordIndexItem
            {
                Word = word.Word,
                Meaning = word.Meaning,
                Band = word.Band,
                Mastery = MasteryOf(word.Id),
                MasteryColor = MasteryColorOf(word.Id),
                Confusable = Data.ConfusableWords.Contains(word.Word)
            })
            .ToList();
    }

    public static CoreWord? Entry(string word) =>
        Data.Entries.TryGetValue(word, out CoreWord? entry) ? entry : null;

    public static string MasteryOfWord(string word) =>
        Data.Entries.TryGetValue(word, out CoreWord? entry) ? MasteryOf(entry.Id) : "未学";

    /// <summary>默认展示的词：易混词组里关联最多的那个，打开就能看到成型的图。</summary>
    public static string? FeaturedWord() =>
        Data.ConfusableWords
            .OrderByDescending(word => Data.Adj[word].Count)
            .ThenBy(word => word, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();

    /// <summary>取一个词的邻居：易混优先，其次例句同现按次数降序。</summary>
    public static IReadOnlyList<GraphNeighbor> Neighbors(string word, bool confusable, bool coOccurrence, int max = 14)
    {
        if (!Data.Adj.TryGetValue(word, out List<GraphLink>? links)) return Array.Empty<GraphNeighbor>();

        return links
            .Where(link => (link.Kind == GraphRelation.Confusable && confusable) ||
                           (link.Kind == GraphRelation.CoOccurrence && coOccurrence))
            .OrderBy(link => link.Kind == GraphRelation.Confusable ? 0 : 1)
            .ThenByDescending(link => link.Weight)
            .ThenBy(link => link.To, StringComparer.OrdinalIgnoreCase)
            .Take(max)
            .Select(link => new GraphNeighbor
            {
                Word = link.To,
                Kind = link.Kind,
                Label = link.Label,
                Weight = link.Weight
            })
            .ToList();
    }

    private static string MasteryOf(string id)
    {
        if (!DataStore.Data.Words.TryGetValue(id, out WordMemory? memory)) return "未学";
        return memory.Level >= 3 ? "已掌握" : memory.Seen > 0 ? "在学" : "未学";
    }

    private static Brush MasteryColorOf(string id)
    {
        string key = !DataStore.Data.Words.TryGetValue(id, out WordMemory? memory) ? "SoftBrush"
            : memory.Level >= 3 ? "SuccessBrush"
            : memory.Seen > 0 ? "YellowBrush"
            : "SoftBrush";
        return Application.Current?.TryFindResource(key) as Brush ?? Brushes.Gray;
    }
}
