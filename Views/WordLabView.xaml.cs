using System.Diagnostics;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace SentenceGym.Views;

/// <summary>
/// 自由练习台：把外部素材（B 站评论、网页句子……）粘进来，
/// 拆成单词在画布上拖着重排，或者直接在下面打字，边打边对比。
/// </summary>
public sealed partial class WordLabView : UserControl
{
    private readonly MainWindow _shell;

    private readonly List<Tile> _tiles = new();
    private Tile? _drag;
    private Point _dragOffset;

    private readonly List<Button> _bankChips = new();
    private readonly List<LineChip> _lineChips = new();

    private sealed class LineChip
    {
        public Border Root { get; init; } = null!;
        public string Word { get; init; } = "";
        public int Index { get; init; }
    }

    private sealed class Tile
    {
        public Border Root { get; init; } = null!;
        public string Word { get; init; } = "";
        public int Index { get; init; }
    }

    public WordLabView(MainWindow shell)
    {
        InitializeComponent();
        _shell = shell;
        Loaded += (_, _) => RefreshTargetHint();
    }

    public string CurrentSentence => Target;

    /// <summary>工作台切换时把同一句带进来，并自动拆成单词。</summary>
    public void UseSentence(string sentence)
    {
        if (string.IsNullOrWhiteSpace(sentence)) return;
        string text = sentence.Trim();
        SrcBox.Text = text;
        RefBox.Text = text;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            string target = Target;
            if (target.Length > 0) BuildTiles(target);
        }), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    // ---------------------------------------------------------------- 素材

    private string Target
    {
        get
        {
            string reference = RefBox.Text.Trim();
            if (reference.Length > 0) return reference;

            return PickEnglishSentence(SrcBox.Text);
        }
    }

    /// <summary>从整段素材里挑一句最适合练的英文：优先最长的、像完整句子的一条。</summary>
    private static string PickEnglishSentence(string source)
    {
        string flat = Regex.Replace(source, @"\s+", " ").Trim();
        if (flat.Length == 0) return "";

        var sentences = Regex.Split(flat, @"(?<=[.!?])\s+")
            .Select(s => s.Trim())
            .Where(s => s.Length > 0 && LatinRatio(s) >= 0.6 && Words(s).Count >= 3)
            .OrderByDescending(s => s.Length)
            .ToList();

        if (sentences.Count > 0)
        {
            string best = sentences[0];
            return best.Length > 160 ? best[..160].Trim() : best;
        }

        // 没有完整句子就退一步：挑最长的英文行
        var lines = source.Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.Length >= 8 && LatinRatio(l) >= 0.55)
            .OrderByDescending(l => l.Length)
            .ToList();
        return lines.FirstOrDefault() ?? "";
    }

    private static double LatinRatio(string text)
    {
        int letters = text.Count(char.IsLetter);
        if (letters == 0) return 0;
        int latin = text.Count(c => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z'));
        return (double)latin / letters;
    }

    private void SrcBox_TextChanged(object sender, TextChangedEventArgs e) => RefreshTargetHint();

    private void RefBox_TextChanged(object sender, TextChangedEventArgs e) => RefreshTargetHint();

    private void RefreshTargetHint()
    {
        string target = Target;
        if (target.Length == 0)
        {
            SourceMsg.Text = "还没找到英文：粘一段英文，或者在最下面填一句参考英文。";
            TargetText.Text = "";
            return;
        }

        SourceMsg.Text = $"目标句：{target.Length} 个字符 · {Words(target).Count} 个单词";
        RenderTarget(null);
    }

    private void BuildTiles_Click(object sender, RoutedEventArgs e)
    {
        string target = Target;
        if (target.Length == 0)
        {
            SourceMsg.Text = "还没有英文原文，先粘一段，或在「参考英文」里写一句。";
            return;
        }

        BuildTiles(target);
        TypeBox.Text = "";
        PuzzleMsg.Text = "";
        RenderTarget("");
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        SrcBox.Text = "";
        RefBox.Text = "";
        UrlBox.Text = "";
        TypeBox.Text = "";
        PuzzleCanvas.Children.Clear();
        _tiles.Clear();
        WordBank.Children.Clear();
        _bankChips.Clear();
        LinePanel.Children.Clear();
        _lineChips.Clear();
        PuzzleEmpty.Visibility = Visibility.Visible;
        PuzzleMsg.Text = "";
        TargetText.Text = "";
        DiffText.Text = "";
        SourceMsg.Text = "";
    }

    // ---------------------------------------------------------------- 拼单词

    private static List<string> Words(string text) =>
        Regex.Split(text.Trim(), @"\s+").Where(w => w.Length > 0).ToList();

    private void BuildTiles(string target)
    {
        PuzzleCanvas.Children.Clear();
        _tiles.Clear();
        PuzzleEmpty.Visibility = Visibility.Collapsed;

        var words = Words(target);
        for (int i = 0; i < words.Count; i++)
        {
            var text = new TextBlock
            {
                Text = words[i],
                FontSize = 17,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("InkBrush")
            };

            var root = new Border
            {
                Background = (Brush)FindResource("CardBrush"),
                BorderBrush = (Brush)FindResource("InkBrush"),
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(12, 6, 12, 8),
                Child = text,
                Cursor = Cursors.Hand,
                Tag = i
            };
            root.MouseLeftButtonDown += Tile_MouseDown;
            root.MouseMove += Tile_MouseMove;
            root.MouseLeftButtonUp += Tile_MouseUp;

            PuzzleCanvas.Children.Add(root);
            _tiles.Add(new Tile { Root = root, Word = words[i], Index = i });
        }

        BuildBank(words);

        Dispatcher.BeginInvoke(new Action(Scatter), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    // ---------------------------------------------------------------- 点选组句

    private void BuildBank(List<string> words)
    {
        WordBank.Children.Clear();
        _bankChips.Clear();
        ClearLine();

        var shuffled = Enumerable.Range(0, words.Count).OrderBy(_ => Random.Shared.Next()).ToList();
        foreach (int index in shuffled)
        {
            string word = words[index];
            var chip = new Button
            {
                Content = word,
                Style = (Style)FindResource("SmallGhostButton"),
                Background = (Brush)FindResource("CardBrush"),
                Padding = new Thickness(11, 4, 11, 5),
                MinHeight = 32,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 7, 7),
                Tag = index
            };
            int capturedIndex = index;
            chip.Click += (_, _) => AddToLine(capturedIndex, word, chip);
            WordBank.Children.Add(chip);
            _bankChips.Add(chip);
        }
    }

    private void AddToLine(int index, string word, Button bankChip)
    {
        bankChip.Opacity = 0.28;
        bankChip.IsHitTestVisible = false;

        var text = new TextBlock
        {
            Text = word,
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("InkBrush")
        };
        var chip = new Border
        {
            Background = (Brush)FindResource("CardBrush"),
            BorderBrush = (Brush)FindResource("SoftBorderBrush"),
            BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 5, 10, 6),
            Margin = new Thickness(0, 0, 7, 7),
            Child = text,
            Cursor = Cursors.Hand
        };
        var lineChip = new LineChip { Root = chip, Word = word, Index = index };
        chip.MouseLeftButtonUp += (_, e) =>
        {
            LinePanel.Children.Remove(chip);
            _lineChips.Remove(lineChip);
            bankChip.Opacity = 1;
            bankChip.IsHitTestVisible = true;
            LineMsg.Text = "";
            e.Handled = true;
        };

        LinePanel.Children.Add(chip);
        _lineChips.Add(lineChip);
        LineMsg.Text = "";
    }

    private void ClearLine()
    {
        LinePanel.Children.Clear();
        _lineChips.Clear();
        foreach (var chip in _bankChips)
        {
            chip.Opacity = 1;
            chip.IsHitTestVisible = true;
            chip.BorderBrush = (Brush)FindResource("SoftBorderBrush");
            chip.BorderThickness = new Thickness(1.5);
        }
        LineMsg.Text = "";
    }

    private void ClearLine_Click(object sender, RoutedEventArgs e) => ClearLine();

    private void CheckLine_Click(object sender, RoutedEventArgs e)
    {
        string target = Target;
        if (target.Length == 0)
        {
            LineMsg.Text = "还没有目标句。";
            return;
        }

        var targetWords = Words(target).Select(Normalize).ToList();
        int correct = 0;

        for (int i = 0; i < _lineChips.Count; i++)
        {
            bool ok = i < targetWords.Count && Normalize(_lineChips[i].Word) == targetWords[i];
            if (ok) correct++;
            _lineChips[i].Root.BorderBrush = new SolidColorBrush(ok
                ? Color.FromRgb(0x3F, 0x8F, 0x5A)
                : Color.FromRgb(0xC0, 0x55, 0x3F));
            _lineChips[i].Root.BorderThickness = new Thickness(ok ? 1.5 : 2.5);
        }

        if (_lineChips.Count == 0)
        {
            LineMsg.Text = "先点词，把句子拼出来。";
            return;
        }

        LineMsg.Text = correct == targetWords.Count && _lineChips.Count == targetWords.Count
            ? "✓ 顺序正确"
            : $"对了 {correct}/{targetWords.Count} 个词" + (_lineChips.Count > targetWords.Count ? "（词多了）" : "");
    }

    private void Scatter()
    {
        if (_tiles.Count == 0) return;
        double width = PuzzleCanvas.ActualWidth > 80 ? PuzzleCanvas.ActualWidth : PuzzleHost.ActualWidth - 2;
        double height = PuzzleCanvas.ActualHeight > 80 ? PuzzleCanvas.ActualHeight : PuzzleHost.ActualHeight - 2;
        if (width < 100 || height < 100) return;

        var placed = new List<Rect>();
        var random = Random.Shared;

        foreach (var tile in _tiles)
        {
            tile.Root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double w = Math.Max(44, Math.Min(238, tile.Root.DesiredSize.Width));
            double h = Math.Max(34, tile.Root.DesiredSize.Height);

            Rect chosen = default;
            bool found = false;
            for (int attempt = 0; attempt < 260; attempt++)
            {
                double x = random.NextDouble() * Math.Max(1, width - w - 12) + 6;
                double y = random.NextDouble() * Math.Max(1, height - h - 12) + 6;
                var rect = new Rect(x, y, w, h);
                if (placed.All(p => { var q = p; q.Inflate(8, 6); return !q.IntersectsWith(rect); }))
                {
                    chosen = rect;
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                chosen = new Rect(12 + (placed.Count % 4) * (w + 8), 12 + (placed.Count % 3) * 54, w, h);
            }

            Canvas.SetLeft(tile.Root, chosen.X);
            Canvas.SetTop(tile.Root, chosen.Y);
            placed.Add(chosen);
            Panel.SetZIndex(tile.Root, 0);
        }
    }

    private void Tile_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border root) return;
        var tile = _tiles.FirstOrDefault(t => t.Root == root);
        if (tile == null) return;

        _drag = tile;
        Point pt = e.GetPosition(PuzzleCanvas);
        _dragOffset = new Point(pt.X - Canvas.GetLeft(root), pt.Y - Canvas.GetTop(root));
        Panel.SetZIndex(root, 500);
        root.CaptureMouse();
        e.Handled = true;
    }

    private void Tile_MouseMove(object sender, MouseEventArgs e)
    {
        if (_drag == null || e.LeftButton != MouseButtonState.Pressed) return;
        if (sender is not Border root || root != _drag.Root) return;

        Point pt = e.GetPosition(PuzzleCanvas);
        double maxX = Math.Max(0, PuzzleCanvas.ActualWidth - root.ActualWidth);
        double maxY = Math.Max(0, PuzzleCanvas.ActualHeight - root.ActualHeight);
        Canvas.SetLeft(root, Math.Clamp(pt.X - _dragOffset.X, 0, maxX));
        Canvas.SetTop(root, Math.Clamp(pt.Y - _dragOffset.Y, 0, maxY));
    }

    private void Tile_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_drag == null) return;
        _drag.Root.ReleaseMouseCapture();
        Panel.SetZIndex(_drag.Root, 0);
        _drag = null;
    }

    private List<Tile> ReadingOrder()
    {
        var rows = new List<List<Tile>>();
        double rowTop = double.NaN;

        foreach (var tile in _tiles.OrderBy(t => Canvas.GetTop(t.Root)))
        {
            double top = Canvas.GetTop(tile.Root);
            if (double.IsNaN(rowTop) || Math.Abs(top - rowTop) > 34)
            {
                rows.Add(new List<Tile>());
                rowTop = top;
            }
            rows[^1].Add(tile);
        }

        return rows.SelectMany(r => r.OrderBy(t => Canvas.GetLeft(t.Root))).ToList();
    }

    private void CheckPuzzle_Click(object sender, RoutedEventArgs e)
    {
        if (_tiles.Count == 0)
        {
            PuzzleMsg.Text = "先「拆成单词」再来。";
            return;
        }

        var ordered = ReadingOrder();
        int correct = 0;
        for (int i = 0; i < ordered.Count; i++)
        {
            bool ok = ordered[i].Index == i;
            if (ok) correct++;
            ordered[i].Root.BorderBrush = new SolidColorBrush(ok
                ? Color.FromRgb(0x3F, 0x8F, 0x5A)
                : Color.FromRgb(0xC0, 0x55, 0x3F));
            ordered[i].Root.BorderThickness = new Thickness(ok ? 1.5 : 2.5);
        }

        if (correct == ordered.Count)
        {
            Neaten();
            PuzzleMsg.Text = "✓ 顺序正确，这句话拼出来了";
        }
        else
        {
            PuzzleMsg.Text = $"顺序对了 {correct}/{ordered.Count}，红框是位置不对的词";
        }
    }

    /// <summary>拼对之后把词按原句排成整齐的一行，给一个“拼好了”的收尾。</summary>
    private void Neaten()
    {
        double width = PuzzleCanvas.ActualWidth > 80 ? PuzzleCanvas.ActualWidth : PuzzleHost.ActualWidth - 2;
        double x = 12, y = 14, rowHeight = 0;

        foreach (var tile in _tiles.OrderBy(t => t.Index))
        {
            tile.Root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double w = tile.Root.DesiredSize.Width;
            double h = tile.Root.DesiredSize.Height;
            if (x + w > width - 12 && x > 12)
            {
                x = 12;
                y += rowHeight + 10;
                rowHeight = 0;
            }
            Canvas.SetLeft(tile.Root, x);
            Canvas.SetTop(tile.Root, y);
            x += w + 9;
            rowHeight = Math.Max(rowHeight, h);
        }
    }

    private void ShufflePuzzle_Click(object sender, RoutedEventArgs e)
    {
        if (_tiles.Count == 0) return;
        PuzzleMsg.Text = "";
        foreach (var tile in _tiles)
        {
            tile.Root.BorderBrush = (Brush)FindResource("InkBrush");
            tile.Root.BorderThickness = new Thickness(1.5);
        }
        Scatter();
    }

    // ---------------------------------------------------------------- 边打边比

    private void TypeBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        RenderTarget(TypeBox.Text);
    }

    private static string Normalize(string text)
    {
        var words = Regex.Matches(text.ToLowerInvariant(), "[a-z0-9']+");
        return string.Join(" ", words.Select(m => m.Value));
    }

    private void RenderTarget(string? typed)
    {
        if (typed != null && typed.Trim().Length == 0) typed = null;

        string target = Target;
        TargetText.Inlines.Clear();
        if (target.Length == 0)
        {
            DiffText.Text = "";
            return;
        }

        var targetWords = Words(target);
        string[] typedWords = typed == null ? Array.Empty<string>() : Normalize(typed).Split(' ', StringSplitOptions.RemoveEmptyEntries);

        var typedBrush = (Brush)FindResource("SuccessBrush");
        var mutedBrush = (Brush)FindResource("MutedBrush");
        var inkBrush = (Brush)FindResource("InkBrush");

        for (int i = 0; i < targetWords.Count; i++)
        {
            string normTarget = Normalize(targetWords[i]);
            bool matched = i < typedWords.Length && typedWords[i] == normTarget;
            Brush brush = matched ? typedBrush : (i == typedWords.Length ? inkBrush : mutedBrush);

            if (i > 0) TargetText.Inlines.Add(new Run(" "));
            TargetText.Inlines.Add(new Run(targetWords[i]) { Foreground = brush, FontWeight = matched ? FontWeights.Bold : FontWeights.Normal });
        }

        if (typed == null) { DiffText.Text = "打完会在这里逐词对比。"; return; }

        if (Normalize(typed) == Normalize(target))
        {
            DiffText.Text = "✓ 完全一致，一个词都没差。";
            return;
        }

        int firstMismatch = 0;
        while (firstMismatch < typedWords.Length && firstMismatch < targetWords.Count
               && typedWords[firstMismatch] == Normalize(targetWords[firstMismatch]))
            firstMismatch++;

        if (firstMismatch >= targetWords.Count && typedWords.Length > targetWords.Count)
            DiffText.Text = "多打了词：后面这截不需要。";
        else if (firstMismatch < targetWords.Count)
            DiffText.Text = $"第 {firstMismatch + 1} 个词对不上，应该是「{targetWords[firstMismatch]}」。";
        else
            DiffText.Text = "还差一点，继续。";
    }

    // ---------------------------------------------------------------- 网页

    private void OpenUrl_Click(object sender, RoutedEventArgs e)
    {
        string url = UrlBox.Text.Trim();
        if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            SourceMsg.Text = "先填一个 http/https 开头的网址。";
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            SourceMsg.Text = "已在浏览器打开。评论复制回来粘到上面的框里就行。";
        }
        catch
        {
            SourceMsg.Text = "打不开这个网址，检查一下链接。";
        }
    }

    private async void FetchUrl_Click(object sender, RoutedEventArgs e)
    {
        string url = UrlBox.Text.Trim();
        if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            SourceMsg.Text = "先填一个 http/https 开头的网址。";
            return;
        }

        SourceMsg.Text = "正在抓取…";
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/124 Safari/537.36");
            string html = await client.GetStringAsync(url);

            html = Regex.Replace(html, "<script[^>]*>.*?</script>", " ", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            html = Regex.Replace(html, "<style[^>]*>.*?</style>", " ", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            html = Regex.Replace(html, "<[^>]+>", "\n");
            html = System.Net.WebUtility.HtmlDecode(html);
            var lines = html.Split('\n')
                .Select(l => Regex.Replace(l, "\\s+", " ").Trim())
                .Where(l => l.Length > 0)
                .ToList();

            string text = string.Join("\n", lines.Take(80));
            SrcBox.Text = text;

            if (!text.Any(char.IsLetter))
                SourceMsg.Text = "正文没抓到：这个页面多半是动态加载的（B 站评论区就是），直接复制评论粘进来更快。";
            else
                SourceMsg.Text = "抓到正文了，可以删掉不要的行，再拆成单词。";
        }
        catch (Exception ex)
        {
            SourceMsg.Text = $"抓不到（{ex.GetType().Name}）。B 站评论区是动态加载的，直接复制评论粘贴进来就行。";
        }
    }
}
