using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace SentenceGym.Services;

/// <summary>
/// 日间 / 夜间 / 马里奥 / 毛玻璃 / 蓝白竞技 / 一二布布 / 焦糖拿铁 / 抹茶奶盖 / 香芋奶昔 / 海盐苏打 / 奶油极简 / 水感拟态 / 吉卜力 / 手绘纸片 / 日系留白 / 超现实梦境主题。做法是把 App.xaml 里那批语义色刷子的 Color 直接改掉——
/// XAML 里都是 DynamicResource，指向的是同一批刷子实例，改了颜色整界面跟着变。
/// </summary>
public static class ThemeService
{
    public static bool IsNight { get; private set; }
    public static bool IsMario { get; private set; }
    public static bool IsGlass { get; private set; }
    public static bool IsBlue { get; private set; }
    public static bool IsBubu { get; private set; }
    public static bool IsLatte { get; private set; }
    public static bool IsMatcha { get; private set; }
    public static bool IsLavender { get; private set; }
    public static bool IsOcean { get; private set; }
    public static bool IsKawaii { get; private set; }
    public static bool IsJelly { get; private set; }
    public static bool IsSwitch { get; private set; }
    public static bool IsGhibli { get; private set; }
    public static bool IsDoodle { get; private set; }
    public static bool IsJapanese { get; private set; }
    public static bool IsSurreal { get; private set; }
    public static bool IsSunrise { get; private set; }
    public static bool IsSunset { get; private set; }
    public static bool IsPainted => IsSunrise || IsSunset;
    public static double PaintingBackgroundOpacity =>
        Math.Clamp(UserSettings.Current.PaintingBackgroundOpacity / 100.0, 0.2, 1.0);
    public static double PaintedPanelOpacity =>
        Math.Clamp(UserSettings.Current.PaintedPanelOpacity / 100.0, 0.35, 1.0);
    /// <summary>按钮/标签的底色比纸面再透一点，避免主色块把油画整块糊住。</summary>
    public static double PaintedAccentOpacity =>
        Math.Clamp(PaintedPanelOpacity - 0.08, 0.3, 0.95);
    public static string? PaintingAsset => IsSunrise
        ? "pack://application:,,,/Assets/painting/sunrise.jpg"
        : IsSunset
            ? "pack://application:,,,/Assets/painting/sunset.jpg"
            : null;
    public static bool ShowMascots =>
        IsBubu || IsKawaii || IsGhibli || IsDoodle || IsJapanese || IsSurreal;
    public static string Current { get; private set; } = "day";

    public static string Normalize(string? theme)
    {
        string value = (theme ?? "").Trim().ToLowerInvariant();
        return value is "night" or "mario" or "glass" or "blue" or "bubu"
            or "latte" or "matcha" or "lavender" or "ocean"
            or "kawaii" or "jelly" or "switch" or "ghibli" or "doodle" or "japanese" or "surreal"
            or "sunrise" or "sunset"
            ? value
            : "day";
    }

    private static readonly Dictionary<string, (string Day, string Night)> Palette = new()
    {
        ["InkBrush"] = ("#17181A", "#F3F0E7"),
        ["FieldBorderBrush"] = ("#17181A", "#5B5447"),
        ["OnAccentBrush"] = ("#17181A", "#17181A"),
        ["ShellBrush"] = ("#F7F2E8", "#171510"),
        ["LimeBrush"] = ("#C9F26B", "#B8D96C"),
        ["NavSelectedBrush"] = ("#C9F26B", "#3A3D2B"),
        ["NavSelectedTextBrush"] = ("#17181A", "#C9F26B"),
        ["SegmentSelectedBrush"] = ("#C9F26B", "#2E3324"),
        ["SegmentSelectedTextBrush"] = ("#17181A", "#C9F26B"),
        ["LimeDarkBrush"] = ("#A9D64B", "#A3C45B"),
        ["CoralBrush"] = ("#FF7A59", "#E69073"),
        ["SkyBrush"] = ("#A8C8FF", "#9FB8DF"),
        ["YellowBrush"] = ("#FFD86B", "#E4C67B"),
        ["PurpleBrush"] = ("#C8B6FF", "#B9A9E2"),
        ["OutlineBrush"] = ("#17181A", "#5B5447"),
        ["CardEdgeBrush"] = ("#17181A", "#5B5447"),
        ["PaperBrush"] = ("#F7F2E8", "#171510"),
        ["CardBrush"] = ("#FFFFFF", "#211F19"),
        ["MutedBrush"] = ("#6F6A60", "#A8A195"),
        ["SoftBrush"] = ("#E9E3D6", "#363128"),
        ["SideTextBrush"] = ("#B7B2A8", "#8F8B83"),
        ["SideHoverBrush"] = ("#EFE8DB", "#2B2620"),
        ["SuccessSoftBrush"] = ("#DDF5D8", "#1D2B22"),
        ["DangerSoftBrush"] = ("#FFE3DD", "#33211F"),
        ["SkySoftBrush"] = ("#EAF1FF", "#1F2532"),
        ["SidebarBrush"] = ("#17181A", "#12100C"),
        ["DarkSurfaceBrush"] = ("#17181A", "#12100C"),
        ["ShadowBrush"] = ("#17181A", "#0A0906"),
        ["ScrollThumbBrush"] = ("#CFC7B8", "#5B5447"),
        ["BrightCardBrush"] = ("#FFFFFF", "#2A271F"),
        ["SurfaceAltBrush"] = ("#FCFCFF", "#24211A"),
        ["SurfaceWarmBrush"] = ("#FCF9F1", "#28241C"),
        ["SurfaceWarm2Brush"] = ("#FBF7ED", "#26221A"),
        ["SurfaceBlueBrush"] = ("#F7F8FC", "#22231E"),
        ["LavenderSoftBrush"] = ("#F3EFFF", "#2B2620"),
        ["LavenderSoft2Brush"] = ("#F1ECFF", "#262330"),
        ["LavenderSoft3Brush"] = ("#EFE6FC", "#2A2433"),
        ["WarningSoftBrush"] = ("#FFF6E9", "#2E2720"),
        ["WarningBorderBrush"] = ("#F0D9AE", "#4A3B22"),
        ["WarningTextBrush"] = ("#8A5A00", "#E7C88A"),
        ["WarningText2Brush"] = ("#8A5A2B", "#D9BA8B"),
        ["LavenderBorderBrush"] = ("#DCD3EC", "#3A3448"),
        ["CanvasBrush"] = ("#FFFDF8", "#1B1812"),
        ["WarmWhiteBrush"] = ("#FBF7EE", "#26221B"),
        ["NoteBrush"] = ("#FDFCF9", "#232019"),
        ["Note2Brush"] = ("#FBF7FF", "#25211A"),
        ["SoftBorderBrush"] = ("#E4DDCE", "#403A30"),
        ["PurpleTextBrush"] = ("#6B4FC7", "#B9A6FF"),
        ["PurpleText2Brush"] = ("#7A5AF8", "#C0B0FF"),
        ["PurpleText3Brush"] = ("#8B6FE0", "#BFAEFF"),
        ["PurpleDeepBrush"] = ("#3F327F", "#D6CBFF"),
        ["PurpleMutedBrush"] = ("#8A82A8", "#A69FB8"),
        ["BlueTextBrush"] = ("#3A5FA8", "#9FB8E6"),
        ["BlueDeepBrush"] = ("#2E4A80", "#B6C8EE"),
        ["BlueTealBrush"] = ("#2E7BA6", "#7FC3E2"),
    };

    /// <summary>
    /// 马里奥主题只覆盖一部分语义色，其余仍沿用日间的层级；
    /// 这样新增页面不会再为第三套主题补一遍完整色板。
    /// </summary>
    private static readonly Dictionary<string, string> MarioOverrides = new()
    {
        ["InkBrush"] = "#10243A",
        ["FieldBorderBrush"] = "#455A72",
        ["MutedBrush"] = "#455A72",
        ["ShellBrush"] = "#7EC8F2",
        ["PaperBrush"] = "#7EC8F2",
        ["CardBrush"] = "#FFFDF4",
        ["BrightCardBrush"] = "#FFFFFF",
        ["CanvasBrush"] = "#FFFDF4",
        ["WarmWhiteBrush"] = "#FFE7A3",
        ["SidebarBrush"] = "#173A5E",
        ["ShadowBrush"] = "#10243A",
        ["ScrollThumbBrush"] = "#455A72",
        ["OutlineBrush"] = "#132B45",
        ["CardEdgeBrush"] = "#132B45",
        ["SoftBrush"] = "#D8E8F5",
        ["SoftBorderBrush"] = "#BFD5E7",
        ["LimeBrush"] = "#E3352B",
        ["LimeDarkBrush"] = "#B71C1C",
        ["CoralBrush"] = "#F06A3A",
        ["SkyBrush"] = "#4CB5F5",
        ["YellowBrush"] = "#FFD23F",
        ["PurpleBrush"] = "#B5651D",
        ["NavSelectedBrush"] = "#E3352B",
        ["NavSelectedTextBrush"] = "#FFFFFF",
        ["SegmentSelectedBrush"] = "#FFD23F",
        ["SegmentSelectedTextBrush"] = "#10243A",
        ["SideTextBrush"] = "#10243A",
        ["SideHoverBrush"] = "#FFD86B",
        ["OnAccentBrush"] = "#FFFFFF",
        ["SurfaceAltBrush"] = "#F7FBFF",
        ["SurfaceWarmBrush"] = "#FFF9E6",
        ["SurfaceWarm2Brush"] = "#FFF4D1",
        ["SurfaceBlueBrush"] = "#EAF6FF",
        ["SkySoftBrush"] = "#E8F6FF",
        ["SuccessSoftBrush"] = "#DDF5D8",
        ["DangerSoftBrush"] = "#FFE2D7",
        ["LavenderSoftBrush"] = "#F1F8FF",
        ["LavenderSoft2Brush"] = "#FFF4DA",
        ["LavenderSoft3Brush"] = "#EAF6FF",
        ["WarningSoftBrush"] = "#FFF4D6",
        ["WarningBorderBrush"] = "#E4BF63",
        ["WarningTextBrush"] = "#7A4A00",
        ["WarningText2Brush"] = "#8A5A2B",
        ["LavenderBorderBrush"] = "#D4E1ED",
        ["PurpleTextBrush"] = "#9A4A12",
        ["PurpleText2Brush"] = "#B45309",
        ["PurpleText3Brush"] = "#C2410C",
        ["PurpleDeepBrush"] = "#7C2D12",
        ["PurpleMutedBrush"] = "#8A6A55",
        ["BlueTextBrush"] = "#1769AA",
        ["BlueDeepBrush"] = "#0F4C81",
        ["BlueTealBrush"] = "#0E7490",
        ["NoteBrush"] = "#FFFFFF",
        ["Note2Brush"] = "#FFF8E6",
    };

