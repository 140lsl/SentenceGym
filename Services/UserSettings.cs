using System.IO;
using System.Text.Json;
using System.Windows.Input;

namespace SentenceGym;

/// <summary>
/// 用户可调设置：错误几次自动给答案、答题页展示密度、快捷键绑定。
/// 单独存 settings.json，不和 state.json 混在一起——学习记录坏掉可以恢复，
/// 但键位这种一次性配置不该跟着快照回滚。
/// </summary>
public sealed class UserSettings
{
    /// <summary>连错几次后自动翻到答案页。0 表示永不自动翻（只能自己按答案键）。</summary>
    public int RevealAfterErrors { get; set; } = 3;

    /// <summary>答题页是否直接给音标。关掉就是纯靠中文释义和句子语境回想。</summary>
    public bool ShowPhoneticHint { get; set; } = true;

    /// <summary>词题是否把整句语境放在题目上方（句学词的核心，默认开）。</summary>
    public bool ShowSentenceContext { get; set; } = true;

    /// <summary>进入新题是否自动朗读。</summary>
    public bool AutoSpeak { get; set; } = true;

    /// <summary>主题："day" 日间 / "night" 夜间 / "mario" 马里奥 / "switch" Switch 掌机 / "glass" 毛玻璃 / "blue" 蓝白竞技 / "bubu" 一二布布 / "latte" 拿铁 / "matcha" 抹茶 / "lavender" 香芋 / "ocean" 海盐 / "kawaii" 奶油 / "jelly" 水感拟态 / "ghibli" 吉卜力 / "doodle" 手绘 / "japanese" 日系 / "sunrise" 日出油画 / "sunset" 日落油画 / "surreal" 超现实。</summary>
    public string Theme { get; set; } = "day";

    /// <summary>油画主题的背景画不透明度（20–100，默认 100 表示画完整展示）。</summary>
    public int PaintingBackgroundOpacity { get; set; } = 100;

    /// <summary>油画主题的纸面 / 卡片不透明度（35–100，默认 58）。</summary>
    public int PaintedPanelOpacity { get; set; } = 58;

    /// <summary>按钮点击音效。</summary>
    public bool ClickSound { get; set; } = true;

    /// <summary>朗读音量档位：soft / standard / loud / max；词卡、例句、听写共用。</summary>
    public string SpeechVolume { get; set; } = "loud";

    /// <summary>朗读速度：normal / slow；词卡和例句共用。</summary>
    public string SpeechRate { get; set; } = "normal";

    /// <summary>背单词词卡默认进入专注模式（只留词、音标、释义和词形）。</summary>
    public bool WordFocusMode { get; set; }

    /// <summary>课程入口的过词流程。与旧版 SkipLessonIntro 分开，升级时自动迁移。</summary>
    /// <remarks>
    /// smart = 没学过的词先看词卡，全学过就直接练；
    /// cards = 不管学没学过，每次都先过一遍词卡；
    /// viewThenPractice = 先过词卡，最后一张点「看完就练」直接进练习；
    /// practice = 完全跳过词卡。
    /// </remarks>
    public string LessonFlowMode { get; set; } = "";

    /// <summary>旧版开关：只保留用于从旧 settings.json 迁移到 LessonFlowMode。</summary>
    public bool SkipLessonIntro { get; set; }

    /// <summary>默认题型：translate / dictation / chunk / cloze / reading。</summary>
    public string DefaultPracticeKind { get; set; } = "translate";

    /// <summary>默认难度：auto / easy / normal / hard。</summary>
    public string DefaultDifficulty { get; set; } = "auto";

    /// <summary>动作 id → 键位串，如 "Ctrl+OemQuotes"。</summary>
    public Dictionary<string, string> Keys { get; set; } = DefaultKeys();

    // ---------------------------------------------------------------- 动作目录

