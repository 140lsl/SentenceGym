using System.Diagnostics;
using System.IO;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using SentenceGym.Services;

namespace SentenceGym.Views;

/// <summary>
/// 设置页：连错几次给答案、答题页展示密度、以及全部快捷键的自定义。
/// 所有改动立即写盘，不需要「保存」按钮——练习时改键位不该先想保存。
/// </summary>
public sealed partial class SettingsView : UserControl
{
    private readonly MainWindow _shell;
    private readonly List<(string Action, Button Button)> _keyButtons = new();
    private string? _capturing;
    private bool _ready;
    private bool _paintingSync;

    public SettingsView(MainWindow shell)
    {
        InitializeComponent();
        _shell = shell;

        UserSettings settings = UserSettings.Current;
        SpeechService.ConfigureVolume(settings.SpeechVolume);
        SpeechService.ConfigureRate(settings.SpeechRate);
        ChkSentence.IsChecked = settings.ShowSentenceContext;
        ChkPhonetic.IsChecked = settings.ShowPhoneticHint;
        ChkAutoSpeak.IsChecked = settings.AutoSpeak;
        ChkClickSound.IsChecked = settings.ClickSound;
        ClickSound.Enabled = settings.ClickSound;

        _ready = true;
        RenderTheme();
        RenderLearning();
        RenderGoal();
        RenderReveal();
        RenderKeys();
        RenderDataLocation();
        FooterText.Text = $"设置文件：{Path.Combine(Path.GetDirectoryName(DataStore.DataFilePath) ?? "", "settings.json")}";
    }

    // ---------------------------------------------------------------- 数据位置

    private void RenderDataLocation()
    {
        DataModeText.Text = AppPaths.IsPortableByFlag
            ? "便携模式 · 数据跟着程序文件夹走"
            : AppPaths.IsPortable
                ? "自定义数据目录 · 由 SENTENCEGYM_DATA_DIR 指定"
                : "本机模式 · 数据保存在当前 Windows 用户目录";

        DataPathText.Text = AppPaths.DataRoot;
        DataHint.Text = AppPaths.IsPortable
            ? "换电脑时，连同 data 文件夹一起复制。"
            : "换电脑不会自动跟随；把 portable.flag 放到程序旁边可切换为便携模式。";
    }