    /// <summary>
    /// 毛玻璃主题：类 iOS 的冷调半透明玻璃。页面透明，让主窗口的雾面和斜向高光透上来；
    /// 卡片、按钮和侧栏用乳白渐变，边框带左上高光，再配一层很浅的柔光阴影。
    /// </summary>
    private static readonly Dictionary<string, string> GlassOverrides = new()
    {
        ["InkBrush"] = "#20364A",
        ["FieldBorderBrush"] = "#4D718BA3",
        ["OnAccentBrush"] = "#1B3550",
        ["ShellBrush"] = "#F2F6FC",
        ["PaperBrush"] = "#00FFFFFF",
        ["CardBrush"] = "#B8FFFFFF",
        ["BrightCardBrush"] = "#E6FFFFFF",
        ["CanvasBrush"] = "#B8FFFFFF",
        ["WarmWhiteBrush"] = "#B8FFFFFF",
        ["SidebarBrush"] = "#CC173A5E",
        ["ShadowBrush"] = "#00FFFFFF",
        ["ScrollThumbBrush"] = "#807A879A",
        ["OutlineBrush"] = "#66FFFFFF",
        ["SoftBrush"] = "#66E6F2FA",
        ["SoftBorderBrush"] = "#33FFFFFF",
        ["LimeBrush"] = "#B3CFE8FF",
        ["LimeDarkBrush"] = "#7FA6C9",
        ["CoralBrush"] = "#B3FFD2C2",
        ["SkyBrush"] = "#B3D6E9FF",
        ["YellowBrush"] = "#B3FFEDC2",
        ["PurpleBrush"] = "#B3DFD8FF",
        ["MutedBrush"] = "#66788A",
        ["SideTextBrush"] = "#586D82",
        ["SideHoverBrush"] = "#66DCEFFF",
        ["NavSelectedBrush"] = "#B3D4EDFF",
        ["NavSelectedTextBrush"] = "#1B3550",
        ["SegmentSelectedBrush"] = "#B3D4EDFF",
        ["SegmentSelectedTextBrush"] = "#1B3550",
        ["SuccessSoftBrush"] = "#B8E7F7DD",
        ["DangerSoftBrush"] = "#B8FFD9D0",
        ["SkySoftBrush"] = "#CCE9F6FF",
        ["SurfaceAltBrush"] = "#CCF4FAFF",
        ["SurfaceWarmBrush"] = "#CCFFFFFF",
        ["SurfaceWarm2Brush"] = "#CCFFFFFF",
        ["SurfaceBlueBrush"] = "#CCF0F8FF",
        ["LavenderSoftBrush"] = "#CCF1F4FF",
        ["LavenderSoft2Brush"] = "#CCEDF2FF",
        ["LavenderSoft3Brush"] = "#CCE8F0FF",
        ["WarningSoftBrush"] = "#CCFFF3D6",
        ["WarningBorderBrush"] = "#CCE6C98C",
        ["WarningTextBrush"] = "#7A4A00",
        ["WarningText2Brush"] = "#8A5A2B",
        ["LavenderBorderBrush"] = "#66FFFFFF",
        ["PurpleTextBrush"] = "#5A4B8A",
        ["PurpleText2Brush"] = "#6A5ACD",
        ["PurpleText3Brush"] = "#7A6AD8",
        ["PurpleDeepBrush"] = "#3F327F",
        ["PurpleMutedBrush"] = "#7D7896",
        ["BlueTextBrush"] = "#2F5F8F",
        ["BlueDeepBrush"] = "#26496F",
        ["BlueTealBrush"] = "#287A9E",
        ["NoteBrush"] = "#E6FFFFFF",
        ["Note2Brush"] = "#CCFFFFFF",
    };

    /// <summary>
    /// 蓝白竞技：参考赛事数据面板的「冷白底 + 深蓝字 + 电光蓝主色」。
    /// 不采用纯黑底白描边，卡片保持乳白、边框是浅蓝灰，留出纸面一样的呼吸感。
    /// </summary>
    private static readonly Dictionary<string, string> BlueOverrides = new()
    {
        ["InkBrush"] = "#12224A",
        ["FieldBorderBrush"] = "#B9C9E6",
        ["OnAccentBrush"] = "#FFFFFF",
        ["ShellBrush"] = "#F4F8FF",
        ["LimeBrush"] = "#3D6BFF",
        ["LimeDarkBrush"] = "#2B54CC",
        ["NavSelectedBrush"] = "#DCE8FF",
        ["NavSelectedTextBrush"] = "#0F2350",
        ["SegmentSelectedBrush"] = "#3D6BFF",
        ["SegmentSelectedTextBrush"] = "#FFFFFF",
        ["CoralBrush"] = "#FF7C93",
        ["SkyBrush"] = "#75C8FF",
        ["YellowBrush"] = "#FFC94F",
        ["PurpleBrush"] = "#8D7CFF",
        ["OutlineBrush"] = "#C2D0E8",
        ["CardEdgeBrush"] = "#D8E3F4",
        ["PaperBrush"] = "#F8FBFF",
        ["CardBrush"] = "#FFFFFF",
        ["BrightCardBrush"] = "#FFFFFF",
        ["CanvasBrush"] = "#F2F7FF",
        ["WarmWhiteBrush"] = "#F6FAFF",
        ["MutedBrush"] = "#5F6F8C",
        ["SoftBrush"] = "#E7EFFB",
        ["SideTextBrush"] = "#596A87",
        ["SideHoverBrush"] = "#E8F1FF",
        ["SuccessSoftBrush"] = "#E2F5EA",
        ["DangerSoftBrush"] = "#FFE6EA",
        ["SkySoftBrush"] = "#E6F1FF",
        ["SidebarBrush"] = "#12224A",
        ["DarkSurfaceBrush"] = "#12224A",
        ["ShadowBrush"] = "#16264D",
        ["ScrollThumbBrush"] = "#B6C7E2",
        ["SurfaceAltBrush"] = "#F7FAFF",
        ["SurfaceWarmBrush"] = "#FFFFFF",
        ["SurfaceWarm2Brush"] = "#F3F8FF",
        ["SurfaceBlueBrush"] = "#EAF3FF",
        ["LavenderSoftBrush"] = "#EFF1FF",
        ["LavenderSoft2Brush"] = "#EEF2FF",
        ["LavenderSoft3Brush"] = "#EBE9FF",
        ["WarningSoftBrush"] = "#FFF4E1",
        ["WarningBorderBrush"] = "#E8CEA0",
        ["WarningTextBrush"] = "#7A4A00",
        ["WarningText2Brush"] = "#8A5A2B",
        ["LavenderBorderBrush"] = "#D8DFF1",
        ["NoteBrush"] = "#FFFFFF",
        ["Note2Brush"] = "#F1F6FF",
        ["SoftBorderBrush"] = "#D4E1F2",
        ["PurpleTextBrush"] = "#5D5AC8",
        ["PurpleText2Brush"] = "#4F5EE8",
        ["PurpleText3Brush"] = "#5868D8",
        ["PurpleDeepBrush"] = "#253D8F",
        ["PurpleMutedBrush"] = "#7A86A6",
        ["BlueTextBrush"] = "#2459B8",
        ["BlueDeepBrush"] = "#183F8E",
        ["BlueTealBrush"] = "#1D7A94",
    };

    /// <summary>
    /// 一二布布风格：奶油白底、可可棕字、草莓粉主色，薄荷绿和天蓝点缀。
    /// 像软糖贴纸：边框是温热的奶咖色，不用纯黑；卡片保持奶白，配一层很轻的暖影。
    /// </summary>
    private static readonly Dictionary<string, string> BubuOverrides = new()
    {
        ["InkBrush"] = "#4A302B",
        ["FieldBorderBrush"] = "#D9B8AE",
        ["OnAccentBrush"] = "#4A2A30",
        ["ShellBrush"] = "#FFF8F3",
        ["LimeBrush"] = "#FF9DB5",
        ["LimeDarkBrush"] = "#E9809A",
        ["NavSelectedBrush"] = "#FFE1E8",
        ["NavSelectedTextBrush"] = "#4A2A30",
        ["SegmentSelectedBrush"] = "#FFC2D0",
        ["SegmentSelectedTextBrush"] = "#4A2A30",
        ["CoralBrush"] = "#FF8FA3",
        ["SkyBrush"] = "#A9D8F5",
        ["YellowBrush"] = "#FFDE8A",
        ["PurpleBrush"] = "#D9C2F0",
        ["OutlineBrush"] = "#D9B8AE",
        ["CardEdgeBrush"] = "#EAD3C8",
        ["PaperBrush"] = "#FFF8F3",
        ["CardBrush"] = "#FFFFFF",
        ["BrightCardBrush"] = "#FFFDFC",
        ["CanvasBrush"] = "#FFF3EC",
        ["WarmWhiteBrush"] = "#FFF9F5",
        ["MutedBrush"] = "#8B6F68",
        ["SoftBrush"] = "#F7E8E0",
        ["SideTextBrush"] = "#8B6F68",
        ["SideHoverBrush"] = "#FCE9E4",
        ["SuccessSoftBrush"] = "#E3F3E7",
        ["DangerSoftBrush"] = "#FFE4E6",
        ["SkySoftBrush"] = "#EAF5FC",
        ["SidebarBrush"] = "#6E4B3F",
        ["DarkSurfaceBrush"] = "#6E4B3F",
        ["ShadowBrush"] = "#6E4B3F",
        ["ScrollThumbBrush"] = "#D8BEB2",
        ["SurfaceAltBrush"] = "#FFFAF7",
        ["SurfaceWarmBrush"] = "#FFFFFF",
        ["SurfaceWarm2Brush"] = "#FFF6F1",
        ["SurfaceBlueBrush"] = "#F1F8FD",
        ["LavenderSoftBrush"] = "#F7F0FB",
        ["LavenderSoft2Brush"] = "#FFF1F5",
        ["LavenderSoft3Brush"] = "#F2F0FC",
        ["WarningSoftBrush"] = "#FFF3DA",
        ["WarningBorderBrush"] = "#E8C98F",
        ["WarningTextBrush"] = "#7A4A00",
        ["WarningText2Brush"] = "#8A5A2B",
        ["LavenderBorderBrush"] = "#E5D4E8",
        ["NoteBrush"] = "#FFFDFB",
        ["Note2Brush"] = "#FFF6F2",
        ["SoftBorderBrush"] = "#EFD9CF",
        ["PurpleTextBrush"] = "#9A5B8E",
        ["PurpleText2Brush"] = "#A75D96",
        ["PurpleText3Brush"] = "#B06A9E",
        ["PurpleDeepBrush"] = "#6E405F",
        ["PurpleMutedBrush"] = "#A38A83",
        ["BlueTextBrush"] = "#4A6E99",
        ["BlueDeepBrush"] = "#35506F",
        ["BlueTealBrush"] = "#3D7C7F",
    };

