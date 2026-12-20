using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SentenceGym.Services;

/// <summary>
/// 用户对机器解析的纠错：按句子保存「第几个词 → 改成什么成分」，重启后仍生效。
/// 文件：默认 LOCALAPPDATA\SentenceGym\corrections.json，便携模式随 data 文件夹。
/// </summary>
public sealed class CorrectionStore
{
    private static readonly Lazy<CorrectionStore> _lazy = new(() => new CorrectionStore());
    public static CorrectionStore Shared => _lazy.Value;

    private readonly Dictionary<string, Entry> _entries = new();
    private readonly string _path;

    private CorrectionStore()
    {
        string dir = AppPaths.DataRoot;
        Directory.CreateDirectory(dir);
        _path = Path.Combine(dir, "corrections.json");
        Load();
    }

    public string FilePath => _path;

    private static string KeyOf(string text)
    {
        byte[] bytes = SHA1.HashData(Encoding.UTF8.GetBytes(text.Trim().ToLowerInvariant()));
        return Convert.ToHexString(bytes)[..16].ToLowerInvariant();
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_path)) return;
            var data = JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(_path, Encoding.UTF8));
            if (data == null) return;
            foreach (var pair in data) _entries[pair.Key] = pair.Value;
        }
        catch
        {
            // 文件坏了就当没有，别让应用起不来
        }
    }

    private void Save()
    {
        try
        {
            File.WriteAllText(_path, JsonSerializer.Serialize(_entries, new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            }), new UTF8Encoding(false));
        }
        catch
        {
            // 存盘失败不影响当前这次显示
        }
    }

    /// <summary>把保存的纠错套到解析结果上，返回命中的条数。</summary>
    public int Apply(string text, ParserResult result)
    {
        foreach (var token in result.Tokens)
        {
            if (token.MachineRole.Length == 0) token.MachineRole = token.Role;
            token.Role = token.MachineRole;
            token.Corrected = false;
        }

        var entry = _entries.GetValueOrDefault(KeyOf(text));
        if (entry == null) return 0;

        int count = 0;
        foreach (var token in result.Tokens)
        {
            var edit = entry.Edits.GetValueOrDefault(token.I.ToString());
            if (edit == null || edit.Word != token.Text) continue;
            token.Role = edit.To;
            token.Corrected = true;
            count++;
        }
        return count;
    }

    public void Set(string text, ParserToken token, string role)
    {
        string key = KeyOf(text);
        var entry = _entries.GetValueOrDefault(key);
        if (entry == null)
        {
            entry = new Entry { Text = text.Trim() };
            _entries[key] = entry;
        }

        if (role == token.MachineRole)
        {
            entry.Edits.Remove(token.I.ToString());
        }
        else
        {
            entry.Edits[token.I.ToString()] = new Edit
            {
                Word = token.Text,
                From = token.MachineRole,
                To = role
            };
        }

        if (entry.Edits.Count == 0) _entries.Remove(key);
        Save();
    }

    public void Clear(string text, ParserToken token)
    {
        string key = KeyOf(text);
        var entry = _entries.GetValueOrDefault(key);
        if (entry == null) return;
        entry.Edits.Remove(token.I.ToString());
        if (entry.Edits.Count == 0) _entries.Remove(key);
        Save();
    }

    public int Count(string text)
    {
        var entry = _entries.GetValueOrDefault(KeyOf(text));
        return entry?.Edits.Count ?? 0;
    }

    private sealed class Entry
    {
        public string Text { get; set; } = "";
        public Dictionary<string, Edit> Edits { get; set; } = new();
    }

    private sealed class Edit
    {
        public string Word { get; set; } = "";
        public string From { get; set; } = "";
        public string To { get; set; } = "";
    }
}
