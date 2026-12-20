using System.IO;
using System.Text.Json;

namespace SentenceGym.Services;

/// <summary>
/// 音标兜底表：本地词表没有音标时，从 Resources/words/ipa.json 查一次。
/// 数据由 CMUdict 转写成美式 IPA，只补读音，不补释义，查不到时仍如实返回空。
/// </summary>
public static class IpaStore
{
    private static readonly Lazy<Dictionary<string, string>> Cache = new(Load);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly char[] TrimChars =
    {
        '.', ',', '!', '?', ';', ':', '"', '\'', '(', ')', '…', '—', '。', '，', '！', '？'
    };

    public static string Get(string rawWord)
    {
        if (string.IsNullOrWhiteSpace(rawWord)) return "";
        string word = rawWord.Trim(TrimChars).Replace('’', '\'').ToLowerInvariant();
        return Cache.Value.TryGetValue(word, out string? phonetic) ? phonetic : "";
    }

    private static Dictionary<string, string> Load()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            string path = Path.Combine(AppContext.BaseDirectory, "Resources", "words", "ipa.json");
            if (!File.Exists(path)) return result;

            IpaFile? file = JsonSerializer.Deserialize<IpaFile>(File.ReadAllText(path), JsonOptions);
            if (file?.Words == null) return result;
            foreach ((string word, string phonetic) in file.Words)
            {
                if (!string.IsNullOrWhiteSpace(word) && !string.IsNullOrWhiteSpace(phonetic))
                    result[word.ToLowerInvariant()] = phonetic;
            }
        }
        catch
        {
            // 音标只是锦上添花，读不到就退回“音标暂无”
        }
        return result;
    }

    private sealed class IpaFile
    {
        public Dictionary<string, string>? Words { get; set; }
    }
}
