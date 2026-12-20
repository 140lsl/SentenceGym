using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SentenceGym;

/// <summary>同近义/同根这类「一组词」的容器：pos 决定分组标题，词条带中文。</summary>
public sealed class WordExtraGroup
{
    public string Pos { get; init; } = "";
    public string Chinese { get; init; } = "";
    public IReadOnlyList<(string Word, string Meaning)> Words { get; init; } =
        Array.Empty<(string, string)>();
}

/// <summary>
/// 一个词的「辅助信息包」——学习卡右栏和下方细读区都用它。
///
/// 数据来自有道 CET4 词书（pipeline/gen_learn_extras.py 抽取），
/// 基础功能词（the / is / was 这类）不在四级词表里，查不到时按词形还原
/// 退到它的原形（was → be），并用 Via 标出真实来源，界面上要如实标注。
/// </summary>
public sealed class WordExtra
{
    public string Word { get; init; } = "";

    /// <summary>真正命中的词条（was 会命中 be）。等于 Word 时说明是原词命中。</summary>
    public string Via { get; init; } = "";

    public bool IsViaLemma => !string.IsNullOrEmpty(Via) &&
        !string.Equals(Via, Word, StringComparison.OrdinalIgnoreCase);

    /// <summary>例句：[(英文, 中文)]，最多 3 条。</summary>
    public IReadOnlyList<(string En, string Zh)> Sentences { get; init; } =
        Array.Empty<(string, string)>();

    /// <summary>短语搭配：[(英文, 中文)]，最多 6 条。</summary>
    public IReadOnlyList<(string En, string Zh)> Phrases { get; init; } =
        Array.Empty<(string, string)>();

    public IReadOnlyList<WordExtraGroup> Synos { get; init; } = Array.Empty<WordExtraGroup>();
    public IReadOnlyList<string> Antos { get; init; } = Array.Empty<string>();
    public IReadOnlyList<WordExtraGroup> Rels { get; init; } = Array.Empty<WordExtraGroup>();

    /// <summary>记忆法（词根/联想），可能为空。</summary>
    public string Mnemonic { get; init; } = "";

    /// <summary>真题句：(来源, 句子)。</summary>
    public string ExamLabel { get; init; } = "";
    public string ExamText { get; init; } = "";

    /// <summary>全部释义项：[(词性, 中文)]。</summary>
    public IReadOnlyList<(string Pos, string Cn)> Trans { get; init; } =
        Array.Empty<(string, string)>();

    public bool HasExam => !string.IsNullOrWhiteSpace(ExamText);
    public bool HasMnemonic => !string.IsNullOrWhiteSpace(Mnemonic);
}

/// <summary>
/// 学习卡辅助信息的读取入口。整份 2.7MB JSON 只在第一次用到时读一次，
/// 之后全部走内存字典——学习页每翻一页都要查，不能反复读盘。
/// </summary>
public static class WordExtras
{
    private static readonly Lazy<Dictionary<string, WordExtra>> Cache = new(Load);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static WordExtra? Get(string word)
    {
        if (string.IsNullOrWhiteSpace(word)) return null;
        string key = word.Trim().ToLowerInvariant();
        Dictionary<string, WordExtra> map = Cache.Value;

        if (map.TryGetValue(key, out WordExtra? direct)) return direct;

        // was / studies / stopped 这类词不在词书里，退到原形去找（be / study / stop）
        foreach (string lemma in WordForms.Lemmas(key))
        {
            if (string.Equals(lemma, key, StringComparison.Ordinal)) continue;
            if (map.TryGetValue(lemma, out WordExtra? via))
                return new WordExtra
                {
                    Word = key,
                    Via = via.Word,
                    Sentences = via.Sentences,
                    Phrases = via.Phrases,
                    Synos = via.Synos,
                    Antos = via.Antos,
                    Rels = via.Rels,
                    Mnemonic = via.Mnemonic,
                    ExamLabel = via.ExamLabel,
                    ExamText = via.ExamText,
                    Trans = via.Trans
                };
        }
        return null;
    }

    public static int Count => Cache.Value.Count;

    // ---------------------------------------------------------------- 加载