    /// <summary>
    /// 焦糖拿铁：奶油纸面、焦糖主色、可可棕字，像一杯放了奶泡的拿铁。
    /// </summary>
    private static readonly Dictionary<string, string> LatteOverrides = new()
    {
        ["InkBrush"] = "#3C2B22",
        ["FieldBorderBrush"] = "#C4A688",
        ["OnAccentBrush"] = "#3C2B22",
        ["ShellBrush"] = "#FBF4EA",
        ["LimeBrush"] = "#E3B078",
        ["NavSelectedBrush"] = "#F7E4CC",
        ["NavSelectedTextBrush"] = "#3C2B22",
        ["SegmentSelectedBrush"] = "#EACAA6",
        ["SegmentSelectedTextBrush"] = "#3C2B22",
        ["LimeDarkBrush"] = "#C58A50",
        ["CoralBrush"] = "#E58C70",
        ["SkyBrush"] = "#B8CEDB",
        ["YellowBrush"] = "#F2CE84",
        ["PurpleBrush"] = "#CEB1C8",
        ["OutlineBrush"] = "#D5BEAA",
        ["CardEdgeBrush"] = "#E4D2C2",
        ["PaperBrush"] = "#FBF4EA",
        ["CardBrush"] = "#FFFFFF",
        ["BrightCardBrush"] = "#FFFDF9",
        ["CanvasBrush"] = "#FBF3E8",
        ["WarmWhiteBrush"] = "#FDF8F2",
        ["MutedBrush"] = "#866D5C",
        ["SoftBrush"] = "#F1E3D3",
        ["SideTextBrush"] = "#866D5C",
        ["SideHoverBrush"] = "#F8EBDE",
        ["SuccessSoftBrush"] = "#E8F1DE",
        ["DangerSoftBrush"] = "#FBE2DA",
        ["SkySoftBrush"] = "#EEF6FA",
        ["SidebarBrush"] = "#6A4634",
        ["DarkSurfaceBrush"] = "#6A4634",
        ["ShadowBrush"] = "#6A4634",
        ["ScrollThumbBrush"] = "#D7C0AC",
        ["SurfaceAltBrush"] = "#FDF9F4",
        ["SurfaceWarmBrush"] = "#FFFDF8",
        ["SurfaceWarm2Brush"] = "#FBF3E9",
        ["SurfaceBlueBrush"] = "#F7FAFC",
        ["LavenderSoftBrush"] = "#F8F0F5",
        ["LavenderSoft2Brush"] = "#FBF2E8",
        ["LavenderSoft3Brush"] = "#F4EFEA",
        ["WarningSoftBrush"] = "#FFF4DE",
        ["WarningBorderBrush"] = "#E6CA9A",
        ["WarningTextBrush"] = "#7A4A00",
        ["WarningText2Brush"] = "#8A5A2B",
        ["LavenderBorderBrush"] = "#E6D3C4",
        ["NoteBrush"] = "#FFFDF9",
        ["Note2Brush"] = "#FBF5ED",
        ["SoftBorderBrush"] = "#EADACB",
        ["PurpleTextBrush"] = "#8C5C7A",
        ["PurpleText2Brush"] = "#9A647F",
        ["PurpleText3Brush"] = "#A46C88",
        ["PurpleDeepBrush"] = "#5E3C4E",
        ["PurpleMutedBrush"] = "#A38B7D",
        ["BlueTextBrush"] = "#4C718A",
        ["BlueDeepBrush"] = "#365365",
        ["BlueTealBrush"] = "#3B7D7C",
    };

    /// <summary>
    /// 抹茶奶盖：浅抹茶绿主色、奶油底、深苔绿字，安静但不冷。
    /// </summary>
    private static readonly Dictionary<string, string> MatchaOverrides = new()
    {
        ["InkBrush"] = "#2F3C2A",
        ["FieldBorderBrush"] = "#A9BC97",
        ["OnAccentBrush"] = "#2F3C2A",
        ["ShellBrush"] = "#F6F8F0",
        ["LimeBrush"] = "#BBD69C",
        ["NavSelectedBrush"] = "#E6F1DA",
        ["NavSelectedTextBrush"] = "#2F3C2A",
        ["SegmentSelectedBrush"] = "#CBDFB4",
        ["SegmentSelectedTextBrush"] = "#2F3C2A",
        ["LimeDarkBrush"] = "#8FB66F",
        ["CoralBrush"] = "#E99A7E",
        ["SkyBrush"] = "#AFCBD6",
        ["YellowBrush"] = "#F0D68A",
        ["PurpleBrush"] = "#C9B7D8",
        ["OutlineBrush"] = "#C6D3B7",
        ["CardEdgeBrush"] = "#DCE5D1",
        ["PaperBrush"] = "#F7F9F1",
        ["CardBrush"] = "#FFFFFF",
        ["BrightCardBrush"] = "#FDFEF9",
        ["CanvasBrush"] = "#F3F7EB",
        ["WarmWhiteBrush"] = "#FAFCF4",
        ["MutedBrush"] = "#6E7A62",
        ["SoftBrush"] = "#E8F0DD",
        ["SideTextBrush"] = "#6E7A62",
        ["SideHoverBrush"] = "#EFF6E4",
        ["SuccessSoftBrush"] = "#E2F1DC",
        ["DangerSoftBrush"] = "#FBE5DD",
        ["SkySoftBrush"] = "#EDF6F8",
        ["SidebarBrush"] = "#3E5537",
        ["DarkSurfaceBrush"] = "#3E5537",
        ["ShadowBrush"] = "#3E5537",
        ["ScrollThumbBrush"] = "#C9D7BC",
        ["SurfaceAltBrush"] = "#FCFDF7",
        ["SurfaceWarmBrush"] = "#FBFDF5",
        ["SurfaceWarm2Brush"] = "#F2F7E8",
        ["SurfaceBlueBrush"] = "#F4F9F7",
        ["LavenderSoftBrush"] = "#F3F7EA",
        ["LavenderSoft2Brush"] = "#F7F9EF",
        ["LavenderSoft3Brush"] = "#EEF4E3",
        ["WarningSoftBrush"] = "#FFF6DE",
        ["WarningBorderBrush"] = "#E3D08F",
        ["WarningTextBrush"] = "#7A4A00",
        ["WarningText2Brush"] = "#8A5A2B",
        ["LavenderBorderBrush"] = "#DEE8D4",
        ["NoteBrush"] = "#FDFEF9",
        ["Note2Brush"] = "#F7FAF0",
        ["SoftBorderBrush"] = "#DCE7D1",
        ["PurpleTextBrush"] = "#69815A",
        ["PurpleText2Brush"] = "#748D63",
        ["PurpleText3Brush"] = "#7E986C",
        ["PurpleDeepBrush"] = "#44573C",
        ["PurpleMutedBrush"] = "#8E9A83",
        ["BlueTextBrush"] = "#4D7380",
        ["BlueDeepBrush"] = "#38545B",
        ["BlueTealBrush"] = "#3A7B70",
    };

    /// <summary>
    /// 香芋奶昔：奶油底上的灰紫和芋泥色，低对比但不灰暗。
    /// </summary>
    private static readonly Dictionary<string, string> LavenderOverrides = new()
    {
        ["InkBrush"] = "#3D3047",
        ["FieldBorderBrush"] = "#B8A7C9",
        ["OnAccentBrush"] = "#3D3047",
        ["ShellBrush"] = "#FAF7FC",
        ["LimeBrush"] = "#C7B0E2",
        ["NavSelectedBrush"] = "#F0E6F8",
        ["NavSelectedTextBrush"] = "#3D3047",
        ["SegmentSelectedBrush"] = "#D8C5EA",
        ["SegmentSelectedTextBrush"] = "#3D3047",
        ["LimeDarkBrush"] = "#A886C7",
        ["CoralBrush"] = "#E797A8",
        ["SkyBrush"] = "#B9CBE8",
        ["YellowBrush"] = "#F0D69A",
        ["PurpleBrush"] = "#CBB7E0",
        ["OutlineBrush"] = "#D5C7E1",
        ["CardEdgeBrush"] = "#E7DCF0",
        ["PaperBrush"] = "#FAF7FC",
        ["CardBrush"] = "#FFFFFF",
        ["BrightCardBrush"] = "#FEFCFF",
        ["CanvasBrush"] = "#F7F2FB",
        ["WarmWhiteBrush"] = "#FCF9FD",
        ["MutedBrush"] = "#7E708B",
        ["SoftBrush"] = "#EEE7F5",
        ["SideTextBrush"] = "#7E708B",
        ["SideHoverBrush"] = "#F6EFFA",
        ["SuccessSoftBrush"] = "#E8F0E2",
        ["DangerSoftBrush"] = "#FBE3E6",
        ["SkySoftBrush"] = "#EFF3FA",
        ["SidebarBrush"] = "#4D3A5C",
        ["DarkSurfaceBrush"] = "#4D3A5C",
        ["ShadowBrush"] = "#4D3A5C",
        ["ScrollThumbBrush"] = "#D4C7DE",
        ["SurfaceAltBrush"] = "#FDFAFF",
        ["SurfaceWarmBrush"] = "#FBF8FD",
        ["SurfaceWarm2Brush"] = "#F5EFF9",
        ["SurfaceBlueBrush"] = "#F5F7FC",
        ["LavenderSoftBrush"] = "#F4EEFA",
        ["LavenderSoft2Brush"] = "#F8F1FB",
        ["LavenderSoft3Brush"] = "#F1EAF7",
        ["WarningSoftBrush"] = "#FFF5E2",
        ["WarningBorderBrush"] = "#E5CFA2",
        ["WarningTextBrush"] = "#7A4A00",
        ["WarningText2Brush"] = "#8A5A2B",
        ["LavenderBorderBrush"] = "#E4D9ED",
        ["NoteBrush"] = "#FEFCFF",
        ["Note2Brush"] = "#F8F3FC",
        ["SoftBorderBrush"] = "#E4DAEC",
        ["PurpleTextBrush"] = "#805F96",
        ["PurpleText2Brush"] = "#8C6AA0",
        ["PurpleText3Brush"] = "#9674AA",
        ["PurpleDeepBrush"] = "#564063",
        ["PurpleMutedBrush"] = "#9A8CA5",
        ["BlueTextBrush"] = "#586E92",
        ["BlueDeepBrush"] = "#3F526B",
        ["BlueTealBrush"] = "#4C7C83",
    };

    /// <summary>
    /// 海盐苏打：海沫绿、奶白和苏打水一样的浅青，适合长时间看。
    /// </summary>
    private static readonly Dictionary<string, string> OceanOverrides = new()
    {
        ["InkBrush"] = "#203B3A",
        ["FieldBorderBrush"] = "#94BDB7",
        ["OnAccentBrush"] = "#203B3A",
        ["ShellBrush"] = "#F4FAF8",
        ["LimeBrush"] = "#8FD3C8",
        ["NavSelectedBrush"] = "#DDF2EC",
        ["NavSelectedTextBrush"] = "#203B3A",
        ["SegmentSelectedBrush"] = "#B9E4DA",
        ["SegmentSelectedTextBrush"] = "#203B3A",
        ["LimeDarkBrush"] = "#5FAEA3",
        ["CoralBrush"] = "#E9997F",
        ["SkyBrush"] = "#A7CEDF",
        ["YellowBrush"] = "#F1D58A",
        ["PurpleBrush"] = "#B9C7D9",
        ["OutlineBrush"] = "#C0D6D2",
        ["CardEdgeBrush"] = "#D5E7E3",
        ["PaperBrush"] = "#F5FAF8",
        ["CardBrush"] = "#FFFFFF",
        ["BrightCardBrush"] = "#FBFEFD",
        ["CanvasBrush"] = "#EFF8F5",
        ["WarmWhiteBrush"] = "#F8FCFA",
        ["MutedBrush"] = "#607B78",
        ["SoftBrush"] = "#E1F1ED",
        ["SideTextBrush"] = "#607B78",
        ["SideHoverBrush"] = "#EAF7F3",
        ["SuccessSoftBrush"] = "#E0F2E7",
        ["DangerSoftBrush"] = "#FBE3DD",
        ["SkySoftBrush"] = "#EAF4F9",
        ["SidebarBrush"] = "#2F5350",
        ["DarkSurfaceBrush"] = "#2F5350",
        ["ShadowBrush"] = "#2F5350",
        ["ScrollThumbBrush"] = "#C2D8D4",
        ["SurfaceAltBrush"] = "#FAFDFC",
        ["SurfaceWarmBrush"] = "#F7FCFA",
        ["SurfaceWarm2Brush"] = "#EFF9F5",
        ["SurfaceBlueBrush"] = "#F0F8FB",
        ["LavenderSoftBrush"] = "#EEF8F6",
        ["LavenderSoft2Brush"] = "#F2FAF8",
        ["LavenderSoft3Brush"] = "#EAF5F2",
        ["WarningSoftBrush"] = "#FFF5E1",
        ["WarningBorderBrush"] = "#E5D0A5",
        ["WarningTextBrush"] = "#7A4A00",
        ["WarningText2Brush"] = "#8A5A2B",
        ["LavenderBorderBrush"] = "#D9E9E5",
        ["NoteBrush"] = "#FBFEFD",
        ["Note2Brush"] = "#F2FAF7",
        ["SoftBorderBrush"] = "#D8EAE6",
        ["PurpleTextBrush"] = "#4F7A78",
        ["PurpleText2Brush"] = "#598582",
        ["PurpleText3Brush"] = "#638F8C",
        ["PurpleDeepBrush"] = "#355C59",
        ["PurpleMutedBrush"] = "#819C98",
        ["BlueTextBrush"] = "#356D87",
        ["BlueDeepBrush"] = "#285469",
        ["BlueTealBrush"] = "#2E7A76",
    };

