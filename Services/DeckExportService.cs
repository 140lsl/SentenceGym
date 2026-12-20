using System;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace SentenceGym.Services;

/// <summary>
/// 单门自定义课程的导出。导出的 JSON 可以直接在「自定义内容 → 从文件导入」里再导入。
/// </summary>
public static class DeckExportService
{
    public static void Export(Deck deck, string path)
    {
        string json = JsonSerializer.Serialize(deck, new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
        File.WriteAllText(path, json);
    }

    public static string FileNameFor(string title)
    {
        var invalid = Path.GetInvalidFileNameChars();
        string safe = new string(title
            .Select(ch => invalid.Contains(ch) ? '_' : ch)
            .ToArray())
            .Trim();
        return string.IsNullOrWhiteSpace(safe) ? "句场课程" : safe;
    }
}
