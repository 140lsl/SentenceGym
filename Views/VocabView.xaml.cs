using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using SentenceGym.Controls;
using SentenceGym.Services;

namespace SentenceGym.Views;

public partial class VocabView : UserControl
{
    private readonly MainWindow _host;
    private string? _graphWord;
    private bool _syncingSelection;
    private readonly List<ConfusableGroup> _pairGroups;
    private bool _pairsExpanded;

    private readonly List<CoreWord> _memoryWords = new();
    private int _memoryIndex;
    private bool _memoryRevealed;
    private bool _memoryDueOnly;
    private bool _memoryNewOnly;
    private bool _typingMode;
    private bool _typingChecked;
    private int _memoryKnown;
    private int _memoryUnknown;

    public VocabView(MainWindow host)
    {
        InitializeComponent();
        _host = host;
        Focusable = true;
        _pairGroups = VocabStore.AllGroups.ToList();
        // 总览首屏先铺最常见的一小段，完整 70 组交给“查看全部”展开；
        // 全部铺在这层 ScrollViewer 里会让首屏排版明显变慢。
        GroupList.ItemsSource = _pairGroups.Take(18).ToList();
        PairHint.Text = $"{_pairGroups.Count} 组 · 按出现频率从高到低排；先列最常见 18 组。";
        PairExpandButton.Content = $"查看全部 {_pairGroups.Count} 组";
        PairExpandButton.Visibility = _pairGroups.Count > 18 ? Visibility.Visible : Visibility.Collapsed;
        RefreshOverview();
    }

    private void RefreshOverview()
    {
        double coverage = VocabStore.EstimatedCoverage();
        CoverageText.Text = $"{coverage:0}%";
        CoverageSub.Text = $"已掌握 {VocabStore.LearnedWordCount()} 词　·　见过 {VocabStore.SeenWordCount()} 词　·　高频三档共 {VocabStore.StarterTotal} 词";
        Cet4StatLine.Text = $"四级词库 {VocabStore.Cet4Total:N0} 词 · 已按序号切成 {VocabStore.GetCet4Chunks().Count} 段，可在下方按段练";

        int due = VocabStore.DueWordCount();
        int fresh = VocabStore.NewWordCount();
        MemoryStatLine.Text = $"全库待背 {due + fresh} 词　·　到期 {due}　·　新词 {fresh}　·　含四级词";

        bool hasDue = VocabStore.MemoryDueCount() > 0;
        bool hasNew = VocabStore.NewWordCount() > 0;
        MemoryDueButton.IsEnabled = hasDue;
        MemoryNewButton.IsEnabled = hasNew;
        MemoryDueButton.ToolTip = hasDue ? "只背今天到期的词" : "今天没有到期的词";
        MemoryNewButton.ToolTip = hasNew ? "只背还没学过的新词" : "词库里没有未学的新词了";

        BandList.ItemsSource = VocabStore.GetBandProgress();
        Cet4ChunkList.ItemsSource = VocabStore.GetCet4Chunks();
    }

    // ------------------------------------------------------------ 查词关系图

    /// <summary>供其他页面（如 AI 老师）直接打开查词图。</summary>
    public void ShowGraph() => OpenGraph_Click(this, new RoutedEventArgs());

    private void OpenTree_Click(object sender, RoutedEventArgs e)
    {
        _host.NavigateTo("roots");
    }

    private void OpenGraph_Click(object sender, RoutedEventArgs e)
    {        OverviewScroll.Visibility = Visibility.Collapsed;
        GraphPanel.Visibility = Visibility.Visible;
        RefreshIndex();
        var items = WordIndexList.Items.OfType<WordIndexItem>().ToList();
        // 默认落在一个易混词上：这类词关联最多，打开就能看到成型的图
        string? featured = VocabGraph.FeaturedWord();
        WordIndexItem? preferred = items.FirstOrDefault(i => string.Equals(i.Word, _graphWord, StringComparison.OrdinalIgnoreCase))
                                   ?? items.FirstOrDefault(i => string.Equals(i.Word, featured, StringComparison.OrdinalIgnoreCase))
                                   ?? items.FirstOrDefault(i => i.Confusable);
        _syncingSelection = true;
        WordIndexList.SelectedItem = preferred;
        _syncingSelection = false;
        if (preferred != null) SelectWord(preferred.Word);
        _host.RefreshChrome();
    }