    /// <summary>
    /// 奶油极简：来自 luckymaomi 风格库的 Kawaii Minimal，草莓奶粉 + 奶油白，
    /// 只保留最少的描边，靠圆角和留白把界面压软。
    /// </summary>
    private static readonly Dictionary<string, string> KawaiiOverrides = new()
    {
        ["InkBrush"] = "#4A3540",
        ["FieldBorderBrush"] = "#E6C8D2",
        ["OnAccentBrush"] = "#4A2F3A",
        ["ShellBrush"] = "#FFF9F7",
        ["LimeBrush"] = "#F7B8C8",
        ["LimeDarkBrush"] = "#E79CB1",
        ["NavSelectedBrush"] = "#FDE3EA",
        ["NavSelectedTextBrush"] = "#4A2F3A",
        ["SegmentSelectedBrush"] = "#F9C9D6",
        ["SegmentSelectedTextBrush"] = "#4A2F3A",
        ["CoralBrush"] = "#F49BA7",
        ["SkyBrush"] = "#B9D9F2",
        ["YellowBrush"] = "#FBE3A3",
        ["PurpleBrush"] = "#DCC8F2",
        ["OutlineBrush"] = "#E6C8D2",
        ["CardEdgeBrush"] = "#EFD8DF",
        ["PaperBrush"] = "#FFF9F7",
        ["CardBrush"] = "#FFFFFF",
        ["BrightCardBrush"] = "#FFFDFC",
        ["CanvasBrush"] = "#FFF4F7",
        ["WarmWhiteBrush"] = "#FFF8FB",
        ["MutedBrush"] = "#8B7079",
        ["SoftBrush"] = "#F8E8EC",
        ["SideTextBrush"] = "#8B7079",
        ["SideHoverBrush"] = "#FDF0F3",
        ["SuccessSoftBrush"] = "#E8F6EA",
        ["DangerSoftBrush"] = "#FFE6E8",
        ["SkySoftBrush"] = "#EDF7FD",
        ["SidebarBrush"] = "#8D5D6B",
        ["DarkSurfaceBrush"] = "#8D5D6B",
        ["ShadowBrush"] = "#8D5D6B",
        ["ScrollThumbBrush"] = "#D8C1C7",
        ["SurfaceAltBrush"] = "#FFFBFB",
        ["SurfaceWarmBrush"] = "#FFFDFB",
        ["SurfaceWarm2Brush"] = "#FFF6F8",
        ["SurfaceBlueBrush"] = "#F4FAFD",
        ["LavenderSoftBrush"] = "#FBF2FF",
        ["LavenderSoft2Brush"] = "#FFF1F5",
        ["LavenderSoft3Brush"] = "#F8F0FC",
        ["WarningSoftBrush"] = "#FFF4DE",
        ["WarningBorderBrush"] = "#E9CFA6",
        ["WarningTextBrush"] = "#7A4A00",
        ["WarningText2Brush"] = "#8A5A2B",
        ["LavenderBorderBrush"] = "#EAD8EF",
        ["NoteBrush"] = "#FFFDFC",
        ["Note2Brush"] = "#FFF6FA",
        ["SoftBorderBrush"] = "#F0DCE2",
        ["PurpleTextBrush"] = "#9A5B8E",
        ["PurpleText2Brush"] = "#A75D96",
        ["PurpleText3Brush"] = "#B06A9E",
        ["PurpleDeepBrush"] = "#6E405F",
        ["PurpleMutedBrush"] = "#A38A93",
        ["BlueTextBrush"] = "#4A6E99",
        ["BlueDeepBrush"] = "#35506F",
        ["BlueTealBrush"] = "#3D7C89",
    };

    /// <summary>
    /// 吉卜力：奶油纸、草绿、土陶橙和一小片天空蓝；不做高饱和，不压暗。
    /// </summary>
    private static readonly Dictionary<string, string> GhibliOverrides = new()
    {
        ["InkBrush"] = "#34402F",
        ["FieldBorderBrush"] = "#C9D2B7",
        ["OnAccentBrush"] = "#2F3A27",
        ["ShellBrush"] = "#FAF6E8",
        ["LimeBrush"] = "#A8C97F",
        ["LimeDarkBrush"] = "#8FB266",
        ["NavSelectedBrush"] = "#DDE9C8",
        ["NavSelectedTextBrush"] = "#2F3A27",
        ["SegmentSelectedBrush"] = "#C9DDAE",
        ["SegmentSelectedTextBrush"] = "#2F3A27",
        ["CoralBrush"] = "#D98A6A",
        ["SkyBrush"] = "#9BC7D9",
        ["YellowBrush"] = "#E9C46A",
        ["PurpleBrush"] = "#C7B8D9",
        ["OutlineBrush"] = "#C9D2B7",
        ["CardEdgeBrush"] = "#D9D2BC",
        ["PaperBrush"] = "#FAF6E8",
        ["CardBrush"] = "#FFFDF7",
        ["BrightCardBrush"] = "#FFFDF7",
        ["CanvasBrush"] = "#F5F1E3",
        ["WarmWhiteBrush"] = "#FBF7EB",
        ["MutedBrush"] = "#6E7060",
        ["SoftBrush"] = "#E8E4D4",
        ["SideTextBrush"] = "#6E7060",
        ["SideHoverBrush"] = "#EEF0DF",
        ["SuccessSoftBrush"] = "#E2EFD9",
        ["DangerSoftBrush"] = "#F8E3D9",
        ["SkySoftBrush"] = "#E7F2F5",
        ["SidebarBrush"] = "#4A5A3F",
        ["DarkSurfaceBrush"] = "#4A5A3F",
        ["ShadowBrush"] = "#4A5A3F",
        ["ScrollThumbBrush"] = "#C2C9B3",
        ["SurfaceAltBrush"] = "#FBF9F0",
        ["SurfaceWarmBrush"] = "#FCF8EC",
        ["SurfaceWarm2Brush"] = "#F7F3E3",
        ["SurfaceBlueBrush"] = "#F1F6F5",
        ["LavenderSoftBrush"] = "#F4F1F8",
        ["LavenderSoft2Brush"] = "#F7F0F4",
        ["LavenderSoft3Brush"] = "#EEF1E6",
        ["WarningSoftBrush"] = "#FBF3D8",
        ["WarningBorderBrush"] = "#DCC794",
        ["WarningTextBrush"] = "#72521A",
        ["WarningText2Brush"] = "#7D5C2B",
        ["LavenderBorderBrush"] = "#DED8E5",
        ["NoteBrush"] = "#FFFDF8",
        ["Note2Brush"] = "#F8F5E9",
        ["SoftBorderBrush"] = "#DDD6C2",
        ["PurpleTextBrush"] = "#6B5C7A",
        ["PurpleText2Brush"] = "#796786",
        ["PurpleText3Brush"] = "#857792",
        ["PurpleDeepBrush"] = "#4F455C",
        ["PurpleMutedBrush"] = "#87826F",
        ["BlueTextBrush"] = "#3B6A78",
        ["BlueDeepBrush"] = "#2E5663",
        ["BlueTealBrush"] = "#3E7773",
    };

    /// <summary>
    /// 手绘纸片：来自 Hand-Drawn Doodle，米黄纸 + 软铅笔字 + 荧光笔黄和陶土橙。
    /// </summary>
    private static readonly Dictionary<string, string> DoodleOverrides = new()
    {
        ["InkBrush"] = "#2E2B26",
        ["FieldBorderBrush"] = "#D8CDBC",
        ["OnAccentBrush"] = "#2E2B26",
        ["ShellBrush"] = "#FBF7EE",
        ["LimeBrush"] = "#F2C14E",
        ["LimeDarkBrush"] = "#D9A63A",
        ["NavSelectedBrush"] = "#F7E3B0",
        ["NavSelectedTextBrush"] = "#2E2B26",
        ["SegmentSelectedBrush"] = "#F4D58D",
        ["SegmentSelectedTextBrush"] = "#2E2B26",
        ["CoralBrush"] = "#E5794E",
        ["SkyBrush"] = "#A8C9E8",
        ["YellowBrush"] = "#F6D776",
        ["PurpleBrush"] = "#CBB8E8",
        ["OutlineBrush"] = "#D8CDBC",
        ["CardEdgeBrush"] = "#E2D6C2",
        ["PaperBrush"] = "#FBF7EE",
        ["CardBrush"] = "#FFFDF9",
        ["BrightCardBrush"] = "#FFFDF9",
        ["CanvasBrush"] = "#F8F2E5",
        ["WarmWhiteBrush"] = "#FDF9F0",
        ["MutedBrush"] = "#746A5B",
        ["SoftBrush"] = "#EFE8D8",
        ["SideTextBrush"] = "#746A5B",
        ["SideHoverBrush"] = "#F5EEDF",
        ["SuccessSoftBrush"] = "#E5F0D7",
        ["DangerSoftBrush"] = "#FBE1D7",
        ["SkySoftBrush"] = "#EAF3FA",
        ["SidebarBrush"] = "#5A4C3B",
        ["DarkSurfaceBrush"] = "#5A4C3B",
        ["ShadowBrush"] = "#5A4C3B",
        ["ScrollThumbBrush"] = "#D3C5B1",
        ["SurfaceAltBrush"] = "#FCF8EF",
        ["SurfaceWarmBrush"] = "#FDFAF2",
        ["SurfaceWarm2Brush"] = "#F8F2E4",
        ["SurfaceBlueBrush"] = "#F3F8FB",
        ["LavenderSoftBrush"] = "#F7F1FA",
        ["LavenderSoft2Brush"] = "#FBF0EB",
        ["LavenderSoft3Brush"] = "#F1EEE4",
        ["WarningSoftBrush"] = "#FFF2D2",
        ["WarningBorderBrush"] = "#E2C987",
        ["WarningTextBrush"] = "#7A5200",
        ["WarningText2Brush"] = "#8A5A2B",
        ["LavenderBorderBrush"] = "#E2D6E8",
        ["NoteBrush"] = "#FFFCF5",
        ["Note2Brush"] = "#F8F2E8",
        ["SoftBorderBrush"] = "#E7DCCB",
        ["PurpleTextBrush"] = "#7A5A8A",
        ["PurpleText2Brush"] = "#8A5E96",
        ["PurpleText3Brush"] = "#966B9E",
        ["PurpleDeepBrush"] = "#5E406F",
        ["PurpleMutedBrush"] = "#8E8378",
        ["BlueTextBrush"] = "#4A6E99",
        ["BlueDeepBrush"] = "#35506F",
        ["BlueTealBrush"] = "#3D7C7F",
    };

