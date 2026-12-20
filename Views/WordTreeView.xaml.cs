using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using SentenceGym.Services;

namespace SentenceGym.Views;

/// <summary>
/// 词汇生长树：左边选一个前缀 / 词根 / 后缀，右边从根部长出一串同族词。
/// 点叶子看拆解和例句，点「读一遍」听发音。
/// </summary>
public partial class WordTreeView : UserControl
{
    private const double CanvasWidth = 900;
    private const double CanvasHeight = 440;

    private readonly List<(Border Card, RootFamily Family)> _familyCards = new();
    private readonly List<(Border Card, RootWord Word)> _wordCards = new();
    private IReadOnlyList<RootFamily> _allFamilies = Array.Empty<RootFamily>();

    private RootFamily? _selectedFamily;
    private RootWord? _selectedWord;
    private Border? _selectedWordCard;
    private string _kindFilter = "全部";

    private static readonly Brush GlassCardBrush =
        new SolidColorBrush(Color.FromArgb(236, 255, 255, 255));

    public WordTreeView(MainWindow host)
    {
        InitializeComponent();

        IReadOnlyList<RootFamily> families = RootStore.Families;
        _allFamilies = families;
        if (families.Count == 0)
        {
            EmptyPanel.Visibility = Visibility.Visible;
            FamilyHeader.Visibility = Visibility.Collapsed;
            TreeCountText.Text = "暂无数据";
            return;
        }

        TreeCountText.Text = $"{families.Count} 棵 · {families.Sum(f => f.Words.Count)} 词";
        foreach (RootFamily family in families)
        {
            Border card = BuildFamilyCard(family);
            _familyCards.Add((card, family));
        }

        ApplyKindFilter("全部");
        string query = Environment.GetEnvironmentVariable("SG_ROOT_QUERY") ?? "";
        if (query.Length > 0) TreeSearchBox.Text = query;

        string wanted = Environment.GetEnvironmentVariable("SG_ROOT_FAMILY") ?? "";
        RootFamily? start = families.FirstOrDefault(f =>
            string.Equals(f.Key, wanted, StringComparison.OrdinalIgnoreCase));
        if (start != null) SelectFamily(start);
        else if (_selectedFamily == null && families.Count > 0) SelectFamily(families[0]);
    }

    // ------------------------------------------------------------ 左侧树苗清单

    private Border BuildFamilyCard(RootFamily family)
    {
        Border card = new()
        {
            Padding = new Thickness(10, 8, 9, 8),
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1.4),
            Margin = new Thickness(0, 0, 0, 6),
            Cursor = Cursors.Hand,
            Tag = family
        };
        card.SetResourceReference(Border.BackgroundProperty, "CardBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "SoftBorderBrush");

        Grid grid = new();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        StackPanel text = new();
        TextBlock key = new()
        {
            Text = family.Key,
            FontFamily = new FontFamily("Bahnschrift, Microsoft YaHei UI"),
            FontSize = 16,
            FontWeight = FontWeights.Bold
        };
        key.SetResourceReference(TextBlock.ForegroundProperty, "InkBrush");
        TextBlock meaning = new()
        {
            Text = family.Meaning,
            FontSize = 11,
            Margin = new Thickness(0, 2, 0, 0)
        };
        meaning.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        text.Children.Add(key);
        text.Children.Add(meaning);

        TextBlock kind = new()
        {
            Text = family.Kind,
            FontSize = 10,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0)
        };
        kind.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        Grid.SetColumn(kind, 1);

