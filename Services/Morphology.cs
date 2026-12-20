using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SentenceGym;

/// <summary>
/// 构词拆解：前缀 / 词根 / 后缀。
///
/// 保守原则：拆完必须能对上词表里真实存在的词、或者已知词根，否则一律返回空。
/// 错的词源比没有词源更坏——把 under 拆成 un- + der 会让人记错，
/// 所以这里宁可大面积留空，也不猜。
/// </summary>
public static class Morphology
{
    private sealed class Part
    {
        [JsonPropertyName("p")] public string P { get; set; } = "";
        [JsonPropertyName("z")] public string Z { get; set; } = "";
    }

    private sealed class MorphFile
    {
        [JsonPropertyName("prefixes")] public List<Part> Prefixes { get; set; } = new();
        [JsonPropertyName("suffixes")] public List<Part> Suffixes { get; set; } = new();
        [JsonPropertyName("roots")] public List<Part> Roots { get; set; } = new();
    }

    private static readonly Lazy<MorphFile?> Data = new(Load);

    /// <summary>词表里真实存在的词（小写）。拆完的剩余部分必须落在这里面。</summary>
    private static readonly Lazy<HashSet<string>> VocabSet = new(() =>
        VocabStore.AllWords.Select(w => w.Word.ToLowerInvariant()).ToHashSet());

    private static readonly Lazy<Dictionary<string, string>> MeaningMap = new(() =>
    {
        var map = new Dictionary<string, string>();
        foreach (CoreWord word in VocabStore.AllWords)
        {
            string key = word.Word.ToLowerInvariant();
            if (map.ContainsKey(key)) continue;
            map[key] = word.Meaning ?? "";
        }
        return map;
    });

    private static MorphFile? Load()
    {
        try
        {
            string file = Path.Combine(AppContext.BaseDirectory, "Resources", "words", "morphology.json");
            if (!File.Exists(file)) return null;
            return JsonSerializer.Deserialize<MorphFile>(File.ReadAllText(file),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch
        {
            return null;
        }
    }

    /// <summary>释义太长会把一行撑爆，构词提示只需要一个提示词。</summary>
    private static string Shorten(string meaning)
    {
        string text = (meaning ?? "").Trim();
        int cut = text.IndexOfAny(new[] { '；', ';', '，' });
        if (cut > 0) text = text[..cut];
        return text.Length <= 10 ? text : text[..10];
    }

    /// <summary>
    /// 词表词的中文，用于「+ happy（快乐）」这种提示。
    /// 多义词一律不给释义——recall 的 call 是「叫」不是「打电话」，
    /// 挑错义项比不写释义更能误导人。
    /// </summary>
    private static string Gloss(string word)
    {
        if (!MeaningMap.Value.TryGetValue(word, out string? raw)) return "";
        string meaning = (raw ?? "").Trim();
        if (meaning.Length == 0) return "";
        if (meaning.Contains('；') || meaning.Contains(';') || meaning.Contains('/') || meaning.Contains('、'))
            return "";
        string shortForm = Shorten(meaning);
        return shortForm.Length > 0 ? $"（{shortForm}）" : "";
    }

    /// <summary>
    /// 拆一个词。返回形如 `un-（不）+ happy（快乐）`；拆不出来返回空字符串。
    /// </summary>
    public static string Describe(string word)
    {
        if (string.IsNullOrWhiteSpace(word)) return "";
        string w = word.Trim().ToLowerInvariant();
        if (w.Length < 5 || !w.All(char.IsLetter)) return "";
        if (Blocked.Contains(w)) return "";

        MorphFile? data = Data.Value;
        if (data == null || data.Prefixes.Count == 0) return "";

        // ① 整词先看后缀：really = real + ly 比 re- + all 更自然，所以后缀优先于前缀
        if (TrySuffix(data, w, out string body, out Part only))
            return $"{body}{Gloss(body)} + -{only.P}（{only.Z}）";

        foreach (Part prefix in data.Prefixes.OrderByDescending(p => p.P.Length))
        {
            if (!w.StartsWith(prefix.P, StringComparison.Ordinal)) continue;
            string rest = w[prefix.P.Length..];
            if (rest.Length < 3) continue;

            // ② 剩余部分正好是明确词根：report = re + port（搬运），不是 re + port（港口）
            Part? exactRoot = data.Roots.FirstOrDefault(r => r.P == rest);
            if (exactRoot != null)
                return $"{prefix.P}-（{prefix.Z}）+ {exactRoot.P}（{exactRoot.Z}）";

            // ③ 剩余部分以词根开头：remember = re + mem（记忆），而不是 re + member（成员）
            Part? root = data.Roots
                .OrderByDescending(r => r.P.Length)
                .FirstOrDefault(r => r.P.Length >= 3
                                     && rest.StartsWith(r.P, StringComparison.Ordinal)
                                     && rest.Length - r.P.Length <= 3);
            if (root != null)
                return $"{prefix.P}-（{prefix.Z}）+ {root.P}（{root.Z}）";

            // ④ 剩余部分是词表里的独立词 + 后缀
            if (TrySuffix(data, rest, out string stem, out Part suffix))
                return $"{prefix.P}-（{prefix.Z}）+ {stem}{Gloss(stem)} + -{suffix.P}（{suffix.Z}）";

            // ⑤ 剩余部分就是词表里的独立词
            if (VocabSet.Value.Contains(rest) && rest.Length >= 4)
                return $"{prefix.P}-（{prefix.Z}）+ {rest}{Gloss(rest)}";
        }

        return "";
    }

    /// <summary>
    /// 明显不可拆的基础词。规则再保守也会漏，这几类（number = numb + er 之类）
    /// 靠规则拦不住，直接列出来比调参数省事。
    /// </summary>
    private static readonly HashSet<string> Blocked = new(StringComparer.OrdinalIgnoreCase)
    {
        "number", "early", "before", "because", "between", "behind", "below", "beside",
        "another", "together", "whether", "either", "neither", "other", "over", "only",
        "bother", "corner", "order", "offer", "suffer", "dinner", "summer", "winter",
        // 词源对不上硬拆的：这些词看着像「前缀 + 常见词」，其实来源不同
        "demand", "flower", "shoulder", "present", "define", "complain", "translate",
        "invite", "involve"
    };

    private static bool TrySuffix(MorphFile data, string s, out string stem, out Part suffix)
    {
        stem = "";
        suffix = new Part();
        foreach (Part candidate in data.Suffixes.OrderByDescending(p => p.P.Length))
        {
            if (!s.EndsWith(candidate.P, StringComparison.Ordinal)) continue;
            // 词干至少 4 个字母：拦掉 water = wat + er、busy = bus + y 这类硬凑
            if (s.Length - candidate.P.Length < 4) continue;
            string head = s[..^candidate.P.Length];
            if (!VocabSet.Value.Contains(head)) continue;
            stem = head;
            suffix = candidate;
            return true;
        }
        return false;
    }
}