    private void CloseGraph_Click(object sender, RoutedEventArgs e)
    {
        GraphPanel.Visibility = Visibility.Collapsed;
        OverviewScroll.Visibility = Visibility.Visible;
        OverviewScroll.ScrollToTop();
        RefreshOverview();
        _host.RefreshChrome();
    }

    private void RefreshIndex()
    {
        var items = VocabGraph.Index(GraphSearch.Text);
        WordIndexList.ItemsSource = items;
        GraphCount.Text = $"{items.Count} 词";
    }

    private void GraphSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (GraphPanel.Visibility == Visibility.Visible) RefreshIndex();
    }

    private void WordIndex_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingSelection || WordIndexList.SelectedItem is not WordIndexItem item) return;
        SelectWord(item.Word);
    }

    private void GraphFilter_Changed(object sender, RoutedEventArgs e)
    {
        if (GraphPanel.Visibility == Visibility.Visible) DrawGraph();
    }

    private void GraphCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => DrawGraph();

    private void GraphNode_Click(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is string word) SelectWord(word);
    }

    private void SelectWord(string word)
    {
        _graphWord = word;
        if (!_syncingSelection)
        {
            WordIndexItem? item = WordIndexList.Items.OfType<WordIndexItem>()
                .FirstOrDefault(i => string.Equals(i.Word, word, StringComparison.OrdinalIgnoreCase));
            if (item != null)
            {
                _syncingSelection = true;
                WordIndexList.SelectedItem = item;
                _syncingSelection = false;
            }
        }
        RefreshDetail(word);
        DrawGraph();
    }

    /// <summary>易混词卡里的例句：卡片窄，用行内上色版，成分色照样一个不漏。</summary>
    private void ConfusableExample_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is not TextBlock host || host.DataContext is not ConfusableItem item) return;
        SentenceBubbles.FillInline(host, item.Example, item.Word);
    }

    private void ConfusableCard_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is not Border { DataContext: ConfusableItem item } card) return;
        e.Handled = true;
        _host.ShowWordCard(item.Word, null, card);
    }

    private void DetailWord_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(DetailWord.Text)) return;
        e.Handled = true;
        _host.ShowWordCard(DetailWord.Text, null, DetailWord);
    }

    private void MemoryWord_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(MemoryWord.Text)) return;
        e.Handled = true;
        _host.ShowWordCard(MemoryWord.Text, null, MemoryWord);
    }

    private void RefreshDetail(string word)
    {
        CoreWord? entry = VocabGraph.Entry(word);
        DetailWord.Text = word;
        if (entry == null)
        {
            DetailPhonetic.Text = "";
            DetailMeaning.Text = "（词典未收录）";
            DetailExampleHost.Content = null;
            DetailExampleZh.Text = "";
        }
        else
        {
            DetailPhonetic.Text = string.Join("  ", new[] { entry.PartOfSpeech, $"第 {entry.Band} 档" }
                .Where(s => !string.IsNullOrWhiteSpace(s)));
            DetailMeaning.Text = entry.Meaning;

            // 例句同样走全站那套：词泡泡 + 成分链，和练习页、学习卡一模一样
            DetailExampleHost.Content = string.IsNullOrWhiteSpace(entry.Example)
                ? null
                : SentenceBubbles.BuildBlock(
                    entry.Example, entry.Word, BubbleStyle.Secondary, center: true,
                    onWordClickWithAnchor: (token, anchor) => _host.ShowWordCard(token.Text, token, anchor));

            DetailExampleZh.Text = entry.ExampleZh;
        }
        DetailMasteryText.Text = VocabGraph.MasteryOfWord(word);
    }

    private void DrawGraph()
    {
        GraphCanvas.Children.Clear();
        if (string.IsNullOrWhiteSpace(_graphWord) || GraphPanel.Visibility != Visibility.Visible)
        {
            GraphEmpty.Visibility = Visibility.Visible;
            return;
        }
        double width = GraphCanvas.ActualWidth, height = GraphCanvas.ActualHeight;
        if (width < 40 || height < 40) return;
        GraphEmpty.Visibility = Visibility.Collapsed;

        var neighbors = VocabGraph.Neighbors(_graphWord,
            FilterConfusable.IsChecked == true, FilterCoOccurrence.IsChecked == true, 14);
        double cx = width / 2, cy = height / 2 + 10;
        int count = neighbors.Count;
        double radius = Math.Max(100, Math.Min(width, height) * 0.34 - 20);

        if (count == 0)
        {
            GraphEmpty.Text = "这个词暂时没有关联词";
            GraphEmpty.Visibility = Visibility.Visible;
            AddNode(_graphWord, cx, cy, 78, true, null, "当前词");
            return;
        }
        GraphEmpty.Text = "在左侧点一个词，或输入英文/中文查找";

        for (int i = 0; i < count; i++)
        {
            (double nx, double ny) = Position(i, count, cx, cy, radius);
            GraphNeighbor neighbor = neighbors[i];
            GraphCanvas.Children.Add(new Line
            {
                X1 = cx, Y1 = cy, X2 = nx, Y2 = ny,
                Stroke = BrushFor(neighbor.Kind),
                StrokeThickness = neighbor.Weight > 1 ? 2.6 : 1.8,
                Opacity = 0.75
            });
        }

        AddNode(_graphWord, cx, cy, 78, true, null, "当前词");
        for (int i = 0; i < count; i++)
        {
            (double nx, double ny) = Position(i, count, cx, cy, radius);
            GraphNeighbor neighbor = neighbors[i];
            AddNode(neighbor.Word, nx, ny, 58, false, neighbor.Kind, neighbor.Label);
        }
    }

    private static (double, double) Position(int index, int count, double cx, double cy, double radius)
    {
        double angle = -Math.PI / 2 + 2 * Math.PI * index / count;
        return (cx + radius * Math.Cos(angle), cy + radius * Math.Sin(angle));
    }

    private void AddNode(string word, double x, double y, double size, bool center, GraphRelation? kind, string? label)
    {
        var ellipse = new Ellipse
        {
            Width = size,
            Height = size,
            Fill = center ? (Brush)FindResource("LimeBrush") : BrushFor(kind ?? GraphRelation.CoOccurrence),
            Stroke = (Brush)FindResource("InkBrush"),
            StrokeThickness = center ? 2.5 : 1.5,
            Tag = word,
            Cursor = Cursors.Hand
        };
        if (!string.IsNullOrWhiteSpace(label)) ellipse.ToolTip = label;
        Canvas.SetLeft(ellipse, x - size / 2);
        Canvas.SetTop(ellipse, y - size / 2);
        ellipse.MouseLeftButtonUp += GraphNode_Click;
        GraphCanvas.Children.Add(ellipse);

        var text = new TextBlock
        {
            Text = word,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = center ? 15 : 11.5,
            FontWeight = center ? FontWeights.Bold : FontWeights.SemiBold,
            Foreground = (Brush)FindResource("InkBrush"),
            IsHitTestVisible = false
        };
        text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(text, x - text.DesiredSize.Width / 2);
        Canvas.SetTop(text, y - text.DesiredSize.Height / 2);
        GraphCanvas.Children.Add(text);
    }

    private Brush BrushFor(GraphRelation kind) =>
        (Brush)FindResource(kind == GraphRelation.Confusable ? "CoralBrush" : "PurpleBrush");

    private void DrillWord_Click(object sender, RoutedEventArgs e)
    {
        if (_graphWord == null) return;
        CoreWord? entry = VocabGraph.Entry(_graphWord);
        if (entry == null) return;
        _host.StartSingleWord(entry.Id);
    }

    // ------------------------------------------------------------ 背单词

    private void StartMemory_Click(object sender, RoutedEventArgs e) => BeginMemory(false, false);

    private void StartMemoryDue_Click(object sender, RoutedEventArgs e) => BeginMemory(true, false);

    private void StartMemoryNew_Click(object sender, RoutedEventArgs e) => BeginMemory(false, true);

    private void BeginMemory(bool dueOnly, bool newOnly)
    {
        _memoryDueOnly = dueOnly;
        _memoryNewOnly = newOnly;
        _memoryWords.Clear();
        _memoryWords.AddRange(VocabStore.BuildMemorySession(20, dueOnly, newOnly));
        _memoryIndex = 0;
        _memoryRevealed = false;
        _memoryKnown = 0;
        _memoryUnknown = 0;
        _typingChecked = false;
        MemorySelfRadio.IsChecked = !_typingMode;
        MemoryTypeRadio.IsChecked = _typingMode;
        MemoryTypingBox.Clear();
        MemoryTypingFeedback.Text = "";

        MemoryModeText.Text = dueOnly ? "到期" : newOnly ? "新词" : "今日";
        if (_memoryWords.Count > 0)
            MemoryModeText.Text += $" {_memoryWords.Count} 词";
        OverviewScroll.ScrollToTop();
        OverviewScroll.Visibility = Visibility.Collapsed;
        GraphPanel.Visibility = Visibility.Collapsed;
        MemoryPanel.Visibility = Visibility.Visible;
        MemoryDonePanel.Visibility = Visibility.Collapsed;
        MemoryCardStack.Visibility = Visibility.Visible;

        if (_memoryWords.Count == 0)
        {
            MemoryModeText.Text = dueOnly ? "到期 0 词" : newOnly ? "新词 0 词" : "今日 0 词";
            MemoryCardStack.Visibility = Visibility.Collapsed;
            MemoryDonePanel.Visibility = Visibility.Visible;
            MemoryDoneText.Text = dueOnly
                ? "今天没有到期的词。可以去词库看看未学的词，或明天再来。"
                : newOnly
                    ? "词库里的词都已经见过一轮了。"
                    : "今天没有要背的词。";
            MemoryCounter.Text = "0 / 0";
            MemoryBar.Maximum = 1;
            MemoryBar.Value = 0;
            _host.RefreshChrome();
            Focus();
            return;
        }

        MemoryBar.Maximum = _memoryWords.Count;
        // 先把前三张卡的读音在后台合成好，避免点“发音”时先等引擎。
        SpeechService.Preload(_memoryWords.Take(3).Select(w => w.Word), 3);
        RenderMemory();
        _host.RefreshChrome();
        if (_typingMode) MemoryTypingBox.Focus();
        else Focus();   // 让空格/1/2 立刻可用，不用先点一下页面
    }

    private void RenderMemory()
    {
        if (_memoryWords.Count == 0) return;

        if (_memoryIndex >= _memoryWords.Count)
        {
            MemoryCardStack.Visibility = Visibility.Collapsed;
            MemoryDonePanel.Visibility = Visibility.Visible;
            MemoryDoneText.Text = $"认识 {_memoryKnown} 个　·　不认识 {_memoryUnknown} 个。"
                                  + (_memoryUnknown > 0 ? "不认识的词今天会再回来。" : "");
            MemoryCounter.Text = $"{_memoryWords.Count} / {_memoryWords.Count}";
            MemoryBar.Value = _memoryWords.Count;
            return;
        }

        CoreWord word = _memoryWords[_memoryIndex];
        MemoryTag.Text = word.Cet4Rank > 0
            ? $"四级词 · No.{word.Cet4Rank}"
            : $"高频词 · 第 {word.Band} 档";
        MemoryCounter.Text = $"{_memoryIndex + 1} / {_memoryWords.Count}";
        MemoryBar.Value = _memoryIndex;

        bool typing = _typingMode;
        MemoryWord.Text = typing ? MaskWord(word.Word) : word.Word;
        MemoryWord.FontSize = typing ? (word.Word.Length > 12 ? 26 : 36) : 62;
        MemoryPhonetic.Text = string.IsNullOrWhiteSpace(word.Phonetic) ? " " : word.Phonetic;
        MemoryPronRow.Visibility = typing ? Visibility.Collapsed : Visibility.Visible;

        MemoryPrompt.Visibility = !typing && !_memoryRevealed ? Visibility.Visible : Visibility.Collapsed;
        MemoryAnswer.Visibility = !typing && _memoryRevealed ? Visibility.Visible : Visibility.Collapsed;
        MemoryUnknownButton.Visibility = !typing && _memoryRevealed ? Visibility.Visible : Visibility.Collapsed;
        MemoryKnownButton.Visibility = !typing && _memoryRevealed ? Visibility.Visible : Visibility.Collapsed;
        MemoryTypingPanel.Visibility = typing ? Visibility.Visible : Visibility.Collapsed;

        if (typing)
        {
            MemoryTypingMeaning.Text = word.Meaning;
            MemoryTypingPos.Text = VocabStore.PosLabel(word.PartOfSpeech);
            MemoryTypingFeedback.Text = "";
            MemoryTypingFeedback.Foreground = (Brush)FindResource("MutedBrush");
            MemoryTypingBox.Clear();
            MemoryTypingBox.IsReadOnly = false;
            MemoryTypingCheckButton.IsEnabled = true;
            MemoryTypingCheckButton.Visibility = Visibility.Visible;
            MemoryTypingNextButton.Visibility = Visibility.Collapsed;
            MemoryHint.Text = "输入后按 Enter 检查　·　Esc 回词库";
            MemoryTypingBox.Focus();
            return;
        }

        MemoryHint.Text = _memoryRevealed
            ? "1 认识　·　2 不认识　·　Esc 回词库"
            : "空格 显示释义　·　Esc 回词库";

        if (_memoryRevealed)
        {
            MemoryMeaning.Text = word.Meaning;
            MemoryPos.Text = VocabStore.PosLabel(word.PartOfSpeech);
            MemoryExample.Text = word.Example;
            MemoryExampleZh.Text = word.ExampleZh;
            MemoryExample.Visibility = string.IsNullOrWhiteSpace(word.Example)
                ? Visibility.Collapsed : Visibility.Visible;
            MemoryExampleZh.Visibility = string.IsNullOrWhiteSpace(word.ExampleZh)
                ? Visibility.Collapsed : Visibility.Visible;

            string morph = Morphology.Describe(word.Word);
            MemoryMorph.Text = string.IsNullOrWhiteSpace(morph) ? "" : $"构词：{morph}";
            MemoryMorph.Visibility = string.IsNullOrWhiteSpace(morph)
                ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    /// <summary>打字模式下遮住英文，但保留单词长度作为线索。</summary>
    private static string MaskWord(string word) =>
        string.Join(" ", word.Split(' ')
            .Select(part => string.Join(" ", part.Select(_ => '_'))));

    private void MemoryReveal_Click(object sender, RoutedEventArgs e)
    {
        if (_memoryWords.Count == 0 || _memoryIndex >= _memoryWords.Count) return;
        _memoryRevealed = true;
        RenderMemory();
        Focus();   // 显示释义后把焦点交回页面，空格/1/2 继续可用
    }

    private void MemoryMode_Changed(object sender, RoutedEventArgs e)
    {
        bool typing = MemoryTypeRadio.IsChecked == true;
        if (typing == _typingMode) return;
        _typingMode = typing;
        _memoryRevealed = false;
        _typingChecked = false;
        RenderMemory();
        if (typing) MemoryTypingBox.Focus();
        else Focus();
    }

    private void MemoryTypingBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        if (_typingChecked) MemoryTypingNext_Click(sender, e);
        else CheckTyping();
        e.Handled = true;
    }

    private void MemoryTypingCheck_Click(object sender, RoutedEventArgs e) => CheckTyping();

    private void CheckTyping()
    {
        if (!_typingMode || _typingChecked) return;
        if (_memoryWords.Count == 0 || _memoryIndex >= _memoryWords.Count) return;

        string typed = MemoryTypingBox.Text.Trim();
        if (typed.Length == 0)
        {
            MemoryTypingFeedback.Text = "先输入拼写，再按 Enter 检查。";
            MemoryTypingFeedback.Foreground = (Brush)FindResource("MutedBrush");
            MemoryTypingBox.Focus();
            return;
        }

        CoreWord word = _memoryWords[_memoryIndex];
        bool correct = string.Equals(typed, word.Word, StringComparison.OrdinalIgnoreCase);
        VocabStore.RecordAnswer(word.Id, correct,
            reason: correct ? "" : MistakeBook.ReasonSpelling,
            courseId: "vocab", courseTitle: "背单词");
        if (correct)
        {
            _memoryKnown++;
            MemoryTypingFeedback.Text = "✓ 拼对了，已记进词账。";
            MemoryTypingFeedback.Foreground = (Brush)FindResource("SuccessBrush");
        }
        else
        {
            _memoryUnknown++;
            MemoryTypingFeedback.Text = $"✗ 正确拼写：{word.Word}";
            MemoryTypingFeedback.Foreground = (Brush)FindResource("DangerBrush");
        }

        _typingChecked = true;
        MemoryWord.Text = word.Word;
        MemoryWord.FontSize = word.Word.Length > 12 ? 34 : 62;
        MemoryTypingBox.IsReadOnly = true;
        MemoryTypingCheckButton.IsEnabled = false;
        MemoryTypingCheckButton.Visibility = Visibility.Collapsed;
        MemoryTypingNextButton.Visibility = Visibility.Visible;
        MemoryHint.Text = "Enter 下一个　·　Esc 回词库";
    }

    private void MemoryTypingNext_Click(object sender, RoutedEventArgs e)
    {
        if (_memoryWords.Count == 0 || _memoryIndex >= _memoryWords.Count) return;
        _memoryIndex++;
        _memoryRevealed = false;
        _typingChecked = false;
        if (_memoryIndex < _memoryWords.Count)
            SpeechService.Preload(_memoryWords.Skip(_memoryIndex).Take(2).Select(w => w.Word), 2);
        RenderMemory();
    }

    private void MemoryKnown_Click(object sender, RoutedEventArgs e) => RateMemory(true);

    private void MemoryUnknown_Click(object sender, RoutedEventArgs e) => RateMemory(false);

    private void RateMemory(bool known)
    {
        if (_memoryWords.Count == 0 || _memoryIndex >= _memoryWords.Count) return;
        CoreWord word = _memoryWords[_memoryIndex];
        // 背单词的评级直接写词账：认识就往后排，不认识今天回炉。
        VocabStore.RecordAnswer(word.Id, known,
            reason: known ? "" : MistakeBook.ReasonUnfamiliar,
            courseId: "vocab", courseTitle: "背单词");
        if (known) _memoryKnown++; else _memoryUnknown++;
        _memoryIndex++;
        _memoryRevealed = false;
        _typingChecked = false;
        if (_memoryIndex < _memoryWords.Count)
            SpeechService.Preload(_memoryWords.Skip(_memoryIndex).Take(2).Select(w => w.Word), 2);
        RenderMemory();
        Focus();   // 下一张卡继续用键盘：空格显示，1/2 评级
    }

    private void MemorySpeak_Click(object sender, RoutedEventArgs e)
    {
        if (_memoryWords.Count == 0 || _memoryIndex >= _memoryWords.Count) return;
        if (!SpeechService.TrySpeak(_memoryWords[_memoryIndex].Word))
            MemoryHint.Text = "系统未安装英文语音包，朗读不可用。";
    }

    private void MemoryAgain_Click(object sender, RoutedEventArgs e)
    {
        // 新一组先回到「看词」的自评流程；想直接拼写，再由用户手动切到打字模式。
        _typingMode = false;
        _typingChecked = false;
        _memoryRevealed = false;
        MemorySelfRadio.IsChecked = true;
        MemoryTypeRadio.IsChecked = false;
        BeginMemory(_memoryDueOnly, _memoryNewOnly);
    }

    private void CloseMemory_Click(object sender, RoutedEventArgs e)
    {
        // 退出时把模式、输入和滚动位置都复位，下一次进来从干净的自评模式开始。
        _typingMode = false;
        _typingChecked = false;
        _memoryRevealed = false;
        MemorySelfRadio.IsChecked = true;
        MemoryTypeRadio.IsChecked = false;
        MemoryTypingBox.Clear();
        MemoryTypingFeedback.Text = "";
        MemoryPanel.Visibility = Visibility.Collapsed;
        GraphPanel.Visibility = Visibility.Collapsed;
        OverviewScroll.Visibility = Visibility.Visible;
        OverviewScroll.ScrollToTop();
        RefreshOverview();
        _host.RefreshChrome();
        Focus();
    }

    // ------------------------------------------------------------ 训练入口

    private void StartBand_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: int band }) return;
        _host.StartVocabLearn(band, 12);
    }

    private void StartCet4Chunk_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: int chunk }) return;
        _host.StartCet4Learn(chunk, 12);
    }

    private void StartMixed_Click(object sender, RoutedEventArgs e)
    {
        _host.StartVocabLearn(0, 12);
    }

    private void StartPairs_Click(object sender, RoutedEventArgs e)
    {
        _host.StartVocabSession(0, 10, pairOnly: true);
    }

    private void PairExpand_Click(object sender, RoutedEventArgs e)
    {
        _pairsExpanded = !_pairsExpanded;
        GroupList.ItemsSource = _pairsExpanded
            ? _pairGroups
            : _pairGroups.Take(18).ToList();
        PairExpandButton.Content = _pairsExpanded ? "收起" : $"查看全部 {_pairGroups.Count} 组";
        PairHint.Text = _pairsExpanded
            ? $"{_pairGroups.Count} 组 · 按出现频率从高到低排；点词开词卡，开始辨析逐组出题。"
            : $"{_pairGroups.Count} 组 · 按出现频率从高到低排；先列最常见 18 组。";
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (MemoryPanel.Visibility == Visibility.Visible)
        {
            if (e.Key == Key.Escape)
            {
                CloseMemory_Click(this, new RoutedEventArgs());
                e.Handled = true;
                return;
            }

            // 打字模式交给输入框处理空格/字符；否则空格会被当成“显示释义”。
            if (_typingMode)
            {
                base.OnKeyDown(e);
                return;
            }

            if (e.Key == Key.Space && !_memoryRevealed)
            {
                MemoryReveal_Click(this, new RoutedEventArgs());
                e.Handled = true;
                return;
            }

            if (_memoryRevealed && (e.Key == Key.D1 || e.Key == Key.NumPad1))
            {
                RateMemory(true);
                e.Handled = true;
                return;
            }

            if (_memoryRevealed && (e.Key == Key.D2 || e.Key == Key.NumPad2))
            {
                RateMemory(false);
                e.Handled = true;
                return;
            }
        }

        if (GraphPanel.Visibility == Visibility.Visible && e.Key == Key.Escape)
        {
            CloseGraph_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }
}