    /// <summary>
    /// 日系留白：暖白纸、发丝边、鼠尾草绿和很轻的灰褐字，靠留白而不是阴影做层次。
    /// </summary>
    private static readonly Dictionary<string, string> JapaneseOverrides = new()
    {
        ["InkBrush"] = "#33322D",
        ["FieldBorderBrush"] = "#D8D2C4",
        ["OnAccentBrush"] = "#33322D",
        ["ShellBrush"] = "#F7F4EC",
        ["LimeBrush"] = "#A8BFA3",
        ["LimeDarkBrush"] = "#8FA68A",
        ["NavSelectedBrush"] = "#E3EBDD",
        ["NavSelectedTextBrush"] = "#33322D",
        ["SegmentSelectedBrush"] = "#CFDBC8",
        ["SegmentSelectedTextBrush"] = "#33322D",
        ["CoralBrush"] = "#C98C7A",
        ["SkyBrush"] = "#B7CBD6",
        ["YellowBrush"] = "#DDD2A8",
        ["PurpleBrush"] = "#C4BFD3",
        ["OutlineBrush"] = "#D8D2C4",
        ["CardEdgeBrush"] = "#DED8CC",
        ["PaperBrush"] = "#F7F4EC",
        ["CardBrush"] = "#FFFDF9",
        ["BrightCardBrush"] = "#FFFDF9",
        ["CanvasBrush"] = "#F4F1E9",
        ["WarmWhiteBrush"] = "#FBF8F1",
        ["MutedBrush"] = "#7A766B",
        ["SoftBrush"] = "#ECE7DC",
        ["SideTextBrush"] = "#7A766B",
        ["SideHoverBrush"] = "#F1EDE2",
        ["SuccessSoftBrush"] = "#E4EFE1",
        ["DangerSoftBrush"] = "#F2E4DD",
        ["SkySoftBrush"] = "#EDF3F5",
        ["SidebarBrush"] = "#4C5048",
        ["DarkSurfaceBrush"] = "#4C5048",
        ["ShadowBrush"] = "#4C5048",
        ["ScrollThumbBrush"] = "#C9C4B7",
        ["SurfaceAltBrush"] = "#FAF8F2",
        ["SurfaceWarmBrush"] = "#FBF8F1",
        ["SurfaceWarm2Brush"] = "#F7F3E9",
        ["SurfaceBlueBrush"] = "#F1F5F5",
        ["LavenderSoftBrush"] = "#F5F2F7",
        ["LavenderSoft2Brush"] = "#FAF3F0",
        ["LavenderSoft3Brush"] = "#EFEEE6",
        ["WarningSoftBrush"] = "#FBF4DF",
        ["WarningBorderBrush"] = "#DCCFA7",
        ["WarningTextBrush"] = "#6F541A",
        ["WarningText2Brush"] = "#7B5A2B",
        ["LavenderBorderBrush"] = "#DED9E4",
        ["NoteBrush"] = "#FFFDF9",
        ["Note2Brush"] = "#F8F5ED",
        ["SoftBorderBrush"] = "#E1DCD0",
        ["PurpleTextBrush"] = "#6C6278",
        ["PurpleText2Brush"] = "#7A6A88",
        ["PurpleText3Brush"] = "#857392",
        ["PurpleDeepBrush"] = "#4F455C",
        ["PurpleMutedBrush"] = "#87827A",
        ["BlueTextBrush"] = "#4A6A78",
        ["BlueDeepBrush"] = "#35525E",
        ["BlueTealBrush"] = "#3D7A78",
    };

    /// <summary>
    /// 超现实梦境：奶油纸面 + 午夜蓝侧栏，玫瑰粉和沙漠金做强调；
    /// 卡片用奶油到玫瑰的极浅渐变，阴影是玫瑰光晕，不用黑色投影。
    /// </summary>
    private static readonly Dictionary<string, string> SurrealOverrides = new()
    {
        ["InkBrush"] = "#1A1A3E",
        ["FieldBorderBrush"] = "#B9A48B",
        ["OnAccentBrush"] = "#F0ECE4",
        ["ShellBrush"] = "#F0ECE4",
        ["LimeBrush"] = "#1A1A3E",
        ["LimeDarkBrush"] = "#D4A574",
        ["NavSelectedBrush"] = "#E7D2D2",
        ["NavSelectedTextBrush"] = "#1A1A3E",
        ["SegmentSelectedBrush"] = "#D8C7C0",
        ["SegmentSelectedTextBrush"] = "#1A1A3E",
        ["CoralBrush"] = "#B07A45",
        ["SkyBrush"] = "#4A3F6B",
        ["YellowBrush"] = "#D4A574",
        ["PurpleBrush"] = "#7B719B",
        ["OutlineBrush"] = "#B9A48B",
        ["CardEdgeBrush"] = "#D4C7B8",
        ["PaperBrush"] = "#F0ECE4",
        ["CardBrush"] = "#FCF8F1",
        ["BrightCardBrush"] = "#FFFDF8",
        ["CanvasBrush"] = "#EDE5E8",
        ["WarmWhiteBrush"] = "#F8F2EA",
        ["MutedBrush"] = "#6F6678",
        ["SoftBrush"] = "#E4DDD8",
        ["SideTextBrush"] = "#F0ECE4",
        ["SideHoverBrush"] = "#2B2B54",
        ["SuccessSoftBrush"] = "#E4EEDC",
        ["DangerSoftBrush"] = "#F3DDD7",
        ["SkySoftBrush"] = "#ECE8F2",
        ["SidebarBrush"] = "#1A1A3E",
        ["DarkSurfaceBrush"] = "#1A1A3E",
        ["ShadowBrush"] = "#1A1A3E",
        ["ScrollThumbBrush"] = "#B7A48F",
        ["SurfaceAltBrush"] = "#FBF6EF",
        ["SurfaceWarmBrush"] = "#FDF8F1",
        ["SurfaceWarm2Brush"] = "#F7EFE8",
        ["SurfaceBlueBrush"] = "#F0EEF4",
        ["LavenderSoftBrush"] = "#F4EFF6",
        ["LavenderSoft2Brush"] = "#FBF0EE",
        ["LavenderSoft3Brush"] = "#F2EBE5",
        ["WarningSoftBrush"] = "#FCF2DE",
        ["WarningBorderBrush"] = "#D9C09A",
        ["WarningTextBrush"] = "#74521F",
        ["WarningText2Brush"] = "#82602D",
        ["LavenderBorderBrush"] = "#DCD1E2",
        ["NoteBrush"] = "#FCF8F1",
        ["Note2Brush"] = "#F6EEE8",
        ["SoftBorderBrush"] = "#DCD0C2",
        ["PurpleTextBrush"] = "#4A3F6B",
        ["PurpleText2Brush"] = "#5A4B7F",
        ["PurpleText3Brush"] = "#69598C",
        ["PurpleDeepBrush"] = "#2D2650",
        ["PurpleMutedBrush"] = "#887E91",
        ["BlueTextBrush"] = "#4A3F6B",
        ["BlueDeepBrush"] = "#2D2650",
        ["BlueTealBrush"] = "#4E6F6A",
    };

    /// <summary>
    /// 水感拟态（内部 key 仍保留 jelly）：不是奶油贴纸，而是一层很透明的水膜。
    /// 页面和侧栏是牛奶白半透明水凝胶，文字是水底深青；主色是青绿水光，
    /// 边框只用半透明白色高光，靠柔影和大圆角做厚度。
    /// </summary>
    private static readonly Dictionary<string, string> JellyOverrides = new()
    {
        ["InkBrush"] = "#123A3D",
        ["FieldBorderBrush"] = "#7FA8A5",
        ["OnAccentBrush"] = "#0D3230",
        ["ShellBrush"] = "#E8F7F5",
        ["LimeBrush"] = "#7EDDD2",
        ["LimeDarkBrush"] = "#45B6B0",
        ["NavSelectedBrush"] = "#B8CDEFE8",
        ["NavSelectedTextBrush"] = "#0F3B39",
        ["SegmentSelectedBrush"] = "#B8B7E9DF",
        ["SegmentSelectedTextBrush"] = "#0F3B39",
        ["CoralBrush"] = "#FFA08F",
        ["SkyBrush"] = "#9DCEF2",
        ["YellowBrush"] = "#FFE29C",
        ["PurpleBrush"] = "#CDBBEF",
        ["OutlineBrush"] = "#8FB8B5",
        ["CardEdgeBrush"] = "#B8FFFFFF",
        ["PaperBrush"] = "#D9FFFFFF",
        ["CardBrush"] = "#E6FFFFFF",
        ["BrightCardBrush"] = "#F2FFFFFF",
        ["CanvasBrush"] = "#D9FFFFFF",
        ["WarmWhiteBrush"] = "#D9FFFFFF",
        ["MutedBrush"] = "#476D70",
        ["SoftBrush"] = "#99DFF0EE",
        ["SideTextBrush"] = "#466B6D",
        ["SideHoverBrush"] = "#B8FFFFFF",
        ["SuccessSoftBrush"] = "#B8DDF6E4",
        ["DangerSoftBrush"] = "#B8FFE0DA",
        ["SkySoftBrush"] = "#B8E8F3FA",
        ["SidebarBrush"] = "#103B3C",
        ["DarkSurfaceBrush"] = "#0B3032",
        ["ShadowBrush"] = "#00000000",
        ["ScrollThumbBrush"] = "#99B9D6D3",
        ["SurfaceAltBrush"] = "#CCF7FCFB",
        ["SurfaceWarmBrush"] = "#CCF2FBF7",
        ["SurfaceWarm2Brush"] = "#CCEAF6F3",
        ["SurfaceBlueBrush"] = "#CCEFF8FA",
        ["LavenderSoftBrush"] = "#CCF2EBFA",
        ["LavenderSoft2Brush"] = "#CCFFF0F3",
        ["LavenderSoft3Brush"] = "#CCEDF4F6",
        ["WarningSoftBrush"] = "#CCFFF2D8",
        ["WarningBorderBrush"] = "#E9D2AA",
        ["WarningTextBrush"] = "#8A5F23",
        ["WarningText2Brush"] = "#8A6A45",
        ["LavenderBorderBrush"] = "#DDCEE3",
        ["NoteBrush"] = "#E6FFFFFF",
        ["Note2Brush"] = "#D9FFFFFF",
        ["SoftBorderBrush"] = "#99CDE5E3",
        ["PurpleTextBrush"] = "#4E6F91",
        ["PurpleText2Brush"] = "#5D7B9E",
        ["PurpleText3Brush"] = "#6A87AA",
        ["PurpleDeepBrush"] = "#2D4D69",
        ["PurpleMutedBrush"] = "#8A9FAD",
        ["BlueTextBrush"] = "#316B85",
        ["BlueDeepBrush"] = "#24566B",
        ["BlueTealBrush"] = "#2F7778",
    };

