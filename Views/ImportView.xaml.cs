using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using SentenceGym.Services;

namespace SentenceGym.Views;

public partial class ImportView : UserControl
{
    private readonly MainWindow _shell;

    public ImportView(MainWindow shell)
    {
        InitializeComponent();
        _shell = shell;
        Loaded += (_, _) => RefreshCustomDecks();
    }

    private void ContentBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        var (items, invalid) = DataStore.ParseImport(ContentBox.Text);
        LiveCountText.Text = invalid > 0 ? $"已识别 {items.Count} 句 · {invalid} 行格式有误" : $"已识别 {items.Count} 句";
        LiveCountText.Foreground = invalid > 0 ? Palette.Danger : Palette.Muted;
    }

    private void FillSample_Click(object sender, RoutedEventArgs e)
    {
        TitleBox.Text = "我的入门 20 句";
        ContentBox.Text =
            "I am happy. | 我很开心。\n" +
            "I am tired. | 我累了。\n" +
            "This is my bag. | 这是我的包。\n" +
            "I have a book. | 我有一本书。\n" +
            "I like tea. | 我喜欢茶。\n" +
            "I can swim. | 我会游泳。\n" +
            "I wake up at seven. | 我七点起床。\n" +
            "I go to work. | 我去上班。\n" +
            "I eat lunch at noon. | 我中午吃午饭。\n" +
            "I go home after work. | 我下班后回家。\n" +
            "I read a book. | 我读书。\n" +
            "I go to bed at ten. | 我十点睡觉。\n" +
            "Are you ready? | 你准备好了吗？\n" +
            "Do you like coffee? | 你喜欢咖啡吗？\n" +
            "Where is my bag? | 我的包在哪儿？\n" +
            "What time is it? | 几点了？\n" +
            "I was at home yesterday. | 我昨天在家。\n" +
            "I went to school by bus. | 我坐公交去学校。\n" +
            "I had a good day. | 我那天过得很好。\n" +
            "I will call you tonight. | 我今晚会给你打电话。";
        StatusText.Text = "";
    }

    private void Create_Click(object sender, RoutedEventArgs e)
    {
        string title = TitleBox.Text.Trim();
        if (title.Length == 0)
        {
            ShowError("请先给课程起一个名字。");
            return;
        }

        // 检测整包 JSON：粘贴完整卡组时直接入库，保留精标词卡
        string trimmed = ContentBox.Text.Trim();
        if (trimmed.StartsWith("{"))
        {
            Deck? pack = DataStore.TryParseDeckFile(trimmed);
            if (pack == null || pack.Sentences.Count == 0)
            {
                ShowError("JSON 格式无法识别，请检查是否为有效卡组。");
                return;
            }
            pack.Id = "pack-" + System.Guid.NewGuid().ToString("N")[..8];
            pack.Title = title;               // 用用户填的名称
            pack.IsCustom = true;
            foreach (var s in pack.Sentences)
                if (string.IsNullOrWhiteSpace(s.Id)) s.Id = System.Guid.NewGuid().ToString("N");
            _shell.Data.CustomDecks.Add(pack);
            DataStore.Save();
            SentenceIndex.Invalidate();   // 新句子立刻进句-词倒排表，练词时就能当语境
            StatusText.Foreground = Palette.Success;
            StatusText.Text = $"整包导入成功，共 {pack.Sentences.Count} 句（含逐词音标词卡）。";
            ContentBox.Text = "";
            TitleBox.Text = "";
            RefreshCustomDecks();
            _shell.RefreshChrome();
            return;
        }

        var (items, invalid) = DataStore.ParseImport(ContentBox.Text);
        if (items.Count == 0)
        {
            ShowError("没有识别到有效句子，请按「英文 | 中文」一行一句填写。");
            return;
        }
        if (invalid > 0)
        {
            ShowError($"有 {invalid} 行格式不正确，请检查后再创建。每行都需要英文 | 中文。");
            return;
        }

        DataStore.AddCustomDeck(title, items);
        StatusText.Foreground = Palette.Success;
        StatusText.Text = $"创建成功，共 {items.Count} 句。已加入课程库，可以开始练习了。";
        ContentBox.Text = "";
        TitleBox.Text = "";
        RefreshCustomDecks();
        _shell.RefreshChrome();
    }

    private void RefreshCustomDecks()
    {
        var decks = _shell.Data.CustomDecks.ToList();
        CustomDeckList.ItemsSource = decks;
        CustomCountText.Text = decks.Count == 0 ? "" : $"共 {decks.Count} 门课";
        EmptyText.Visibility = decks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void PracticeCustom_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is Deck deck) _shell.StartDeckSession(deck);
    }

    private void ExportCustom_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not Deck deck) return;

        var dialog = new SaveFileDialog
        {
            Title = "导出自定义课程",
            Filter = "句场课程 (*.json)|*.json",
            FileName = DeckExportService.FileNameFor(deck.Title) + ".json",
            InitialDirectory = System.Environment.GetFolderPath(System.Environment.SpecialFolder.DesktopDirectory),
            AddExtension = true,
            DefaultExt = ".json",
            OverwritePrompt = true
        };

        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;

        try
        {
            DeckExportService.Export(deck, dialog.FileName);
            PackStatusText.Foreground = Palette.Success;
            PackStatusText.Text = $"已导出「{deck.Title}」，共 {deck.Sentences.Count} 句。";
        }
        catch (System.Exception ex)
        {
            PackStatusText.Foreground = Palette.Danger;
            PackStatusText.Text = $"导出失败：{ex.Message}";
        }
    }

    private void DeleteCustom_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not Deck deck) return;
        MessageBoxResult result = MessageBox.Show(
            $"确定删除「{deck.Title}」吗？该课程的学习记录也会一并清除。",
            "删除课程", MessageBoxButton.OKCancel, MessageBoxImage.Warning);
        if (result != MessageBoxResult.OK) return;

        DataStore.DeleteCustomDeck(deck);
        RefreshCustomDecks();
        _shell.RefreshChrome();
    }

    /// <summary>从文件整包导入：支持带精标词卡的卡组 JSON，或 英文|中文 文本。</summary>
    private void ImportFile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "选择卡组文件",
            Filter = "卡组文件 (*.json;*.txt)|*.json;*.txt|所有文件 (*.*)|*.*",
            Multiselect = true
        };
        if (dlg.ShowDialog() != true) return;

        int totalDecks = 0, totalSentences = 0, skipped = 0;
        foreach (string file in dlg.FileNames)
        {
            try
            {
                string content = System.IO.File.ReadAllText(file);
                Deck? deck = DataStore.TryParseDeckFile(content);
                if (deck == null || deck.Sentences.Count == 0) { skipped++; continue; }

                // 去重：同标题已存在则跳过
                bool exists = _shell.Data.CustomDecks.Any(d =>
                    string.Equals(d.Title, deck.Title, System.StringComparison.OrdinalIgnoreCase));
                if (exists) { skipped++; continue; }

                deck.Id = "pack-" + System.Guid.NewGuid().ToString("N")[..8];
                deck.IsCustom = true;
                foreach (var s in deck.Sentences)
                    if (string.IsNullOrWhiteSpace(s.Id)) s.Id = System.Guid.NewGuid().ToString("N");
                _shell.Data.CustomDecks.Add(deck);
                totalDecks++;
                totalSentences += deck.Sentences.Count;
            }
            catch { skipped++; }
        }

        if (totalDecks > 0)
        {
            DataStore.Save();
            SentenceIndex.Invalidate();
            RefreshCustomDecks();
            _shell.RefreshChrome();
            PackStatusText.Foreground = Palette.Success;
            PackStatusText.Text = $"已导入 {totalDecks} 组、共 {totalSentences} 句" +
                                  (skipped > 0 ? $"，跳过 {skipped} 个（重复或格式错误）。" : "。");
        }
        else
        {
            PackStatusText.Foreground = Palette.Danger;
            PackStatusText.Text = skipped > 0
                ? $"未导入：{skipped} 个文件重复或格式不正确。"
                : "未选择有效文件。";
        }
    }

    private void ShowError(string message)
    {
        StatusText.Foreground = Palette.Danger;
        StatusText.Text = message;
    }
}
