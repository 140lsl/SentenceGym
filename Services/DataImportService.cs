using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text.Json;

namespace SentenceGym.Services;

/// <summary>
/// 导入学习数据包。只接受导出包里的学习内容，忽略 WebView2、ai-config 等敏感项。
/// 导入前把现有数据备份到 data\backup\import-...，导入后由界面关闭程序，重新打开生效。
/// </summary>
public static class DataImportService
{
    private static readonly string[] Files =
    {
        "state.json", "state.prev.json", "settings.json", "corrections.json"
    };

    private static readonly string[] Folders =
    {
        "snapshots", "Grammar", "news"
    };

    public sealed record Result(string TargetRoot, string? BackupDirectory, int ImportedFiles);

    public static Result Import(string zipPath, string? targetRoot = null)
    {
        if (!File.Exists(zipPath)) throw new FileNotFoundException("找不到学习数据包。", zipPath);

        string target = Path.GetFullPath(targetRoot ?? AppPaths.DataRoot);
        string temp = Path.Combine(Path.GetTempPath(),
            "SentenceGym-import-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);

        try
        {
            ExtractSafe(zipPath, temp);

            string? stateFile = FindStateFile(temp);
            if (stateFile == null) throw new InvalidDataException("这个 zip 里没有 state.json，不是句场学习数据包。");

            using (JsonDocument document = JsonDocument.Parse(File.ReadAllText(stateFile)))
            {
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException("state.json 格式不对。");
            }

            string source = Path.GetDirectoryName(stateFile)!;
            string? backup = BackupExisting(target);

            int count = 0;
            foreach (string name in Files)
            {
                string from = Path.Combine(source, name);
                if (!File.Exists(from)) continue;
                Directory.CreateDirectory(target);
                File.Copy(from, Path.Combine(target, name), overwrite: true);
                count++;
            }

            foreach (string name in Folders)
            {
                string from = Path.Combine(source, name);
                if (Directory.Exists(from)) count += CopyDirectory(from, Path.Combine(target, name));
            }

            return new Result(target, backup, count);
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true);
        }
    }

    private static void ExtractSafe(string zipPath, string destination)
    {
        string root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;

        using ZipArchive archive = ZipFile.OpenRead(zipPath);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            string relative = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
            if (relative.Contains("..", StringComparison.Ordinal))
                throw new InvalidDataException("学习数据包里包含非法路径。");

            string full = Path.GetFullPath(Path.Combine(destination, relative));
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("学习数据包里包含非法路径。");

            if (entry.FullName.EndsWith("/", StringComparison.Ordinal) ||
                entry.FullName.EndsWith("\\", StringComparison.Ordinal) ||
                entry.Name.Length == 0)
            {
                Directory.CreateDirectory(full);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            entry.ExtractToFile(full, overwrite: true);
        }
    }

    private static string? FindStateFile(string root)
    {
        var candidates = new List<string>();
        foreach (string file in Directory.EnumerateFiles(root, "state.json", SearchOption.AllDirectories))
        {
            if (file.Contains("__MACOSX", StringComparison.OrdinalIgnoreCase)) continue;
            if (file.Contains($"{Path.DirectorySeparatorChar}backup{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)) continue;
            candidates.Add(file);
        }

        if (candidates.Count == 0) return null;
        candidates.Sort((a, b) => a.Length.CompareTo(b.Length));
        return candidates[0];
    }

    private static string? BackupExisting(string target)
    {
        bool any = false;
        foreach (string name in Files)
            if (File.Exists(Path.Combine(target, name))) { any = true; break; }
        if (!any)
            foreach (string name in Folders)
                if (Directory.Exists(Path.Combine(target, name))) { any = true; break; }
        if (!any) return null;

        string backup = Path.Combine(target, "backup",
            "import-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(backup);

        foreach (string name in Files)
        {
            string from = Path.Combine(target, name);
            if (File.Exists(from)) File.Copy(from, Path.Combine(backup, name), overwrite: true);
        }

        foreach (string name in Folders)
            CopyDirectory(Path.Combine(target, name), Path.Combine(backup, name));

        return backup;
    }

    private static int CopyDirectory(string source, string target)
    {
        if (!Directory.Exists(source)) return 0;
        int count = 0;
        Directory.CreateDirectory(target);

        foreach (string file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
            count++;
        }

        foreach (string dir in Directory.EnumerateDirectories(source))
            count += CopyDirectory(dir, Path.Combine(target, Path.GetFileName(dir)));

        return count;
    }
}