    /// <summary>
    /// Switch 掌机主题：浅灰机身、白色游戏瓷砖、任天堂红主色和 Joy-Con 蓝辅色。
    /// 不做黑底白描边，保持干净、亮堂的掌机 Home Menu 观感。
    /// </summary>
    private static readonly Dictionary<string, string> SwitchOverrides = new()
    {
        ["InkBrush"] = "#20242A",
        ["FieldBorderBrush"] = "#AEB8C4",
        ["OnAccentBrush"] = "#FFFFFF",
        ["ShellBrush"] = "#EEF1F5",
        ["LimeBrush"] = "#E60012",
        ["LimeDarkBrush"] = "#B8000E",
        ["NavSelectedBrush"] = "#FFE3E6",
        ["NavSelectedTextBrush"] = "#C40010",
        ["SegmentSelectedBrush"] = "#DDF3FB",
        ["SegmentSelectedTextBrush"] = "#006E8C",
        ["CoralBrush"] = "#FF6B81",
        ["SkyBrush"] = "#00A0E9",
        ["YellowBrush"] = "#FFCB3D",
        ["PurpleBrush"] = "#7A6AF6",
        ["OutlineBrush"] = "#B6C0CB",
        ["CardEdgeBrush"] = "#D7DDE5",
        ["PaperBrush"] = "#F3F5F8",
        ["CardBrush"] = "#FFFFFF",
        ["MutedBrush"] = "#68727E",
        ["SoftBrush"] = "#E8EDF3",
        ["SideTextBrush"] = "#66707C",
        ["SideHoverBrush"] = "#E9EEF4",
        ["SuccessSoftBrush"] = "#E4F7E7",
        ["DangerSoftBrush"] = "#FFE7EA",
        ["SkySoftBrush"] = "#E2F4FB",
        ["SidebarBrush"] = "#FAFBFC",
        ["DarkSurfaceBrush"] = "#20242A",
        ["ShadowBrush"] = "#00000000",
        ["ScrollThumbBrush"] = "#AEB9C4",
        ["BrightCardBrush"] = "#FFFFFF",
        ["SurfaceAltBrush"] = "#F7F9FB",
        ["SurfaceWarmBrush"] = "#F7F9FB",
        ["SurfaceWarm2Brush"] = "#F2F5F8",
        ["SurfaceBlueBrush"] = "#F1F7FB",
        ["LavenderSoftBrush"] = "#F4F0FF",
        ["LavenderSoft2Brush"] = "#FFF9FB",
        ["LavenderSoft3Brush"] = "#F0F5F9",
        ["WarningSoftBrush"] = "#FFF4DD",
        ["WarningBorderBrush"] = "#E8D3A8",
        ["WarningTextBrush"] = "#8A5A00",
        ["WarningText2Brush"] = "#8A6B2B",
        ["LavenderBorderBrush"] = "#DCD6E8",
        ["CanvasBrush"] = "#ECEFF4",
        ["WarmWhiteBrush"] = "#F8F9FB",
        ["NoteBrush"] = "#FFFFFF",
        ["Note2Brush"] = "#FAFBFC",
        ["SoftBorderBrush"] = "#D3DAE2",
        ["PurpleTextBrush"] = "#5B54C7",
        ["PurpleText2Brush"] = "#6A5BEA",
        ["PurpleText3Brush"] = "#7A6CF0",
        ["PurpleDeepBrush"] = "#3F398F",
        ["PurpleMutedBrush"] = "#8A88A8",
        ["BlueTextBrush"] = "#176C9A",
        ["BlueDeepBrush"] = "#12577D",
        ["BlueTealBrush"] = "#007C93",
    };

    /// <summary>
    /// 日出·油画：晨雾、蜜桃粉、浅金和草坡绿；整窗铺一张油画，纸卡半透明，
    /// 让画从页面和侧栏的留白里透出来，而不是把画压在界面后面当一张壁纸。
    /// </summary>
    private static readonly Dictionary<string, string> SunriseOverrides = new()
    {
        ["InkBrush"] = "#3D3329",
        ["FieldBorderBrush"] = "#BFAF98",
        ["OnAccentBrush"] = "#3B2D21",
        ["ShellBrush"] = "#FBF3E4",
        ["LimeBrush"] = "#F1C36B",
        ["LimeDarkBrush"] = "#D5A044",
        ["NavSelectedBrush"] = "#F8E4B8",
        ["NavSelectedTextBrush"] = "#3B2D21",
        ["SegmentSelectedBrush"] = "#EFCB88",
        ["SegmentSelectedTextBrush"] = "#3B2D21",
        ["CoralBrush"] = "#E87958",
        ["SkyBrush"] = "#A9C6E0",
        ["YellowBrush"] = "#F6D88A",
        ["PurpleBrush"] = "#CBB4D8",
        ["OutlineBrush"] = "#9D8972",
        ["CardEdgeBrush"] = "#D4C1A7",
        ["PaperBrush"] = "#D9FFF8EF",
        ["CardBrush"] = "#F3FFFCF5",
        ["BrightCardBrush"] = "#F7FFFDF8",
        ["CanvasBrush"] = "#E6F8F0E0",
        ["WarmWhiteBrush"] = "#E4FBF3E4",
        ["MutedBrush"] = "#756454",
        ["SoftBrush"] = "#EADCC7",
        ["SideTextBrush"] = "#6A5848",
        ["SideHoverBrush"] = "#F2E3CF",
        ["SuccessSoftBrush"] = "#E2EFD5",
        ["DangerSoftBrush"] = "#F9DCD2",
        ["SkySoftBrush"] = "#E9F2F7",
        ["SidebarBrush"] = "#6B503B",
        ["DarkSurfaceBrush"] = "#6B503B",
        ["ShadowBrush"] = "#8A5A35",
        ["ScrollThumbBrush"] = "#CFB99B",
        ["SurfaceAltBrush"] = "#FAF8F0",
        ["SurfaceWarmBrush"] = "#FDF9EF",
        ["SurfaceWarm2Brush"] = "#F8F0E2",
        ["SurfaceBlueBrush"] = "#F1F7F8",
        ["LavenderSoftBrush"] = "#F5EFF8",
        ["LavenderSoft2Brush"] = "#FCF0EC",
        ["LavenderSoft3Brush"] = "#F3EDE3",
        ["WarningSoftBrush"] = "#FFF3D8",
        ["WarningBorderBrush"] = "#E5CB9A",
        ["WarningTextBrush"] = "#7A4A00",
        ["WarningText2Brush"] = "#8A5A2B",
        ["LavenderBorderBrush"] = "#E1D4E5",
        ["NoteBrush"] = "#F7FCFAF3",
        ["Note2Brush"] = "#F4F7F1E6",
        ["SoftBorderBrush"] = "#E2D3BA",
        ["PurpleTextBrush"] = "#7D5A7A",
        ["PurpleText2Brush"] = "#8B5F82",
        ["PurpleText3Brush"] = "#966A8A",
        ["PurpleDeepBrush"] = "#573A52",
        ["PurpleMutedBrush"] = "#8F7F70",
        ["BlueTextBrush"] = "#4D6E88",
        ["BlueDeepBrush"] = "#36556B",
        ["BlueTealBrush"] = "#3D7A76",
    };

    /// <summary>
    /// 日落·油画：杏橙、珊瑚红、暮紫和湖面的暖反光；正文仍是深梅色，
    /// 画面浓但纸卡偏奶油，保证长句阅读不被背景吃掉。
    /// </summary>
    private static readonly Dictionary<string, string> SunsetOverrides = new()
    {
        ["InkBrush"] = "#3C2A33",
        ["FieldBorderBrush"] = "#B99E9A",
        ["OnAccentBrush"] = "#3B2730",
        ["ShellBrush"] = "#F8E7DA",
        ["LimeBrush"] = "#F0A45E",
        ["LimeDarkBrush"] = "#D98641",
        ["NavSelectedBrush"] = "#F6D6C4",
        ["NavSelectedTextBrush"] = "#3C2A33",
        ["SegmentSelectedBrush"] = "#ECA97C",
        ["SegmentSelectedTextBrush"] = "#3C2A33",
        ["CoralBrush"] = "#E6695A",
        ["SkyBrush"] = "#93A9C8",
        ["YellowBrush"] = "#F4C36B",
        ["PurpleBrush"] = "#B99AC0",
        ["OutlineBrush"] = "#9C7E7D",
        ["CardEdgeBrush"] = "#D5B8AE",
        ["PaperBrush"] = "#D9FFEFE1",
        ["CardBrush"] = "#F3FFF8EF",
        ["BrightCardBrush"] = "#F7FFF9F2",
        ["CanvasBrush"] = "#E6F4E8DC",
        ["WarmWhiteBrush"] = "#E4F9EBDD",
        ["MutedBrush"] = "#796363",
        ["SoftBrush"] = "#E9D3C9",
        ["SideTextBrush"] = "#6C5152",
        ["SideHoverBrush"] = "#F4DDD4",
        ["SuccessSoftBrush"] = "#E5EED9",
        ["DangerSoftBrush"] = "#F8D8D1",
        ["SkySoftBrush"] = "#ECF0F7",
        ["SidebarBrush"] = "#5B3942",
        ["DarkSurfaceBrush"] = "#5B3942",
        ["ShadowBrush"] = "#7C4554",
        ["ScrollThumbBrush"] = "#CDB4A9",
        ["SurfaceAltBrush"] = "#FAF7EE",
        ["SurfaceWarmBrush"] = "#FCF7EC",
        ["SurfaceWarm2Brush"] = "#F6EEE5",
        ["SurfaceBlueBrush"] = "#F2F2F7",
        ["LavenderSoftBrush"] = "#F6EEF6",
        ["LavenderSoft2Brush"] = "#FCEBE8",
        ["LavenderSoft3Brush"] = "#F2EBE7",
        ["WarningSoftBrush"] = "#FFF1D8",
        ["WarningBorderBrush"] = "#E2C49A",
        ["WarningTextBrush"] = "#7A4A00",
        ["WarningText2Brush"] = "#8A5A2B",
        ["LavenderBorderBrush"] = "#DFC9CF",
        ["NoteBrush"] = "#F7FBF6EE",
        ["Note2Brush"] = "#F4F7EEE5",
        ["SoftBorderBrush"] = "#E1CEC3",
        ["PurpleTextBrush"] = "#7D557A",
        ["PurpleText2Brush"] = "#8B5F82",
        ["PurpleText3Brush"] = "#966A8A",
        ["PurpleDeepBrush"] = "#573A52",
        ["PurpleMutedBrush"] = "#8F7B75",
        ["BlueTextBrush"] = "#4A637F",
        ["BlueDeepBrush"] = "#354D66",
        ["BlueTealBrush"] = "#3D7275",
    };

