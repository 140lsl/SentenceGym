using System.IO;

namespace SentenceGym.Services;

/// <summary>
/// 全部可写数据的统一入口。
/// 优先级：SENTENCEGYM_DATA_DIR 环境变量 → 程序目录旁的 portable.flag → 默认 LOCALAPPDATA。
/// 这样同一个 exe 既能按普通用户目录运行，也能做成数据随文件夹走的便携版。
/// </summary>
public static class AppPaths
{
    private const string OverrideVariable = "SENTENCEGYM_DATA_DIR";
    private const string PortableFlag = "portable.flag";

    private static readonly Lazy<string> Root = new(ResolveRoot);

    public static string DataRoot => Root.Value;

    public static string LocalDataRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SentenceGym");

    public static string Combine(params string[] parts)
    {
        string path = DataRoot;
        foreach (string part in parts) path = Path.Combine(path, part);
        return path;
    }

    public static bool IsPortable =>
        !string.Equals(Path.GetFullPath(DataRoot), Path.GetFullPath(LocalDataRoot),
            StringComparison.OrdinalIgnoreCase);

    /// <summary>只有程序旁的 portable.flag 才算真正的便携包；测试用环境变量不算。</summary>
    public static bool IsPortableByFlag =>
        string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(OverrideVariable)) &&
        File.Exists(Path.Combine(AppContext.BaseDirectory, PortableFlag));

    private static string ResolveRoot()
    {
        string? configured = Environment.GetEnvironmentVariable(OverrideVariable);
        if (!string.IsNullOrWhiteSpace(configured))
            return Path.GetFullPath(Environment.ExpandEnvironmentVariables(configured.Trim()));

        string baseDir = AppContext.BaseDirectory;
        if (File.Exists(Path.Combine(baseDir, PortableFlag)))
            return Path.GetFullPath(Path.Combine(baseDir, "data"));

        return Path.GetFullPath(LocalDataRoot);
    }
}