    private static Dictionary<string, WordExtra> Load()
    {
        var result = new Dictionary<string, WordExtra>(StringComparer.OrdinalIgnoreCase);
        try
        {
            string path = Path.Combine(AppContext.BaseDirectory, "Resources", "words", "learn_extras.json");
            if (!File.Exists(path)) return result;

            var file = JsonSerializer.Deserialize<ExtraFile>(File.ReadAllText(path), JsonOptions);
            if (file?.Words == null) return result;

            foreach ((string word, ExtraRow row) in file.Words)
            {
                result[word] = new WordExtra
                {
                    Word = word,
                    Via = word,
                    Sentences = Pairs(row.S),
                    Phrases = Pairs(row.P),
                    Synos = Groups(row.Y, withChinese: true),
                    Antos = row.A ?? new List<string>(),
                    Rels = Groups(row.R, withChinese: false),
                    Mnemonic = row.M ?? "",
                    ExamLabel = row.X is { Count: 2 } ? row.X[0] : "",
                    ExamText = row.X is { Count: 2 } ? row.X[1] : "",
                    Trans = Pairs(row.T)
                };
            }
        }
        catch { /* 数据缺失就当没有辅助信息，学习页会退回基础版式 */ }
        return result;
    }

    private static IReadOnlyList<(string, string)> Pairs(List<string[]>? raw)
    {
        if (raw == null || raw.Count == 0) return Array.Empty<(string, string)>();
        var list = new List<(string, string)>(raw.Count);
        foreach (string[] item in raw)
        {
            if (item.Length >= 2 && !string.IsNullOrWhiteSpace(item[0]))
                list.Add((PosCn(item[0]), item[1]));
        }
        return list;
    }

    /// <summary>词书里的词性全是英文缩写（aux / vt / n），界面上直接摆缩写很脏。</summary>
    private static string PosCn(string pos)
    {
        string key = (pos ?? "").Trim().Trim('.').ToLowerInvariant();
        return key switch
        {
            "n" => "名词",
            "v" => "动词",
            "vt" => "及物",
            "vi" => "不及物",
            "adj" or "a" => "形容词",
            "adv" or "ad" => "副词",
            "prep" => "介词",
            "pron" => "代词",
            "conj" => "连词",
            "aux" => "助动词",
            "art" => "冠词",
            "det" => "限定词",
            "num" => "数词",
            "int" or "interj" => "感叹",
            "abbr" => "缩写",
            _ => pos ?? ""
        };
    }

    /// <summary>同近义词是 [pos, 中文, [词...]]，同根词是 [pos, [[词, 中文]...]]，两种形状分开处理。</summary>
    private static IReadOnlyList<WordExtraGroup> Groups(List<JsonElement>? raw, bool withChinese)
    {
        if (raw == null || raw.Count == 0) return Array.Empty<WordExtraGroup>();
        var list = new List<WordExtraGroup>();
        foreach (JsonElement item in raw)
        {
            if (item.ValueKind != JsonValueKind.Array || item.GetArrayLength() < 2) continue;
            string pos = PosCn(item[0].GetString() ?? "");

            if (withChinese)
            {
                string cn = item.GetArrayLength() > 1 ? item[1].GetString() ?? "" : "";
                var words = new List<(string, string)>();
                if (item.GetArrayLength() > 2 && item[2].ValueKind == JsonValueKind.Array)
                    foreach (JsonElement w in item[2].EnumerateArray())
                    {
                        string text = w.GetString() ?? "";
                        if (text.Length > 0) words.Add((text, ""));
                    }
                if (words.Count > 0) list.Add(new WordExtraGroup { Pos = pos, Chinese = cn, Words = words });
            }
            else
            {
                var words = new List<(string, string)>();
                if (item.GetArrayLength() > 1 && item[1].ValueKind == JsonValueKind.Array)
                    foreach (JsonElement pair in item[1].EnumerateArray())
                    {
                        if (pair.ValueKind != JsonValueKind.Array || pair.GetArrayLength() < 1) continue;
                        string text = pair[0].GetString() ?? "";
                        string cn = pair.GetArrayLength() > 1 ? pair[1].GetString() ?? "" : "";
                        if (text.Length > 0) words.Add((text, cn));
                    }
                if (words.Count > 0) list.Add(new WordExtraGroup { Pos = pos, Words = words });
            }
        }
        return list;
    }

    // ---------------------------------------------------------------- DTO

    private sealed class ExtraFile
    {
        [JsonPropertyName("words")] public Dictionary<string, ExtraRow>? Words { get; set; }
    }

    private sealed class ExtraRow
    {
        [JsonPropertyName("s")] public List<string[]>? S { get; set; }
        [JsonPropertyName("p")] public List<string[]>? P { get; set; }
        [JsonPropertyName("y")] public List<JsonElement>? Y { get; set; }
        [JsonPropertyName("a")] public List<string>? A { get; set; }
        [JsonPropertyName("r")] public List<JsonElement>? R { get; set; }
        [JsonPropertyName("m")] public string? M { get; set; }
        [JsonPropertyName("x")] public List<string>? X { get; set; }
        [JsonPropertyName("t")] public List<string[]>? T { get; set; }
    }
}
