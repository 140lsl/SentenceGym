using System;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace SentenceGym.Services;

/// <summary>
/// 导出一份可分享的学习数据包。
/// 只包含学习记录、设置、笔记、语法规则和新闻缓存；
/// 明确排除 WebView2 登录目录、ai-config.json、语音缓存和点击音缓存。
/// </summary>
public static class DataExportService
{
    private static readonly string[] Files =
    {
        "state.json", "state.prev.json", "settings.json", "corrections.json"
    };

    private static readonly string[] Folders =
    {
        "snapshots", "Grammar", "news"
    };

    public static string Export(string target)
    {
        string temp = Path.Combine(Path.GetTempPath(),
            "SentenceGym-export-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);

        try
        {
            string root = AppPaths.DataRoot;
            foreach (string name in Files)
            {
                string from = Path.Combine(root, name);
                if (File.Exists(from)) File.Copy(from, Path.Combine(temp, name), overwrite: true);
            }

            foreach (string name in Folders)
                CopyDirectory(Path.Combine(root, name), Path.Combine(temp, name));

            File.WriteAllText(Path.Combine(temp, "导入说明.txt"), Readme, new UTF8Encoding(false));

            Directory.CreateDirectory(Path.GetDirectoryName(target) ?? ".");
            if (File.Exists(target)) File.Delete(target);
            ZipFile.CreateFromDirectory(temp, target, CompressionLevel.Optimal, includeBaseDirectory: false);
            return target;
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true);
        }
    }

    private static void CopyDirectory(string source, string target)
    {
        if (!Directory.Exists(source)) return;
        Directory.CreateDirectory(target);

        foreach (string file in Directory.EnumerateFiles(source))
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);

        foreach (string dir in Directory.EnumerateDirectories(source))
            CopyDirectory(dir, Path.Combine(target, Path.GetFileName(dir)));
    }

    private const string Readme =
        "句场 · 学习数据包\n" +
        "\n" +
        "包含：state.json、settings.json、corrections.json、snapshots、Grammar、news。\n" +
        "不包含：WebView2 登录状态、Cookie、ai-config.json、API Key、tts、sfx、Inbox。\n" +
        "\n" +
        "恢复方法：\n" +
        "1. 先关闭句场。\n" +
        "2. 把本压缩包里的文件和文件夹解压到 data 目录。\n" +
        "   便携版：程序旁的 data；普通版：%LOCALAPPDATA%\\SentenceGym。\n" +
        "3. 再打开程序。\n" +
        "\n" +
        "如果只是把进度分享给朋友，建议对方也先关闭程序再解压；不要把自己的 WebView2 文件夹发出去。\n";
}