    public static void Apply(string? theme)
    {
        string normalized = Normalize(theme);
        Current = normalized;
        IsNight = normalized == "night";
        IsMario = normalized == "mario";
        IsGlass = normalized == "glass";
        IsBlue = normalized == "blue";
        IsBubu = normalized == "bubu";
        IsLatte = normalized == "latte";
        IsMatcha = normalized == "matcha";
        IsLavender = normalized == "lavender";
        IsOcean = normalized == "ocean";
        IsKawaii = normalized == "kawaii";
        IsJelly = normalized == "jelly";
        IsSwitch = normalized == "switch";
        IsGhibli = normalized == "ghibli";
        IsDoodle = normalized == "doodle";
        IsJapanese = normalized == "japanese";
        IsSurreal = normalized == "surreal";
        IsSunrise = normalized == "sunrise";
        IsSunset = normalized == "sunset";
        if (Application.Current == null) return;

        foreach ((string key, (string day, string night)) in Palette)
        {
            if (IsSunrise && TrySunriseBrush(key, out Brush sunriseBrush))
            {
                Application.Current.Resources[key] = sunriseBrush;
                continue;
            }

            if (IsSunset && TrySunsetBrush(key, out Brush sunsetBrush))
            {
                Application.Current.Resources[key] = sunsetBrush;
                continue;
            }

            if (IsJelly && TryJellyBrush(key, out Brush jellyBrush))
            {
                Application.Current.Resources[key] = jellyBrush;
                continue;
            }

            if (IsGlass && TryGlassBrush(key, out Brush glassBrush))
            {
                Application.Current.Resources[key] = glassBrush;
                continue;
            }

            if (IsBlue && TryBlueBrush(key, out Brush blueBrush))
            {
                Application.Current.Resources[key] = blueBrush;
                continue;
            }

            if (IsBubu && TryBubuBrush(key, out Brush bubuBrush))
            {
                Application.Current.Resources[key] = bubuBrush;
                continue;
            }

            if (IsSurreal && TrySurrealBrush(key, out Brush surrealBrush))
            {
                Application.Current.Resources[key] = surrealBrush;
                continue;
            }

            // 资源里的刷子是冻结的（BAML 默认 Freeze），只能换一个新实例；
            // XAML 里已经全部改成 DynamicResource，换完会自己重取。
            string hex = IsNight
                ? night
                : IsMario
                    ? MarioOverrides.GetValueOrDefault(key, day)
                    : IsSwitch
                        ? SwitchOverrides.GetValueOrDefault(key, day)
                        : IsGlass
                            ? GlassOverrides.GetValueOrDefault(key, day)
                        : IsBlue
                            ? BlueOverrides.GetValueOrDefault(key, day)
                            : IsBubu
                                ? BubuOverrides.GetValueOrDefault(key, day)
                                : IsLatte
                                    ? LatteOverrides.GetValueOrDefault(key, day)
                                    : IsMatcha
                                        ? MatchaOverrides.GetValueOrDefault(key, day)
                                        : IsLavender
                                            ? LavenderOverrides.GetValueOrDefault(key, day)
                                            : IsOcean
                                                ? OceanOverrides.GetValueOrDefault(key, day)
                                                : IsKawaii
                                                    ? KawaiiOverrides.GetValueOrDefault(key, day)
                                                    : IsJelly
                                                        ? JellyOverrides.GetValueOrDefault(key, day)
                                                        : IsGhibli
                                                            ? GhibliOverrides.GetValueOrDefault(key, day)
                                                        : IsDoodle
                                                            ? DoodleOverrides.GetValueOrDefault(key, day)
                                                            : IsJapanese
                                                                ? JapaneseOverrides.GetValueOrDefault(key, day)
                                                                : IsSurreal
                                                                    ? SurrealOverrides.GetValueOrDefault(key, day)
                                                                    : IsSunrise
                                                                        ? SunriseOverrides.GetValueOrDefault(key, day)
                                                                        : IsSunset
                                                                            ? SunsetOverrides.GetValueOrDefault(key, day)
                                                                            : day;
            Application.Current.Resources[key] = new SolidColorBrush(Parse(hex));
        }

        Application.Current.Resources["CardShadowEffect"] = IsGlass
            ? MakeSoftShadow()
            : IsBlue
                ? MakeBlueShadow()
                : IsBubu
                    ? MakeBubuShadow()
                    : IsLatte
                        ? MakeTintedShadow("#8B5E3C", 0.10)
                        : IsMatcha
                            ? MakeTintedShadow("#4F6B3A", 0.10)
                            : IsLavender
                                ? MakeTintedShadow("#5A3E6B", 0.10)
                                : IsOcean
                                    ? MakeTintedShadow("#2F5350", 0.10)
                                    : IsKawaii
                                        ? MakeTintedShadow("#B97888", 0.09)
                                        : IsJelly
                                            ? MakeInvisibleShadow()
                                            : IsSwitch
                                                ? MakeInvisibleShadow()
                                            : IsGhibli
                                                ? MakeTintedShadow("#657A53", 0.09)
                                            : IsDoodle
                                                ? MakeTintedShadow("#806B4F", 0.08)
                                                : IsJapanese
                                                    ? MakeTintedShadow("#6F7068", 0.07)
                                                    : IsSurreal
                                                        ? MakeSurrealShadow()
                                                        : IsSunrise
                                                            ? MakeTintedShadow("#B07A4E", 0.12)
                                                            : IsSunset
                                                                ? MakeTintedShadow("#8A4E63", 0.13)
                                                                : MakeInvisibleShadow();

        ApplyPaintedTransparency();
        ApplyShapeResources();
        ApplyHeaderInk();
    }

    /// <summary>日落油画顶部是深暮色，页头文字要切到奶油白；日出仍是浅晨雾，用回深墨。</summary>
    private static void ApplyHeaderInk()
    {
        if (Application.Current == null) return;

        Application.Current.Resources["HeaderInkBrush"] = IsSunset
            ? new SolidColorBrush(Parse("#FFF6EA"))
            : Application.Current.Resources["InkBrush"];
        Application.Current.Resources["HeaderMutedBrush"] = IsSunset
            ? new SolidColorBrush(Parse("#FFE8DA"))
            : Application.Current.Resources["MutedBrush"];
    }

    /// <summary>油画主题里真正需要透出画的表面；文字和描边色不参与缩放，避免把字也调淡。</summary>
    private static readonly string[] PaintedSurfaceKeys =
    {
        "ShellBrush", "PaperBrush", "CardBrush", "BrightCardBrush", "CanvasBrush",
        "WarmWhiteBrush", "NoteBrush", "Note2Brush", "SurfaceAltBrush", "SurfaceWarmBrush",
        "SurfaceWarm2Brush", "SurfaceBlueBrush", "SoftBrush", "SideHoverBrush",
        "NavSelectedBrush", "SegmentSelectedBrush", "SuccessSoftBrush", "DangerSoftBrush",
        "SkySoftBrush", "WarningSoftBrush", "LavenderSoftBrush", "LavenderSoft2Brush",
        "LavenderSoft3Brush", "ScrollThumbBrush"
    };

    /// <summary>强调色同时被用作文字色，所以只把它们的“填充版”半透明化。</summary>
    private static readonly string[] AccentKeys =
    {
        "LimeBrush", "CoralBrush", "SkyBrush", "YellowBrush", "PurpleBrush"
    };

    private static void ApplyPaintedTransparency()
    {
        if (Application.Current == null) return;

        if (IsPainted)
        {
            foreach (string key in PaintedSurfaceKeys)
            {
                if (Application.Current.Resources[key] is Brush brush)
                    Application.Current.Resources[key] = ScaleBrush(brush, PaintedPanelOpacity);
            }

            // 主题原来的偏移实色底影会加重“块状盖画”，油画主题只留 DropShadowEffect。
            Application.Current.Resources["ShadowBrush"] = Brushes.Transparent;
        }

        double accentOpacity = IsPainted ? PaintedAccentOpacity : 1.0;
        foreach (string key in AccentKeys)
        {
            if (Application.Current.Resources[key] is not Brush brush) continue;
            string fillKey = key.Replace("Brush", "FillBrush");
            Application.Current.Resources[fillKey] = ScaleBrush(brush, accentOpacity);
        }
    }

    /// <summary>水感拟态用更大的圆角，像一块水凝胶；其他主题保持原来的纸卡 / 按钮轮廓。</summary>
    private static void ApplyShapeResources()
    {
        if (Application.Current == null) return;

        Application.Current.Resources["CardCornerRadius"] = new CornerRadius(IsJelly ? 28 : IsSwitch ? 12 : 16);
        Application.Current.Resources["CardFlatCornerRadius"] = new CornerRadius(IsJelly ? 24 : IsSwitch ? 10 : 14);
        Application.Current.Resources["ButtonCornerRadius"] = new CornerRadius(IsJelly ? 18 : IsSwitch ? 22 : 6);
        Application.Current.Resources["TagCornerRadius"] = new CornerRadius(IsJelly ? 12 : IsSwitch ? 8 : 4);
        Application.Current.Resources["SurfaceSheenBrush"] = IsJelly ? MakeWaterSheen() : Brushes.Transparent;
    }

