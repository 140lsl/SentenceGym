using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SentenceGym.Services;

/// <summary>词根树里的一片叶子：一个同族单词，带中文、拆解公式和高亮段。</summary>
public sealed class RootWord
{
    public string Word { get; init; } = "";
    public string Meaning { get; init; } = "";
    public string Formula { get; init; } = "";

    /// <summary>单词里要着色的部分：前缀 / 词根 / 后缀。为空时整词同色。</summary>
    public string Highlight { get; init; } = "";
}

/// <summary>一棵词族树：一个前缀、词根或后缀，向外长出一组同族词。</summary>
public sealed class RootFamily
{
    public string Key { get; init; } = "";
    public string Kind { get; init; } = "";
    public string Meaning { get; init; } = "";
    public string Note { get; init; } = "";
    public IReadOnlyList<RootWord> Words { get; init; } = Array.Empty<RootWord>();
}

/// <summary>
/// 词根 / 词缀数据的只读入口。JSON 放在 Resources/words/roots.json，
/// 和词书一起复制到输出目录；首次打开词汇树时读一次。
/// </summary>
public static class RootStore
{
    private static readonly Lazy<List<RootFamily>> Cache = new(Load);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static IReadOnlyList<RootFamily> Families => Cache.Value;

    private static List<RootFamily> Load()
    {
        List<RootFamily> result = new();
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);

        AddFile(Path.Combine(AppContext.BaseDirectory, "Resources", "words", "roots.json"), result, seen);
        AddFile(Path.Combine(AppContext.BaseDirectory, "Resources", "words", "roots-extra.json"), result, seen);
        return result;
    }

    private static void AddFile(string path, List<RootFamily> result, HashSet<string> seen)
    {
        try
        {
            if (!File.Exists(path)) return;

            RootFile? file = JsonSerializer.Deserialize<RootFile>(File.ReadAllText(path), JsonOptions);
            if (file?.Families == null) return;

            foreach (RootFamily family in file.Families)
            {
                if (string.IsNullOrWhiteSpace(family.Key)) continue;
                if (seen.Add(family.Key)) result.Add(family);
            }
        }
        catch
        {
            // 单份数据缺失或损坏时，保留另一份可用的树；页面会显示剩下的内容
        }
    }

    private sealed class RootFile
    {
        [JsonPropertyName("Families")]
        public List<RootFamily>? Families { get; set; }
    }
}