        grid.Children.Add(text);
        grid.Children.Add(kind);
        card.Child = grid;
        card.MouseLeftButtonUp += FamilyCard_Click;
        return card;
    }

    private void FamilyCard_Click(object sender, MouseButtonEventArgs e)
    {
        if (!(sender is Border card) || !(card.Tag is RootFamily family)) return;
        SelectFamily(family);
    }

    private void KindFilter_Checked(object sender, RoutedEventArgs e)
    {
        if (_familyCards.Count == 0) return;
        _kindFilter = (sender as RadioButton)?.Tag as string ?? "全部";
        ApplyKindFilter(_kindFilter);
    }

    private void TreeSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        bool hasText = !string.IsNullOrWhiteSpace(TreeSearchBox.Text);
        TreeSearchHint.Visibility = hasText ? Visibility.Collapsed : Visibility.Visible;
        if (_familyCards.Count == 0) return;
        ApplyKindFilter(_kindFilter);
    }

    private void ApplyKindFilter(string kind)
    {
        List<RootFamily> visible = string.Equals(kind, "全部", StringComparison.Ordinal)
            ? _allFamilies.ToList()
            : _allFamilies.Where(f => string.Equals(f.Kind, kind, StringComparison.Ordinal)).ToList();

        string query = TreeSearchBox.Text.Trim();
        if (query.Length > 0)
        {
            visible = visible.Where(f =>
                f.Key.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                f.Meaning.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                f.Words.Any(w => w.Word.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                                 w.Meaning.Contains(query, StringComparison.OrdinalIgnoreCase)))
                .ToList();
        }

        FamilyPanel.Children.Clear();
        foreach (RootFamily family in visible)
        {
            (Border Card, RootFamily Family) entry = _familyCards.First(x => ReferenceEquals(x.Family, family));
            FamilyPanel.Children.Add(entry.Card);
        }

        int words = visible.Sum(f => f.Words.Count);
        if (query.Length > 0)
        {
            TreeCountText.Text = $"搜到 {visible.Count} 棵 · {words} 词";
        }
        else
        {
            TreeCountText.Text = string.Equals(kind, "全部", StringComparison.Ordinal)
                ? $"{visible.Count} 棵 · {words} 词"
                : $"{kind} {visible.Count} 棵 · {words} 词";
        }

        if (visible.Count == 0)
        {
            _selectedFamily = null;
            _selectedWord = null;
            _selectedWordCard = null;
            TreeCanvas.Children.Clear();
            DetailCard.Visibility = Visibility.Collapsed;
            FamilyHeader.Visibility = Visibility.Collapsed;
            EmptyPanel.Visibility = Visibility.Visible;
            return;
        }

        FamilyHeader.Visibility = Visibility.Visible;
        EmptyPanel.Visibility = Visibility.Collapsed;
        if (_selectedFamily == null || !visible.Contains(_selectedFamily))
        {
            SelectFamily(visible[0]);
        }
    }

    private void SelectFamily(RootFamily family)
    {
        _selectedFamily = family;
        _selectedWord = null;
        _selectedWordCard = null;
        DetailCard.Visibility = Visibility.Collapsed;

        foreach ((Border card, RootFamily item) in _familyCards)
        {
            bool selected = ReferenceEquals(item, family);
            card.SetResourceReference(Border.BackgroundProperty, selected ? "LimeFillBrush" : "CardBrush");
            card.SetResourceReference(Border.BorderBrushProperty, selected ? "CoralBrush" : "SoftBorderBrush");
            card.BorderThickness = new Thickness(selected ? 2.0 : 1.4);
            if (selected) card.BringIntoView();
        }

        FamilyKindText.Text = family.Kind;
        FamilyCountText.Text = $"{family.Words.Count} 个同族词 · 先认根，再记词";
        FamilyKeyText.Text = family.Key;
        FamilyMeaningText.Text = family.Meaning;
        FamilyNoteText.Text = family.Note;
        BuildTree(family);
    }

    // ------------------------------------------------------------ 中间那棵树

    private void BuildTree(RootFamily family)
    {
        TreeCanvas.Children.Clear();
        _wordCards.Clear();

        double count = family.Words.Count;
        double cardHeight = 48;
        double step = 56;
        double totalHeight = count * step - 8;
        double startY = (CanvasHeight - totalHeight) / 2;
        double trunkX = 342;
        double wordX = 456;
        double rootCenterY = CanvasHeight / 2;

        // 根部的柔光，让「树干」不是悬空的
        Ellipse halo = new()
        {
            Width = 330,
            Height = 300,
            Opacity = 0.32,
            IsHitTestVisible = false
        };
        halo.SetResourceReference(Shape.FillProperty, "LimeFillBrush");
        Canvas.SetLeft(halo, -28);
        Canvas.SetTop(halo, rootCenterY - 150);
        TreeCanvas.Children.Add(halo);

        // 树干：先从根卡片接到树干，再竖着贯穿所有叶子
        double firstY = startY + cardHeight / 2;
        double lastY = startY + (count - 1) * step + cardHeight / 2;
        AddCurve(new Point(250, rootCenterY), new Point(trunkX, rootCenterY),
            new Point(282, rootCenterY), new Point(310, rootCenterY), 4.2);
        AddLine(new Point(trunkX, firstY), new Point(trunkX, lastY), 4.2);

        for (int i = 0; i < family.Words.Count; i++)
        {
            RootWord word = family.Words[i];
            double cy = startY + i * step + cardHeight / 2;

            AddCurve(new Point(trunkX, cy), new Point(wordX, cy),
                new Point(trunkX + 36, cy), new Point(wordX - 42, cy), 2.6);
            AddJunction(new Point(trunkX, cy));

            Border card = BuildWordCard(word, i + 1);
            Canvas.SetLeft(card, wordX);
            Canvas.SetTop(card, cy - cardHeight / 2);
            TreeCanvas.Children.Add(card);
            _wordCards.Add((card, word));
        }

        Border root = BuildRootCard(family);
        Canvas.SetLeft(root, 20);
        Canvas.SetTop(root, rootCenterY - 75);
        TreeCanvas.Children.Add(root);
    }

    private Border BuildRootCard(RootFamily family)
    {
        Border root = new()
        {
            Width = 220,
            Height = 150,
            CornerRadius = new CornerRadius(18),
            BorderThickness = new Thickness(2.6),
            Padding = new Thickness(12)
        };
        root.SetResourceReference(Border.BackgroundProperty, "CardBrush");
        root.SetResourceReference(Border.BorderBrushProperty, "LimeDarkBrush");
        root.Background = GlassCardBrush;

        StackPanel stack = new()
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        TextBlock kind = new()
        {
            Text = family.Kind,
            FontSize = 10.5,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        kind.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        TextBlock key = new()
        {
            Text = family.Key,
            FontFamily = new FontFamily("Bahnschrift, Microsoft YaHei UI"),
            FontSize = 40,
            FontWeight = FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 2, 0, 0)
        };
        key.SetResourceReference(TextBlock.ForegroundProperty, "CoralBrush");
        TextBlock meaning = new()
        {
            Text = family.Meaning,
            FontSize = 13.5,
            FontWeight = FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        meaning.SetResourceReference(TextBlock.ForegroundProperty, "InkBrush");
        TextBlock leaf = new()
        {
            Text = "根",
            FontSize = 10,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 7, 0, 0)
        };
        leaf.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");

        stack.Children.Add(kind);
        stack.Children.Add(key);
        stack.Children.Add(meaning);
        stack.Children.Add(leaf);
        root.Child = stack;
        return root;
    }

    private Border BuildWordCard(RootWord word, int number)
    {
        Border card = new()
        {
            Width = 376,
            Height = 48,
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1.4),
            Cursor = Cursors.Hand,
            Tag = word,
            Padding = new Thickness(12, 4, 11, 4)
        };
        card.SetResourceReference(Border.BorderBrushProperty, "SoftBorderBrush");
        card.Background = GlassCardBrush;
        card.Effect = new DropShadowEffect
        {
            Color = Color.FromRgb(111, 137, 78),
            BlurRadius = 9,
            ShadowDepth = 1,
            Opacity = 0.12
        };
        card.MouseLeftButtonUp += WordCard_Click;
        card.MouseEnter += WordCard_Enter;
        card.MouseLeave += WordCard_Leave;

        Grid grid = new();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // 叶子节点：一个小圆点 + 序号
        Grid dot = new() { Width = 24, Height = 24, VerticalAlignment = VerticalAlignment.Center };
        Ellipse circle = new() { Width = 20, Height = 20, Opacity = 0.9 };
        circle.SetResourceReference(Shape.FillProperty, "LimeFillBrush");
        circle.SetResourceReference(Shape.StrokeProperty, "LimeDarkBrush");
        circle.StrokeThickness = 1.2;
        TextBlock num = new()
        {
            Text = number.ToString(),
            FontSize = 9.5,
            FontWeight = FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        num.SetResourceReference(TextBlock.ForegroundProperty, "InkBrush");
        dot.Children.Add(circle);
        dot.Children.Add(num);
        grid.Children.Add(dot);

        StackPanel text = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 0, 0) };
        TextBlock wordText = new()
        {
            FontFamily = new FontFamily("Bahnschrift, Microsoft YaHei UI"),
            FontSize = 16,
            FontWeight = FontWeights.Bold
        };
        foreach (Run run in BuildWordRuns(word)) wordText.Inlines.Add(run);
        TextBlock meaning = new()
        {
            Text = word.Meaning,
            FontSize = 11.5,
            Margin = new Thickness(0, 1, 0, 0)
        };
        meaning.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        text.Children.Add(wordText);
        text.Children.Add(meaning);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        TextBlock speaker = new()
        {
            Text = "🔊",
            FontSize = 14,
            Opacity = 0.45,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0)
        };
        Grid.SetColumn(speaker, 2);
        grid.Children.Add(speaker);

        card.Child = grid;
        return card;
    }

    private static IEnumerable<Run> BuildWordRuns(RootWord word)
    {
        string text = word.Word;
        string highlight = word.Highlight;
        int index = string.IsNullOrEmpty(highlight)
            ? -1
            : text.IndexOf(highlight, StringComparison.OrdinalIgnoreCase);

        if (index < 0)
        {
            Run whole = new(text);
            whole.SetResourceReference(TextElement.ForegroundProperty, "InkBrush");
            yield return whole;
            yield break;
        }

        if (index > 0)
        {
            Run before = new(text[..index]);
            before.SetResourceReference(TextElement.ForegroundProperty, "InkBrush");
            yield return before;
        }

        Run hit = new(text.Substring(index, highlight.Length));
        hit.SetResourceReference(TextElement.ForegroundProperty, "CoralBrush");
        yield return hit;

        if (index + highlight.Length < text.Length)
        {
            Run after = new(text[(index + highlight.Length)..]);
            after.SetResourceReference(TextElement.ForegroundProperty, "InkBrush");
            yield return after;
        }
    }

    // ------------------------------------------------------------ 线条

    private void AddLine(Point from, Point to, double thickness)
    {
        Line line = new()
        {
            X1 = from.X,
            Y1 = from.Y,
            X2 = to.X,
            Y2 = to.Y,
            StrokeThickness = thickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            IsHitTestVisible = false
        };
        line.SetResourceReference(Shape.StrokeProperty, "LimeDarkBrush");
        TreeCanvas.Children.Add(line);
    }

    private void AddCurve(Point from, Point to, Point control1, Point control2, double thickness)
    {
        PathFigure figure = new()
        {
            StartPoint = from,
            IsClosed = false
        };
        figure.Segments.Add(new BezierSegment(control1, control2, to, isStroked: true));

        PathGeometry geometry = new();
        geometry.Figures.Add(figure);

        Path path = new()
        {
            Data = geometry,
            StrokeThickness = thickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            IsHitTestVisible = false
        };
        path.SetResourceReference(Shape.StrokeProperty, "LimeDarkBrush");
        TreeCanvas.Children.Add(path);
    }

    private void AddJunction(Point point)
    {
        Ellipse dot = new()
        {
            Width = 8,
            Height = 8,
            Fill = Brushes.White,
            StrokeThickness = 2,
            IsHitTestVisible = false
        };
        dot.SetResourceReference(Shape.StrokeProperty, "LimeDarkBrush");
        Canvas.SetLeft(dot, point.X - 4);
        Canvas.SetTop(dot, point.Y - 4);
        TreeCanvas.Children.Add(dot);
    }

    // ------------------------------------------------------------ 叶子交互

    private void WordCard_Enter(object sender, MouseEventArgs e)
    {
        if (sender is Border card && !ReferenceEquals(card, _selectedWordCard))
        {
            card.SetResourceReference(Border.BorderBrushProperty, "LimeDarkBrush");
            card.BorderThickness = new Thickness(2.0);
        }
    }

    private void WordCard_Leave(object sender, MouseEventArgs e)
    {
        if (sender is Border card && !ReferenceEquals(card, _selectedWordCard))
        {
            card.SetResourceReference(Border.BorderBrushProperty, "SoftBorderBrush");
            card.BorderThickness = new Thickness(1.4);
        }
    }

    private void WordCard_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is Border card && card.Tag is RootWord word)
        {
            SelectWordCard(card, word, speak: true);
        }
    }

    /// <summary>给截图 / 冒烟测试用：直接打开第一片叶子。</summary>
    public void OpenFirstWord()
    {
        if (_wordCards.Count == 0) return;
        (Border card, RootWord word) = _wordCards[0];
        SelectWordCard(card, word, speak: false);
    }

    private void SelectWordCard(Border card, RootWord word, bool speak)
    {
        if (_selectedWordCard != null)
        {
            _selectedWordCard.SetResourceReference(Border.BorderBrushProperty, "SoftBorderBrush");
            _selectedWordCard.BorderThickness = new Thickness(1.4);
        }
        _selectedWordCard = card;
        card.SetResourceReference(Border.BorderBrushProperty, "CoralBrush");
        card.BorderThickness = new Thickness(2.2);

        _selectedWord = word;
        ShowDetail(word);
        if (speak) SpeechService.TrySpeak(word.Word);
    }

    private void ShowDetail(RootWord word)
    {
        DetailWord.Text = word.Word;
        string phonetic = Lexicon.GetPhonetic(word.Word);
        DetailPhonetic.Text = string.IsNullOrWhiteSpace(phonetic) ? "" : phonetic;
        DetailMeaning.Text = word.Meaning;
        DetailFormula.Text = word.Formula;

        (string En, string Zh)? example = FindExample(word.Word);
        if (example is { } pair)
        {
            DetailExample.Text = "例：" + pair.En;
            DetailExampleCn.Text = pair.Zh;
            DetailExampleCn.Visibility = string.IsNullOrWhiteSpace(pair.Zh)
                ? Visibility.Collapsed
                : Visibility.Visible;
        }
        else
        {
            DetailExample.Text = "这个词暂时没在句库里找到例句；先听发音，把拆解公式读两遍。";
            DetailExampleCn.Text = "";
            DetailExampleCn.Visibility = Visibility.Collapsed;
        }

        DetailCard.Visibility = Visibility.Visible;
    }

    private static (string En, string Zh)? FindExample(string word)
    {
        WordExtra? extra = WordExtras.Get(word);
        if (extra != null && extra.Sentences.Count > 0)
        {
            return extra.Sentences[0];
        }

        SentenceRef? sentence = SentenceIndex.SentencesFor(word.ToLowerInvariant(), 1).FirstOrDefault();
        if (sentence != null)
        {
            return (sentence.Text, sentence.Chinese);
        }

        return null;
    }

    private void DetailSpeak_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedWord != null) SpeechService.TrySpeak(_selectedWord.Word);
    }
}