    /// <summary>卡片和按钮上的一层水光：顶部亮、中部透明、底部沉一点青，做出凝胶厚度。</summary>
    private static LinearGradientBrush MakeWaterSheen()
    {
        LinearGradientBrush brush = new()
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1)
        };
        brush.GradientStops.Add(new GradientStop(Parse("#66FFFFFF"), 0));
        brush.GradientStops.Add(new GradientStop(Parse("#1AFFFFFF"), 0.20));
        brush.GradientStops.Add(new GradientStop(Parse("#00FFFFFF"), 0.55));
        brush.GradientStops.Add(new GradientStop(Parse("#0AFFFFFF"), 0.84));
        brush.GradientStops.Add(new GradientStop(Parse("#2B1F6B70"), 1));
        brush.Freeze();
        return brush;
    }

    private static Brush ScaleBrush(Brush source, double opacity)
    {
        Brush clone = source.Clone();
        clone.Opacity = Math.Clamp(clone.Opacity * opacity, 0.0, 1.0);
        clone.Freeze();
        return clone;
    }

    /// <summary>
    /// 水感拟态的纸面和按钮不是一块平色：上面是一层乳白水光，下面沉一点青色，
    /// 像一块透明水凝胶；颜色都带 alpha，水景能从卡片下面透上来。
    /// </summary>
    private static bool TryJellyBrush(string key, out Brush brush)
    {
        brush = key switch
        {
            "ShellBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#F8FFFD", "#E6F8F4", "#D9F1F1"),
            "PaperBrush" => MakeVerticalGlass("#4DD8F4F0", "#29B8E4DE"),
            "CardBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#38CFEFEA", "#24BDE4DE", "#12A9D5CF"),
            "BrightCardBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#52DFF7F3", "#38CDEEE8", "#24B8DDD7"),
            "CanvasBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#52D3F1ED", "#38C0E8E3", "#26ADE0D9"),
            "WarmWhiteBrush" => MakeGradient(new Point(0, 0), new Point(0, 1), "#80D8F2ED", "#5CC4E9E4", "#47B4E2DC"),
            "LimeBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#D9CFEDE0", "#BFCDE8E0", "#A6C7E2D8"),
            "NoteBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#80E7FAF7", "#59D7F2EE", "#40C6E7E2"),
            "Note2Brush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#73E2F8F4", "#4DD0EEE9", "#33BEE3DD"),
            "SurfaceAltBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#52E6F8F5", "#3DD4EEE9", "#2EC2E5DF"),
            "SurfaceWarmBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#52E4F7F2", "#3DD2EDE8", "#2EC0E2DC"),
            "SurfaceWarm2Brush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#47DFF5F0", "#33CDEBE5", "#26BBDED8"),
            "SurfaceBlueBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#52E3F6F5", "#3DD1EDEC", "#2EBFE0DF"),
            "SoftBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#66CBE8E3", "#4DB8DED8", "#38A5D0CA"),
            "SideHoverBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#99D7F2ED", "#73C4E9E3", "#5CB2DFD8"),
            "NavSelectedBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#99BCE6DE", "#80AEDCD3", "#66A2D4CB"),
            "SegmentSelectedBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#99B8E9DF", "#80A8DCD2", "#669ED2C8"),
            "CardEdgeBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#FFFFFFFF", "#E6FFFFFF", "#99559E9B"),
            "SuccessSoftBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#BFDFF7E8", "#B3D7F2E1", "#A6CFEDD9"),
            "DangerSoftBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#BFFFE4DE", "#B3FADAD2", "#A6F5D0C7"),
            "SkySoftBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#BFEAF4FA", "#B3E2EFF6", "#A6DAE9F1"),
            "WarningSoftBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#BFFFF3D9", "#B3FAEDD0", "#A6F5E5C4"),
            "LavenderSoftBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#BFF2ECFA", "#B3E9E4F3", "#A6DFDCEC"),
            "LavenderSoft2Brush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#BFFFF0F3", "#B3F7E8EC", "#A6F0DFE4"),
            "LavenderSoft3Brush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#BFEDF4F6", "#B3E5EDF1", "#A6DCE5E9"),
            _ => null!
        };
        return brush != null;
    }

    /// <summary>
    /// 日出主题的纸面不是一块实色，而是带一点晨雾的奶油渐变；
    /// 基础色保持不透明，实际透明度由设置页的“面板 / 按钮”滑杆统一缩放。
    /// </summary>
    private static bool TrySunriseBrush(string key, out Brush brush)
    {
        brush = key switch
        {
            "ShellBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#FBF3E4", "#FDF7ED", "#F2E9DE"),
            "PaperBrush" => MakeVerticalGlass("#FFF9F0", "#FFF2E2"),
            "CardBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#FFFDF9", "#FFF8EE", "#FFF1E2"),
            "BrightCardBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#FFFFFB", "#FFFBF1", "#FFF5E8"),
            "CanvasBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#F9F2E2", "#F5EDDD", "#F4EBDD"),
            "WarmWhiteBrush" => MakeVerticalGlass("#FBF3E4", "#F7EDDD"),
            "NoteBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#FFFBF5", "#FFF6E9", "#FFF2E2"),
            "Note2Brush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#FFF8EE", "#FFF1E4", "#FFEEE0"),
            _ => null!
        };
        return brush != null;
    }

    /// <summary>
    /// 日落主题的纸卡偏奶油；基础色不透明，透明度同样交给设置页滑杆统一缩放，
    /// 侧栏和页面边缘仍能透出湖面的暖光。
    /// </summary>
    private static bool TrySunsetBrush(string key, out Brush brush)
    {
        brush = key switch
        {
            "ShellBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#F8E7DA", "#FBEEE3", "#F2DED5"),
            "PaperBrush" => MakeVerticalGlass("#FFEFE1", "#FFE8D8"),
            "CardBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#FFF8EF", "#FFF4E8", "#FFEFE0"),
            "BrightCardBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#FFFBF3", "#FFF7EB", "#FFF1E3"),
            "CanvasBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#F4E8DC", "#F1E3D5", "#F2DDD1"),
            "WarmWhiteBrush" => MakeVerticalGlass("#F9EBDD", "#F6E2D5"),
            "NoteBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#FFF9F2", "#FFF3E7", "#FFEDE0"),
            "Note2Brush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#FFF1E7", "#FFEBDD", "#FFE7D8"),
            _ => null!
        };
        return brush != null;
    }

    /// <summary>
    /// 毛玻璃卡片不是一整块纯白，而是左上角接近乳白、右下角透出一点冷蓝的渐变，
    /// 边框也带左上高光、右下淡出，模仿 iOS 玻璃边缘被光擦过的感觉。
    /// </summary>
    private static bool TryGlassBrush(string key, out Brush brush)
    {
        brush = key switch
        {
            "CardBrush" => MakeDiagonalGlass("#F4FFFFFF", "#E2FFFFFF", "#C7F0F6FF"),
            "BrightCardBrush" => MakeDiagonalGlass("#F8FFFFFF", "#F0FFFFFF", "#E2F7FAFF"),
            "CanvasBrush" => MakeDiagonalGlass("#E8FFFFFF", "#DCFFFFFF", "#C2FFFFFF"),
            "WarmWhiteBrush" => MakeVerticalGlass("#E8FFFFFF", "#C2EDF5FB"),
            "CardEdgeBrush" => MakeDiagonalGlass("#FFFFFFFF", "#B3FFFFFF", "#33FFFFFF"),
            _ => null!
        };
        return brush != null;
    }

    /// <summary>
    /// 蓝白竞技的卡片和底色不是死白：从乳白过渡到很浅的雾蓝，
    /// 像赛事面板里被冷光照过一遍的纸面；边框仍是浅蓝灰，不用纯白描边。
    /// </summary>
    private static bool TryBlueBrush(string key, out Brush brush)
    {
        brush = key switch
        {
            "CardBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#FFFFFFFF", "#FBFDFF", "#EEF5FF"),
            "BrightCardBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#FFFFFFFF", "#FCFEFF", "#F4F9FF"),
            "CanvasBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#F8FBFF", "#F2F7FF", "#EAF2FF"),
            "WarmWhiteBrush" => MakeVerticalGlass("#F8FBFF", "#F1F7FF"),
            _ => null!
        };
        return brush != null;
    }

    /// <summary>
    /// 一二布布是奶油白、草莓粉、奶咖棕的软糖贴纸风；
    /// 纸面和卡片都从奶白过渡到很浅的粉，不压成死白。
    /// </summary>
    private static bool TryBubuBrush(string key, out Brush brush)
    {
        brush = key switch
        {
            "ShellBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#FFF9F5", "#FFF4F2", "#FFF7FB"),
            "PaperBrush" => MakeVerticalGlass("#FFF9F5", "#FFF5F0"),
            "CardBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#FFFFFFFF", "#FFFDFB", "#FFF4F7"),
            "BrightCardBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#FFFFFFFF", "#FFFDFC", "#FFF7F1"),
            "CanvasBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#FFF7F3", "#FFF2EE", "#F8F2FA"),
            "WarmWhiteBrush" => MakeVerticalGlass("#FFF9F5", "#FFF3EF"),
            _ => null!
        };
        return brush != null;
    }

    /// <summary>
    /// 超现实的纸面不是纯色：奶油白里透一点玫瑰粉，像颜色在纸上慢慢化开。
    /// </summary>
    private static bool TrySurrealBrush(string key, out Brush brush)
    {
        brush = key switch
        {
            "LimeBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#1A1A3E", "#332A55", "#1A1A3E"),
            "ShellBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#F0ECE4", "#F4E9E3", "#EFE1E5"),
            "PaperBrush" => MakeVerticalGlass("#F0ECE4", "#F2E8E2"),
            "CardBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#FFFDF8", "#FBF4EC", "#F8EDEA"),
            "BrightCardBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#FFFDF8", "#FDF8F1", "#FAF0EC"),
            "CanvasBrush" => MakeGradient(new Point(0, 0), new Point(1, 1), "#EDE5E8", "#F2E9E4", "#F0ECE4"),
            "WarmWhiteBrush" => MakeVerticalGlass("#F8F2EA", "#F3E8E4"),
            _ => null!
        };
        return brush != null;
    }

    private static LinearGradientBrush MakeDiagonalGlass(string from, string middle, string to) =>
        MakeGradient(new Point(0, 0), new Point(1, 1), from, middle, to);

    private static LinearGradientBrush MakeVerticalGlass(string from, string to) =>
        MakeGradient(new Point(0, 0), new Point(0, 1), from, from, to);

    private static LinearGradientBrush MakeGradient(Point start, Point end, string from, string middle, string to)
    {
        LinearGradientBrush brush = new()
        {
            StartPoint = start,
            EndPoint = end
        };
        brush.GradientStops.Add(new GradientStop(Parse(from), 0));
        brush.GradientStops.Add(new GradientStop(Parse(middle), 0.5));
        brush.GradientStops.Add(new GradientStop(Parse(to), 1));
        brush.Freeze();
        return brush;
    }

    private static DropShadowEffect MakeSoftShadow()
    {
        DropShadowEffect effect = new()
        {
            Color = Parse("#20324A"),
            BlurRadius = 26,
            ShadowDepth = 7,
            Direction = 270,
            Opacity = 0.18
        };
        effect.Freeze();
        return effect;
    }

    /// <summary>水感拟态的投影：像水凝胶落在水面上，只有一层偏青的大范围柔影。</summary>
    private static DropShadowEffect MakeJellyShadow()
    {
        DropShadowEffect effect = new()
        {
            Color = Parse("#2E7A82"),
            BlurRadius = 46,
            ShadowDepth = 14,
            Direction = 270,
            Opacity = 0.18
        };
        effect.Freeze();
        return effect;
    }

    private static DropShadowEffect MakeInvisibleShadow()
    {
        DropShadowEffect effect = new() { Opacity = 0, BlurRadius = 0, ShadowDepth = 0 };
        effect.Freeze();
        return effect;
    }

    private static DropShadowEffect MakeBlueShadow()
    {
        DropShadowEffect effect = new()
        {
            Color = Parse("#244C8C"),
            BlurRadius = 24,
            ShadowDepth = 5,
            Direction = 270,
            Opacity = 0.13
        };
        effect.Freeze();
        return effect;
    }

    private static DropShadowEffect MakeBubuShadow()
    {
        DropShadowEffect effect = new()
        {
            Color = Parse("#9A6B5F"),
            BlurRadius = 26,
            ShadowDepth = 6,
            Direction = 270,
            Opacity = 0.12
        };
        effect.Freeze();
        return effect;
    }

    private static DropShadowEffect MakeSurrealShadow()
    {
        DropShadowEffect effect = new()
        {
            Color = Parse("#C38D94"),
            BlurRadius = 34,
            ShadowDepth = 7,
            Direction = 270,
            Opacity = 0.18
        };
        effect.Freeze();
        return effect;
    }

    private static DropShadowEffect MakeTintedShadow(string color, double opacity)
    {
        DropShadowEffect effect = new()
        {
            Color = Parse(color),
            BlurRadius = 26,
            ShadowDepth = 6,
            Direction = 270,
            Opacity = opacity
        };
        effect.Freeze();
        return effect;
    }

    public static void Toggle()
    {
        string next = Current switch
        {
            "day" => "night",
            "night" => "mario",
            "mario" => "switch",
            "switch" => "glass",
            "glass" => "blue",
            "blue" => "bubu",
            "bubu" => "latte",
            "latte" => "matcha",
            "matcha" => "lavender",
            "lavender" => "ocean",
            "ocean" => "kawaii",
            "kawaii" => "jelly",
            "jelly" => "ghibli",
            "ghibli" => "doodle",
            "doodle" => "japanese",
            "japanese" => "surreal",
            "surreal" => "sunrise",
            "sunrise" => "sunset",
            "sunset" => "day",
            _ => "day"
        };
        UserSettings.Current.Theme = next;
        UserSettings.Current.Save();
        Apply(next);
    }

    private static Color Parse(string hex) =>
        (Color)ColorConverter.ConvertFromString(hex);
}