    /// <summary>可绑定的动作。顺序就是设置页的显示顺序。</summary>
    public static readonly (string Id, string Label, string Note)[] Actions =
    {
        ("speak",       "朗读当前题",   "听到标准读音"),
        ("slowSpeak",   "逐词慢读",     "一个词一个词读"),
        ("showAnswer",  "显示答案",     "放弃这题，看答案页"),
        ("retry",       "重答这题",     "答案页回到输入"),
        ("submit",      "提交",         "输入页提交答案"),
        ("next",        "下一题",       "跳过当前题"),
        ("prev",        "上一题",       "回到前一题"),
        ("master",      "标记掌握",     "直接判熟，排 30 天后"),
        ("newWord",     "标记生词",     "回炉，今天再来"),
        ("outline",     "课程目录",     "弹出本课目录"),
        ("aiTutor",     "AI 老师",      "就当前句提问"),
        ("summaryReview", "结算 · 复习错题", "只重练本组错题"),
        ("summaryRetry",  "结算 · 重刷本课", "把这一组从头再来"),
        ("summaryNext",   "结算 · 再来一组", "结算页开始下一组")
    };

    private static Dictionary<string, string> DefaultKeys() => new()
    {
        ["speak"] = "Ctrl+OemQuotes",
        ["slowSpeak"] = "Ctrl+Shift+OemQuotes",
        ["showAnswer"] = "Ctrl+OemSemicolon",
        ["retry"] = "Ctrl+R",
        ["submit"] = "Enter",
        ["next"] = "Shift+Right",
        ["prev"] = "Shift+Left",
        ["master"] = "Ctrl+M",
        ["newWord"] = "Ctrl+N",
        ["outline"] = "Ctrl+O",
        ["aiTutor"] = "Ctrl+I",
        ["summaryReview"] = "M",
        ["summaryRetry"] = "Ctrl+R",
        ["summaryNext"] = "Enter"
    };

    // ---------------------------------------------------------------- 存取

    private static string FilePath =>
        Path.Combine(Path.GetDirectoryName(DataStore.DataFilePath) ?? ".", "settings.json");

    public static UserSettings Current { get; private set; } = LoadOrDefault();

