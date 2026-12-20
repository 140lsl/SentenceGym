using System;
using System.IO;

namespace SentenceGym.Services;

/// <summary>
/// 便携版第一次启动时，把旧版留存在 %LOCALAPPDATA%\SentenceGym 的学习数据搬过来。
/// 只搬学习相关内容，不搬 WebView2 登录状态和 ai-config.json，避免把 Cookie / API Key 带进便携包。
/// </summary>
public static class LegacyMigration
{
    public const string SkipVariable = "SENTENCEGYM_NO_MIGRATE";

    private static readonly string[] Files =
    {
        "state.json", "state.prev.json", "settings.json", "corrections.json"
    };

    private static readonly string[] Folders =
    {
        "snapshots", "Grammar", "news"
    };

    public static string LegacyRoot
    {
        get
        {
            string? custom = Environment.GetEnvironmentVariable("SENTENCEGYM_LEGACY_DIR");
            return string.IsNullOrWhiteSpace(custom)
                ? AppPaths.LocalDataRoot
                : Path.GetFullPath(Environment.ExpandEnvironmentVariables(custom.Trim()));
        }
    }

    public static bool HasLegacy => File.Exists(Path.Combine(LegacyRoot, "state.json"));

    public static bool IsAvailable =>
        AppPaths.IsPortableByFlag &&
        !File.Exists(AppPaths.Combine("state.json")) &&
        HasLegacy &&
        Environment.GetEnvironmentVariable(SkipVariable) != "1";

    public static void Import()
    {
        string source = LegacyRoot;
        string target = AppPaths.DataRoot;
        Directory.CreateDirectory(target);

        foreach (string name in Files)
        {
            string from = Path.Combine(source, name);
            if (File.Exists(from)) File.Copy(from, Path.Combine(target, name), overwrite: true);
        }

        foreach (string name in Folders)
            CopyDirectory(Path.Combine(source, name), Path.Combine(target, name));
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
}