    private void OpenDataFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataRoot);
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{AppPaths.DataRoot}\"",
                UseShellExecute = true
            });
            DataHint.Text = "已打开数据文件夹。";
        }
        catch (Exception ex)
        {
            DataHint.Text = $"打开失败：{ex.Message}";
        }
    }

    private void CopyDataPath_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(AppPaths.DataRoot);
            DataHint.Text = "数据路径已复制到剪贴板。";
        }
        catch (Exception ex)
        {
            DataHint.Text = $"复制失败：{ex.Message}";
        }
    }

    private void ExportData_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "导出句场学习数据",
            Filter = "句场学习数据 (*.zip)|*.zip",
            FileName = $"SentenceGym-学习数据-{DateTime.Now:yyyyMMdd}.zip",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            AddExtension = true,
            DefaultExt = ".zip",
            OverwritePrompt = true
        };

        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;

        try
        {
            string path = DataExportService.Export(dialog.FileName);
            DataHint.Text = $"已导出学习数据：{path}";
        }
        catch (Exception ex)
        {
            DataHint.Text = $"导出失败：{ex.Message}";
        }
    }

    private void ImportData_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "导入句场学习数据",
            Filter = "句场学习数据 (*.zip)|*.zip",
            CheckFileExists = true,
            Multiselect = false
        };

        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;

        MessageBoxResult confirm = MessageBox.Show(
            "导入会用包里的学习记录覆盖当前记录。\n\n导入前会自动把当前数据备份到 data\\backup，确认继续吗？",
            "句场 · 导入学习数据",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        try
        {
            DataImportService.Result result = DataImportService.Import(dialog.FileName);
            string backup = result.BackupDirectory == null
                ? "当前没有旧数据，未生成备份。"
                : $"旧数据已备份到：\n{result.BackupDirectory}";

            MessageBox.Show(
                $"已导入 {result.ImportedFiles} 个文件。\n{backup}\n\n程序现在会关闭，请重新打开句场，导入才会生效。",
                "句场 · 导入完成",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"导入失败：{ex.Message}\n\n如果导入过程中断，可在 data\\backup 里找到导入前的备份。",
                "句场 · 导入失败",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    // ---------------------------------------------------------------- 外观

    private void RenderTheme()
    {
        ThemePanel.Children.Clear();
        string current = ThemeService.Normalize(UserSettings.Current.Theme);

        foreach ((string theme, string label) in new[]
                 {
                     ("day", "日间 · 纸感"),
                     ("night", "夜间 · 墨面"),
                     ("mario", "马里奥 · 红帽"),
                     ("switch", "Switch · 掌机"),
                     ("glass", "毛玻璃 · iOS 风"),
                     ("blue", "蓝白 · 竞技"),
                     ("bubu", "一二布布 · 软糖"),
                     ("latte", "焦糖 · 拿铁"),
                     ("matcha", "抹茶 · 奶盖"),
                     ("lavender", "香芋 · 奶昔"),
                     ("ocean", "海盐 · 苏打"),
                     ("kawaii", "奶油 · 可爱极简"),
                     ("jelly", "水感 · 拟态"),
                     ("ghibli", "吉卜力 · 夏日"),
                     ("doodle", "手绘 · 纸片"),
                     ("japanese", "日系 · 留白"),
                     ("sunrise", "日出 · 油画"),
                     ("sunset", "日落 · 油画"),
                     ("surreal", "超现实 · 梦境")
                 })
        {
            bool active = theme == current;
            var button = new Button
            {
                Content = label,
                Style = (Style)FindResource("SmallGhostButton"),
                MinWidth = 118,
                Margin = new Thickness(0, 0, 8, 8),
                Background = active ? (Brush)FindResource("LimeFillBrush") : (Brush)FindResource("CardBrush"),
                Foreground = active ? (Brush)FindResource("OnAccentBrush") : (Brush)FindResource("InkBrush")
            };
            string target = theme;
            button.Click += (_, _) =>
            {
                UserSettings.Current.Theme = target;
                UserSettings.Current.Save();
                ThemeService.Apply(target);
                _shell.RefreshThemeChrome();
                RenderTheme();
                RenderLearning();
                RenderGoal();
                RenderReveal();
                RenderKeys();
            };
            ThemePanel.Children.Add(button);
        }

        CurrentThemeText.Text = current switch
        {
            "night" => "当前：夜间",
            "mario" => "当前：马里奥",
            "switch" => "当前：Switch · 掌机",
            "glass" => "当前：毛玻璃",
            "blue" => "当前：蓝白 · 竞技",
            "bubu" => "当前：一二布布 · 软糖",
            "latte" => "当前：焦糖 · 拿铁",
            "matcha" => "当前：抹茶 · 奶盖",
            "lavender" => "当前：香芋 · 奶昔",
            "ocean" => "当前：海盐 · 苏打",
            "kawaii" => "当前：奶油 · 可爱极简",
            "jelly" => "当前：水感 · 拟态",
            "ghibli" => "当前：吉卜力 · 夏日",
            "doodle" => "当前：手绘 · 纸片",
            "japanese" => "当前：日系 · 留白",
            "sunrise" => "当前：日出 · 油画",
            "sunset" => "当前：日落 · 油画",
            "surreal" => "当前：超现实 · 梦境",
            _ => "当前：日间"
        };
        WaterHint.Visibility = current == "jelly" ? Visibility.Visible : Visibility.Collapsed;

        BubuGallery.Visibility = ThemeService.ShowMascots ? Visibility.Visible : Visibility.Collapsed;

        _paintingSync = true;
        PaintingBackgroundSlider.Value = UserSettings.Current.PaintingBackgroundOpacity;
        PaintingPanelSlider.Value = UserSettings.Current.PaintedPanelOpacity;
        PaintingBackgroundValue.Text = $"{(int)PaintingBackgroundSlider.Value}%";
        PaintingPanelValue.Text = $"{(int)PaintingPanelSlider.Value}%";
        PaintingControls.Visibility = ThemeService.IsPainted ? Visibility.Visible : Visibility.Collapsed;
        _paintingSync = false;
    }

    private void PaintingSlider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready || _paintingSync) return;
        if (PaintingBackgroundValue == null || PaintingPanelValue == null) return;

        int background = (int)Math.Round(PaintingBackgroundSlider.Value);
        int panel = (int)Math.Round(PaintingPanelSlider.Value);
        PaintingBackgroundValue.Text = $"{background}%";
        PaintingPanelValue.Text = $"{panel}%";

        UserSettings.Current.PaintingBackgroundOpacity = background;
        UserSettings.Current.PaintedPanelOpacity = panel;
        UserSettings.Current.Save();
        _shell.RefreshThemeChrome();
    }

    private void ClickSound_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        bool on = ChkClickSound.IsChecked == true;
        UserSettings.Current.ClickSound = on;
        UserSettings.Current.Save();
        ClickSound.Enabled = on;
    }

    // ---------------------------------------------------------------- 每日目标

    private void RenderGoal()
    {
        GoalPanel.Children.Clear();
        int current = DataStore.Data.DailyGoal;
        bool isCustom = current is not (5 or 8 or 10 or 12 or 15 or 20 or 25 or 30);

        foreach (int option in new[] { 5, 8, 10, 12, 15, 20, 25, 30 })
        {
            int goal = option;
            bool active = goal == current;
            var button = new Button
            {
                Content = $"{goal} 句",
                Style = (Style)FindResource("SmallGhostButton"),
                MinWidth = 78,
                Padding = new Thickness(10, 4, 10, 4),
                Margin = new Thickness(0, 0, 8, 8),
                Background = active ? (Brush)FindResource("LimeFillBrush") : (Brush)FindResource("CardBrush"),
                Foreground = active ? (Brush)FindResource("OnAccentBrush") : (Brush)FindResource("InkBrush")
            };
            button.Click += (_, _) =>
            {
                _shell.Data.DailyGoal = goal;
                DataStore.Save();
                _shell.RefreshChrome();
                RenderGoal();
            };
            GoalPanel.Children.Add(button);
        }

        GoalPanel.Children.Add(new TextBlock
        {
            Text = $"现在：每天 {current} 句（约 {Math.Max(3, current * 0.8):0} 分钟）",
            FontSize = 12,
            Foreground = (Brush)FindResource("MutedBrush"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 0, 8)
        });

        // 自定义值不在常用档里时，输入框和应用按钮一起亮起来，表示当前走的是自定义档。
        GoalCustomBox.Text = current.ToString();
        GoalCustomBox.Background = (Brush)FindResource(isCustom ? "LimeBrush" : "CardBrush");
        GoalCustomBox.Foreground = (Brush)FindResource(isCustom ? "OnAccentBrush" : "InkBrush");
        ApplyGoalButton.Background = (Brush)FindResource(isCustom ? "LimeBrush" : "CardBrush");
        ApplyGoalButton.Foreground = (Brush)FindResource(isCustom ? "OnAccentBrush" : "InkBrush");
        GoalCustomHint.Visibility = Visibility.Collapsed;
    }

    private void ApplyGoal_Click(object sender, RoutedEventArgs e) => CommitCustomGoal();

    private void GoalCustom_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        CommitCustomGoal();
        e.Handled = true;
    }

    private void CommitCustomGoal()
    {
        string raw = GoalCustomBox.Text.Trim();
        if (!int.TryParse(raw, out int goal) || goal is < 1 or > 200)
        {
            GoalCustomHint.Text = "请输入 1–200 之间的整数。";
            GoalCustomHint.Visibility = Visibility.Visible;
            GoalCustomBox.Focus();
            GoalCustomBox.SelectAll();
            return;
        }

        GoalCustomHint.Visibility = Visibility.Collapsed;
        if (goal != DataStore.Data.DailyGoal)
        {
            _shell.Data.DailyGoal = goal;
            DataStore.Save();
            _shell.RefreshChrome();
        }
        RenderGoal();
    }

    // ---------------------------------------------------------------- 连错几次给答案

    private void RenderReveal()
    {
        RevealPanel.Children.Clear();
        int current = UserSettings.Current.RevealAfterErrors;

        for (int i = 0; i <= 9; i++)
        {
            int value = i;
            bool active = value == current;
            var button = new Button
            {
                Content = value == 0 ? "永不给" : $"{i} 次",
                Style = (Style)FindResource("SmallGhostButton"),
                MinWidth = 74,
                Margin = new Thickness(0, 0, 8, 8),
                Background = active ? (Brush)FindResource("LimeFillBrush") : (Brush)FindResource("CardBrush"),
                Foreground = active ? (Brush)FindResource("OnAccentBrush") : (Brush)FindResource("InkBrush")
            };
            button.Click += (_, _) =>
            {
                UserSettings.Current.RevealAfterErrors = value;
                UserSettings.Current.Save();
                RenderReveal();
            };
            RevealPanel.Children.Add(button);
        }

        RevealPanel.Children.Add(new TextBlock
        {
            Text = current == 0
                ? "现在：不自动给答案，卡住就一直卡着等你按答案键。"
                : $"现在：连错 {current} 次后自动翻到答案页。",
            FontSize = 12,
            Foreground = (Brush)FindResource("MutedBrush"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 0, 8)
        });
    }

    // ---------------------------------------------------------------- 展示开关

    private void Toggle_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        UserSettings settings = UserSettings.Current;
        settings.ShowSentenceContext = ChkSentence.IsChecked == true;
        settings.ShowPhoneticHint = ChkPhonetic.IsChecked == true;
        settings.AutoSpeak = ChkAutoSpeak.IsChecked == true;
        settings.Save();
    }

    // ---------------------------------------------------------------- 统一学习方式

    private void RenderLearning()
    {
        UserSettings settings = UserSettings.Current;
        DefaultKindPanel.Children.Clear();
        DefaultDifficultyPanel.Children.Clear();

        (string Value, string Label)[] kinds =
        {
            ("translate", "中译英 · 填词"),
            ("dictation", "听写"),
            ("chunk", "拼句"),
            ("cloze", "填空"),
            ("reading", "跟打")
        };
        foreach ((string value, string label) in kinds)
            DefaultKindPanel.Children.Add(LearningButton(label, value == settings.DefaultPracticeKind,
                () =>
                {
                    settings.DefaultPracticeKind = value;
                    settings.Save();
                    RenderLearning();
                }));

        (string Value, string Label)[] levels =
        {
            ("auto", "自动"),
            ("easy", "简单 · 挖空"),
            ("normal", "普通 · 分词"),
            ("hard", "困难 · 整句")
        };
        foreach ((string value, string label) in levels)
            DefaultDifficultyPanel.Children.Add(LearningButton(label, value == settings.DefaultDifficulty,
                () =>
                {
                    settings.DefaultDifficulty = value;
                    settings.Save();
                    RenderLearning();
                }));

        LessonFlowPanel.Children.Clear();
        (string Value, string Label)[] flows =
        {
            ("smart", "没学过才看"),
            ("cards", "每次先过词卡"),
            ("viewThenPractice", "看完就练"),
            ("practice", "直接练")
        };
        foreach ((string value, string label) in flows)
            LessonFlowPanel.Children.Add(LearningButton(label, value == settings.LessonFlowMode,
                () =>
                {
                    settings.LessonFlowMode = value;
                    settings.Save();
                    RenderLearning();
                }));

        LessonFlowHint.Text = settings.LessonFlowMode switch
        {
            "smart" => "所有课程共用。当前「没学过才看」：只有这课还有没学过的词时才先过词卡；整课都学过就直接练。",
            "cards" => "所有课程共用。当前「每次先过词卡」：不管学没学过，每次进课都先过一遍；最后一张点「开始测试」。",
            "practice" => "所有课程共用。当前「直接练」：课程入口跳过词卡，直接进入练习。",
            _ => "所有课程共用。当前「看完就练」：不管学没学过，每次进课都先过一遍；最后一张点「看完就练」直接进练习。"
        };

        SpeechVolumePanel.Children.Clear();
        (string Value, string Label)[] volumes =
        {
            ("soft", "轻 · 悄悄听"),
            ("standard", "标准"),
            ("loud", "大声"),
            ("max", "最大")
        };
        foreach ((string value, string label) in volumes)
            SpeechVolumePanel.Children.Add(LearningButton(label, value == settings.SpeechVolume,
                () =>
                {
                    settings.SpeechVolume = value;
                    settings.Save();
                    SpeechService.ConfigureVolume(value);
                    RenderLearning();
                }));

        SpeechRatePanel.Children.Clear();
        (string Value, string Label)[] rates =
        {
            ("normal", "正常"),
            ("slow", "慢速 · 0.8x")
        };
        foreach ((string value, string label) in rates)
            SpeechRatePanel.Children.Add(LearningButton(label, value == settings.SpeechRate,
                () =>
                {
                    settings.SpeechRate = value;
                    settings.Save();
                    SpeechService.ConfigureRate(value);
                    RenderLearning();
                }));
    }

    private void SpeechVolumePreview_Click(object sender, RoutedEventArgs e)
    {
        SpeechService.TrySpeak("The bus is late. The film was better than I expected.");
    }

    private Button LearningButton(string label, bool active, Action apply)
    {
        var button = new Button
        {
            Content = label,
            Style = (Style)FindResource("SmallGhostButton"),
            MinWidth = 100,
            Padding = new Thickness(10, 4, 10, 4),
            Margin = new Thickness(0, 0, 8, 8),
            Background = active ? (Brush)FindResource("LimeFillBrush") : (Brush)FindResource("CardBrush"),
            Foreground = active ? (Brush)FindResource("OnAccentBrush") : (Brush)FindResource("InkBrush")
        };
        button.Click += (_, _) => apply();
        return button;
    }

    // ---------------------------------------------------------------- 快捷键

    private void RenderKeys()
    {
        KeyListPanel.Children.Clear();
        _keyButtons.Clear();
        UserSettings settings = UserSettings.Current;

        // 快捷键不再一行一个占满整页：三列紧凑排，标签和键位都还看得清。
        var grid = new UniformGrid { Columns = 3, Margin = new Thickness(0) };
        foreach ((string id, string label, string note) in UserSettings.Actions)
        {
            var cell = new Grid { Margin = new Thickness(0, 0, 12, 8), MinHeight = 42 };
            cell.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cell.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(new TextBlock
            {
                Text = label, FontSize = 12.5, FontWeight = FontWeights.Bold,
                Foreground = (Brush)FindResource("InkBrush"), TextTrimming = TextTrimming.CharacterEllipsis
            });
            left.Children.Add(new TextBlock
            {
                Text = note, FontSize = 10.5, Foreground = (Brush)FindResource("MutedBrush"),
                TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 0)
            });
            Grid.SetColumn(left, 0);
            cell.Children.Add(left);

            string action = id;
            bool waiting = _capturing == id;
            string display = settings.DisplayFor(id);
            var button = new Button
            {
                Content = waiting ? "按新键…" : display,
                Style = (Style)FindResource("SmallGhostButton"),
                MinWidth = 94,
                Padding = new Thickness(7, 3, 7, 3),
                FontSize = 11,
                Tag = action,
                ToolTip = display,
                Background = waiting ? (Brush)FindResource("CoralFillBrush") : (Brush)FindResource("CardBrush"),
                Foreground = waiting ? (Brush)FindResource("OnAccentBrush") : (Brush)FindResource("InkBrush"),
                VerticalAlignment = VerticalAlignment.Center
            };
            button.Click += Bind_Click;
            Grid.SetColumn(button, 1);
            cell.Children.Add(button);

            grid.Children.Add(cell);
            _keyButtons.Add((action, button));
        }

        KeyListPanel.Children.Add(grid);
    }

    private void Bind_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string action }) return;
        _capturing = action;
        RenderKeys();

        string label = UserSettings.Actions.FirstOrDefault(a => a.Id == action).Label ?? action;
        CaptureHint.Text = $"正在设置「{label}」：按下组合键，Esc 取消";
        CaptureHint.Visibility = Visibility.Visible;

        Focusable = true;
        Focus();
        Keyboard.Focus(this);
    }

    private void View_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_capturing == null) return;
        e.Handled = true;

        if (e.Key == Key.Escape)
        {
            _capturing = null;
            CaptureHint.Visibility = Visibility.Collapsed;
            RenderKeys();
            return;
        }

        string? chord = UserSettings.Capture(e.Key, Keyboard.Modifiers);
        if (chord == null) return;   // 只按了 Ctrl / Shift 这类修饰键，继续等主键

        UserSettings settings = UserSettings.Current;
        settings.Keys[_capturing] = chord;
        settings.Save();

        _capturing = null;
        CaptureHint.Text = $"已改为 {UserSettings.Describe(chord)}";
        RenderKeys();
    }

    private void ResetKeys_Click(object sender, RoutedEventArgs e)
    {
        _capturing = null;
        UserSettings.Current.ResetKeys();
        CaptureHint.Text = "已恢复默认键位";
        CaptureHint.Visibility = Visibility.Visible;
        RenderKeys();
    }
}