    private static UserSettings LoadOrDefault()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var loaded = JsonSerializer.Deserialize<UserSettings>(File.ReadAllText(FilePath));
                if (loaded != null)
                {
                    loaded.EnsureComplete();
                    return loaded;
                }
            }
        }
        catch { /* 配置文件坏了就用默认值，不阻塞启动 */ }
        var fresh = new UserSettings();
        fresh.EnsureComplete();
        return fresh;
    }

    /// <summary>旧版设置缺项时补默认键，避免升级后某个动作忽然没键位。</summary>
    private void EnsureComplete()
    {
        var defaults = DefaultKeys();
        foreach (var pair in defaults)
            if (!Keys.ContainsKey(pair.Key) || string.IsNullOrWhiteSpace(Keys[pair.Key]))
                Keys[pair.Key] = pair.Value;
        RevealAfterErrors = Math.Clamp(RevealAfterErrors, 0, 9);
        if (DefaultPracticeKind is not ("translate" or "dictation" or "chunk" or "cloze" or "reading"))
            DefaultPracticeKind = "translate";
        if (DefaultDifficulty is not ("auto" or "easy" or "normal" or "hard"))
            DefaultDifficulty = "auto";
        if (Theme is not ("day" or "night" or "mario" or "switch" or "glass" or "blue" or "bubu"
            or "latte" or "matcha" or "lavender" or "ocean"
            or "kawaii" or "jelly" or "ghibli" or "doodle" or "japanese" or "surreal"
            or "sunrise" or "sunset")) Theme = "day";
        PaintingBackgroundOpacity = Math.Clamp(PaintingBackgroundOpacity, 20, 100);
        PaintedPanelOpacity = Math.Clamp(PaintedPanelOpacity, 35, 100);
        if (SpeechVolume is not ("soft" or "standard" or "loud" or "max"))
            SpeechVolume = "loud";
        if (SpeechRate is not ("normal" or "slow"))
            SpeechRate = "normal";
        if (LessonFlowMode is not ("smart" or "cards" or "viewThenPractice" or "practice"))
            LessonFlowMode = SkipLessonIntro ? "practice" : "viewThenPractice";
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath) ?? ".");
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* 写不进去也不该中断练习 */ }
    }

    // ---------------------------------------------------------------- 键位

    /// <summary>解析后的组合键。</summary>
    public readonly record struct Chord(Key Key, ModifierKeys Modifiers)
    {
        public bool IsEmpty => Key == Key.None;
    }

    public static bool TryParse(string? text, out Chord chord)
    {
        chord = default;
        if (string.IsNullOrWhiteSpace(text)) return false;

        ModifierKeys mods = ModifierKeys.None;
        string keyPart = "";
        foreach (string raw in text.Split('+'))
        {
            string part = raw.Trim();
            if (part.Length == 0) continue;
            switch (part.ToLowerInvariant())
            {
                case "ctrl": case "control": mods |= ModifierKeys.Control; break;
                case "shift": mods |= ModifierKeys.Shift; break;
                case "alt": mods |= ModifierKeys.Alt; break;
                case "win": mods |= ModifierKeys.Windows; break;
                default: keyPart = part; break;
            }
        }
        if (keyPart.Length == 0) return false;
        if (!Enum.TryParse(keyPart, ignoreCase: true, out Key key) || key == Key.None) return false;
        chord = new Chord(key, mods);
        return true;
    }

    /// <summary>按动作 id 取当前组合键。</summary>
    public Chord ChordFor(string action) =>
        Keys.TryGetValue(action, out string? text) && TryParse(text, out Chord chord) ? chord : default;

    /// <summary>把键位写成给人看的样子：Ctrl + '、Shift + →、Enter。</summary>
    public string DisplayFor(string action) =>
        Keys.TryGetValue(action, out string? text) ? Describe(text) : "";

    public static string Describe(string? text)
    {
        if (!TryParse(text, out Chord chord)) return text ?? "";
        var parts = new List<string>();
        if (chord.Modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (chord.Modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (chord.Modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (chord.Modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(KeyName(chord.Key));
        return string.Join(" + ", parts);
    }

    private static string KeyName(Key key) => key switch
    {
        Key.OemQuotes => "'",
        Key.OemSemicolon => ";",
        Key.OemComma => ",",
        Key.OemPeriod => ".",
        Key.OemOpenBrackets => "[",
        Key.OemCloseBrackets => "]",
        Key.OemMinus => "-",
        Key.OemPlus => "=",
        Key.OemQuestion => "/",
        Key.OemTilde => "`",
        Key.Left => "←",
        Key.Right => "→",
        Key.Up => "↑",
        Key.Down => "↓",
        Key.Space => "空格",
        Key.Enter => "Enter",
        Key.Escape => "Esc",
        Key.Back => "退格",
        Key.Tab => "Tab",
        Key.D0 => "0", Key.D1 => "1", Key.D2 => "2", Key.D3 => "3", Key.D4 => "4",
        Key.D5 => "5", Key.D6 => "6", Key.D7 => "7", Key.D8 => "8", Key.D9 => "9",
        Key.NumPad0 => "小键盘 0", Key.NumPad1 => "小键盘 1", Key.NumPad2 => "小键盘 2",
        Key.NumPad3 => "小键盘 3", Key.NumPad4 => "小键盘 4", Key.NumPad5 => "小键盘 5",
        Key.NumPad6 => "小键盘 6", Key.NumPad7 => "小键盘 7", Key.NumPad8 => "小键盘 8",
        Key.NumPad9 => "小键盘 9",
        _ => key.ToString()
    };

    /// <summary>把一次按键事件转成键位串，用于设置页「按下要绑的键」。</summary>
    public static string? Capture(Key key, ModifierKeys mods)
    {
        // 单按修饰键不算，等真正的主键
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift
            or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin or Key.System or Key.None)
            return null;

        var parts = new List<string>();
        if (mods.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (mods.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (mods.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (mods.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(key.ToString());
        return string.Join("+", parts);
    }

    /// <summary>恢复默认键位。</summary>
    public void ResetKeys()
    {
        Keys = DefaultKeys();
        Save();
    }
}
