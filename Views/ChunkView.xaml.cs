using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SentenceGym.Services;

namespace SentenceGym.Views;

/// <summary>
/// 拆句工作台：拆句默写 / 积木仓库 / 换块造句。
/// 与网页版同一套数据（Resources/chunks.json），同一套角色与骨架命名。
/// </summary>
public partial class ChunkView : UserControl
{
    private readonly MainWindow _shell;

    private List<ChunkSentence> _filtered = new();
    private ChunkSentence? _current;
    private bool _revealed = true;
    private readonly Dictionary<int, bool> _mark = new();

    private string _libRole = "all";
    private string _libQuery = "";

    private ChunkSkeleton? _buildSkeleton;
    private readonly List<ComboBox> _slotBoxes = new();
    private string _pendingTab = "split";
    private string? _pendingSentence;

    // 拼图画布
    private readonly List<PuzzlePiece> _pieces = new();
    private PuzzlePiece? _drag;
    private Point _dragOffset;

    private static readonly Dictionary<string, Color> Accent = new()
    {
        ["who"] = (Color)ColorConverter.ConvertFromString("#C9822B"),
        ["verb"] = (Color)ColorConverter.ConvertFromString("#2F6FA8"),
        ["obj"] = (Color)ColorConverter.ConvertFromString("#3F8F5A"),
        ["comp"] = (Color)ColorConverter.ConvertFromString("#7A7F87"),
        ["manner"] = (Color)ColorConverter.ConvertFromString("#8A5FA8"),
        ["place"] = (Color)ColorConverter.ConvertFromString("#2B8A86"),
        ["time"] = (Color)ColorConverter.ConvertFromString("#B8557A")
    };

    private static readonly Dictionary<string, Color> Tint = new()
    {
        ["who"] = (Color)ColorConverter.ConvertFromString("#FBF1E2"),
        ["verb"] = (Color)ColorConverter.ConvertFromString("#E9F1F9"),
        ["obj"] = (Color)ColorConverter.ConvertFromString("#EAF5EE"),
        ["comp"] = (Color)ColorConverter.ConvertFromString("#F0F1F3"),
        ["manner"] = (Color)ColorConverter.ConvertFromString("#F3EDF9"),
        ["place"] = (Color)ColorConverter.ConvertFromString("#E8F4F4"),
        ["time"] = (Color)ColorConverter.ConvertFromString("#FAECF2")
    };

    public ChunkView(MainWindow shell)
    {
        InitializeComponent();
        _shell = shell;
        Loaded += (_, _) =>
        {
            Init();
            if (_pendingSentence is { Length: > 0 } pending)
            {
                _pendingSentence = null;
                ApplySentence(pending);
            }
        };
    }

    public string CurrentSentence => _current?.En ?? "";

    /// <summary>把工作台里当前这句带进来；库里有就选中，没有就临时按单词拆。</summary>
    public void UseSentence(string sentence)
    {
        if (string.IsNullOrWhiteSpace(sentence)) return;
        string text = sentence.Trim();
        if (!IsLoaded)
        {
            _pendingSentence = text;
            return;
        }
        ApplySentence(text);
    }

    private void ApplySentence(string text)
    {
        var match = ChunkStore.All.FirstOrDefault(s => Normalize(s.En) == Normalize(text));
        if (match != null)
        {
            _current = match;
            _revealed = true;
            _mark.Clear();
            if (!_filtered.Contains(match))
            {
                DeckBox.SelectedIndex = 0;
                SearchBox.Text = "";
                OnlyStructBox.IsChecked = false;
            }
            SentenceList.SelectedItem = match;
            RenderSentence();
            return;
        }

        string[] words = Regex.Split(text.Trim(), @"\s+").Where(w => w.Length > 0).ToArray();
        _current = new ChunkSentence
        {
            En = text.Trim(),
            Zh = "外部句子",
            Deck = "external",
            DeckTitle = "临时句子",
            Sk = "external",
            Chunks = words.Select(w => new ChunkPart { Text = w, Role = "" }).ToList()
        };
        _revealed = true;
        _mark.Clear();
        RenderSentence();
    }

    private void Init()
    {
        if (!ChunkStore.Available)
        {
            StatsText.Text = "还没有拆句数据：先运行 pipeline/chunk_all.py 与 gen_chunks_resource.py。";
            return;
        }

        var stats = ChunkStore.Data.Stats;
        StatsText.Text = $"共 {stats.total} 句 · 已切块 {stats.structured} · 整句练 {stats.complex} · " +
                         $"骨架 {stats.skeletons} 类 · 积木 {stats.blocks} 块";

        // 课程下拉
        DeckBox.Items.Clear();
        DeckBox.Items.Add(new ComboBoxItem { Content = $"全部课程（{ChunkStore.All.Count} 句）", Tag = "all" });
        foreach (var group in ChunkStore.All.GroupBy(s => s.Deck).OrderBy(g => g.Key))
        {
            DeckBox.Items.Add(new ComboBoxItem
            {
                Content = $"{group.First().DeckTitle}（{group.Count()} 句）",
                Tag = group.Key
            });
        }
        DeckBox.SelectedIndex = 0;

        BuildSkeletonList();
        RebuildList();
        BuildLibFilters();
        RenderLib();

        // 默认停在拆句页（页面重建或被外部跳转后都从这个状态开始）
        ShowTab(_pendingTab);
    }

    // ===== 视图切换 =====
    /// <summary>供外部（截图/导航）直接落到某个玩法页。</summary>
    public void ShowTab(string tab)
    {
        _pendingTab = tab;
        RadioButton target = tab == "lib" ? TabLib : tab == "build" ? TabBuild : TabSplit;
        TabSplit.IsChecked = target == TabSplit;
        TabLib.IsChecked = target == TabLib;
        TabBuild.IsChecked = target == TabBuild;
        Tab_Click(target, new RoutedEventArgs());
    }

    private void Tab_Click(object sender, RoutedEventArgs e)
    {
        string tag = (sender as RadioButton)?.Tag as string ?? "split";
        TabSplit.IsChecked = tag == "split";
        TabLib.IsChecked = tag == "lib";
        TabBuild.IsChecked = tag == "build";
        PanelSplit.Visibility = tag == "split" ? Visibility.Visible : Visibility.Collapsed;
        PanelLib.Visibility = tag == "lib" ? Visibility.Visible : Visibility.Collapsed;
        PanelBuild.Visibility = tag == "build" ? Visibility.Visible : Visibility.Collapsed;
    }

    // ===== ① 拆句 =====
    private void RebuildList()
    {
        string deck = (DeckBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "all";
        string q = SearchBox.Text.Trim().ToLowerInvariant();
        bool only = OnlyStructBox.IsChecked == true;

        _filtered = ChunkStore.All.Where(s =>
            (deck == "all" || s.Deck == deck) &&
            (!only || s.Structured) &&
            (q.Length == 0 || (s.En + " " + s.Zh).ToLowerInvariant().Contains(q)))
            .ToList();

        SentenceList.ItemsSource = _filtered;
        if (_filtered.Count == 0) { _current = null; RenderSentence(); return; }
        SentenceList.SelectedIndex = 0;
    }

    private void DeckBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || DeckBox.SelectedIndex < 0) return;
        RebuildList();
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsLoaded) return;
        RebuildList();
    }

    private void OnlyStruct_Click(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        RebuildList();
    }

    private void SentenceList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SentenceList.SelectedItem is not ChunkSentence s) return;
        _current = s;
        _revealed = true;
        _mark.Clear();
        RenderSentence();
    }

    private void RenderSentence()
    {
        DictPanel.Children.Clear();
        SiblingPanel.Children.Clear();
        WholeMsg.Text = "";
        WholeBox.Text = "";
        WholeBox.BorderBrush = (Brush)FindResource("InkBrush");
        PuzzleMsg.Text = "";
        _pieces.Clear();
        PuzzleCanvas.Children.Clear();
        PuzzleEmpty.Visibility = Visibility.Collapsed;

        if (_current == null)
        {
            ZhText.Text = "";
            SubText.Text = "没有匹配的句子";
            SkeletonText.Text = "";
            DictationSection.Visibility = Visibility.Collapsed;
            PuzzleHint.Text = "";
            return;
        }

        var s = _current;
        ZhText.Text = s.Zh;
        SubText.Text = $"{s.DeckTitle} · {s.En}";

        if (!s.Structured)
        {
            PuzzleEmpty.Text = "这句带从句或并列结构，按整句练，不切块。";
            PuzzleEmpty.Visibility = Visibility.Visible;
            PuzzleHint.Text = "复合句：不拆块";
            SkeletonText.Text = "骨架：复合句（整句）";
            DictationSection.Visibility = Visibility.Collapsed;
        }
        else
        {
            BuildPuzzle(s);
            if (s.Deck == "external")
            {
                SkeletonText.Text = "骨架：外部句子 · 按单词从左到右拼";
                PuzzleHint.Text = "外部句子：拖动单词，按正常阅读顺序摆好";
            }
            else
            {
                string roles = string.Join(" · ",
                    s.Chunks.Select(c => ChunkStore.RoleName(c.Role)).Distinct());
                SkeletonText.Text = $"骨架：{roles}";
            }
            DictationSection.Visibility = Visibility.Visible;
            BuildDictation();
        }

        BuildSiblings(s);
    }

    private static Color Lighten(Color color, double amount) => Color.FromRgb(
        (byte)(color.R + (255 - color.R) * amount),
        (byte)(color.G + (255 - color.G) * amount),
        (byte)(color.B + (255 - color.B) * amount));

    // ---------------------------------------------------------------- 拼图画布

    private sealed class PuzzlePiece
    {
        public Border Root { get; init; } = null!;
        public string Word { get; init; } = "";
        public string Role { get; init; } = "";
        public int Index { get; init; }
        public double CenterX => Canvas.GetLeft(Root) + Root.ActualWidth / 2;
        public double CenterY => Canvas.GetTop(Root) + Root.ActualHeight / 2;
    }

    private void BuildPuzzle(ChunkSentence s)
    {
        _pieces.Clear();
        PuzzleCanvas.Children.Clear();

        string[] words = Regex.Split(s.En.Trim(), @"\s+");
        string[] roles = RolesForWords(s, words);

        for (int i = 0; i < words.Length; i++)
        {
            string role = roles[i];
            Color baseColor = Accent.TryGetValue(role, out Color c) ? c : Color.FromRgb(0x6F, 0x6A, 0x60);
            Color shownColor = ThemeService.IsNight ? Lighten(baseColor, 0.55) : baseColor;
            var accent = new SolidColorBrush(shownColor);
            var tint = new SolidColorBrush(shownColor) { Opacity = 0.16 };

            var text = new TextBlock
            {
                Text = _revealed ? words[i] : "▢",
                FontSize = 17,
                FontWeight = FontWeights.SemiBold,
                Foreground = _revealed ? (Brush)FindResource("InkBrush")
                                      : new SolidColorBrush(Color.FromRgb(0xC9, 0xC3, 0xB7)),
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 230
            };

            var roleLabel = new TextBlock
            {
                Text = role.Length > 0 ? ChunkStore.RoleName(role) : "词",
                FontSize = 9.5,
                Foreground = accent,
                Margin = new Thickness(0, 2, 0, 0)
            };

            var root = new Border
            {
                Background = tint,
                BorderBrush = (Brush)FindResource("InkBrush"),
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(11, 6, 11, 8),
                Child = new StackPanel { Children = { text, roleLabel } },
                Cursor = Cursors.Hand,
                Tag = i
            };
            root.MouseLeftButtonDown += Piece_MouseDown;
            root.MouseMove += Piece_MouseMove;
            root.MouseLeftButtonUp += Piece_MouseUp;

            PuzzleCanvas.Children.Add(root);
            _pieces.Add(new PuzzlePiece { Root = root, Word = words[i], Role = role, Index = i });
        }

        // 等布局算完实际宽度再撒
        Dispatcher.BeginInvoke(new Action(ScatterPieces), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>把每个单词标上它所属的意群角色，颜色沿用拆句那套，但拼的是单词。</summary>
    private static string[] RolesForWords(ChunkSentence s, string[] words)
    {
        var roles = new string[words.Length];
        int cursor = 0;
        foreach (var part in s.Chunks)
        {
            foreach (string chunkWord in Regex.Split(part.Text.Trim(), @"\s+"))
            {
                string target = NormalizeWord(chunkWord);
                while (cursor < words.Length && NormalizeWord(words[cursor]) != target) cursor++;
                if (cursor >= words.Length) break;
                roles[cursor] = part.Role;
                cursor++;
            }
        }
        return roles;
    }

    private static string NormalizeWord(string word) =>
        new string(word.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    private void ScatterPieces()
    {
        if (_pieces.Count == 0) return;
        double width = PuzzleCanvas.ActualWidth > 80 ? PuzzleCanvas.ActualWidth : PuzzleHost.ActualWidth - 2;
        double height = PuzzleCanvas.ActualHeight > 80 ? PuzzleCanvas.ActualHeight : PuzzleHost.ActualHeight - 2;
        if (width < 120 || height < 120) return;

        foreach (var piece in _pieces)
        {
            piece.Root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            piece.Root.Width = Math.Max(76, Math.Min(238, piece.Root.DesiredSize.Width));
        }

        // 随机撒开，尽量不重叠：每块试若干次位置，躲开已经放下的块
        var placed = new List<Rect>();
        var random = Random.Shared;

        foreach (var piece in _pieces)
        {
            double w = piece.Root.Width + 2;
            double h = piece.Root.ActualHeight > 0 ? piece.Root.ActualHeight : piece.Root.DesiredSize.Height;
            Rect chosen = default;
            bool found = false;

            for (int attempt = 0; attempt < 260; attempt++)
            {
                double x = random.NextDouble() * Math.Max(1, width - w - 12) + 6;
                double y = random.NextDouble() * Math.Max(1, height - h - 12) + 6;
                var rect = new Rect(x, y, w, h);
                if (placed.All(p => { var q = p; q.Inflate(10, 8); return !q.IntersectsWith(rect); }))
                {
                    chosen = rect;
                    found = true;
                    break;
                }
            }

            // 实在挤不下就贴着最后一行放，至少保证能看见
            if (!found)
            {
                chosen = new Rect(
                    12 + (placed.Count % 3) * (w + 8),
                    Math.Min(height - h - 6, 20 + (placed.Count % 2) * 96),
                    w, h);
            }

            Canvas.SetLeft(piece.Root, chosen.X);
            Canvas.SetTop(piece.Root, chosen.Y);
            placed.Add(chosen);
            Panel.SetZIndex(piece.Root, 0);
        }
    }

    private void Piece_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border root) return;
        var piece = _pieces.FirstOrDefault(p => p.Root == root);
        if (piece == null) return;

        _drag = piece;
        Point pt = e.GetPosition(PuzzleCanvas);
        _dragOffset = new Point(pt.X - Canvas.GetLeft(root), pt.Y - Canvas.GetTop(root));
        Panel.SetZIndex(root, 500);
        root.CaptureMouse();
        e.Handled = true;
    }

    private void Piece_MouseMove(object sender, MouseEventArgs e)
    {
        if (_drag == null || e.LeftButton != MouseButtonState.Pressed) return;
        if (sender is not Border root || root != _drag.Root) return;

        Point pt = e.GetPosition(PuzzleCanvas);
        double maxX = Math.Max(0, PuzzleCanvas.ActualWidth - root.ActualWidth);
        double maxY = Math.Max(0, PuzzleCanvas.ActualHeight - root.ActualHeight);
        Canvas.SetLeft(root, Math.Clamp(pt.X - _dragOffset.X, 0, maxX));
        Canvas.SetTop(root, Math.Clamp(pt.Y - _dragOffset.Y, 0, maxY));
    }

    private void Piece_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_drag == null) return;
        _drag.Root.ReleaseMouseCapture();
        Panel.SetZIndex(_drag.Root, 0);
        _drag = null;
    }

    /// <summary>按「从左到右、从上到下」排出当前积木的阅读顺序。</summary>
    private List<PuzzlePiece> ReadingOrder()
    {
        var rows = new List<List<PuzzlePiece>>();
        double rowTop = double.NaN;

        foreach (var piece in _pieces.OrderBy(p => Canvas.GetTop(p.Root)))
        {
            double top = Canvas.GetTop(piece.Root);
            if (double.IsNaN(rowTop) || Math.Abs(top - rowTop) > 40)
            {
                rows.Add(new List<PuzzlePiece>());
                rowTop = top;
            }
            rows[^1].Add(piece);
        }

        return rows.SelectMany(r => r.OrderBy(p => Canvas.GetLeft(p.Root))).ToList();
    }

    private void CheckPuzzle()
    {
        if (_current == null) return;
        if (!_current.Structured || _pieces.Count == 0)
        {
            PuzzleMsg.Text = "这句是整句练，不拆块。";
            return;
        }

        var ordered = ReadingOrder();
        int correct = 0;
        for (int i = 0; i < ordered.Count; i++)
        {
            bool ok = ordered[i].Index == i;
            if (ok) correct++;
            ordered[i].Root.BorderBrush = ok
                ? new SolidColorBrush(Color.FromRgb(0x3F, 0x8F, 0x5A))
                : new SolidColorBrush(Color.FromRgb(0xC0, 0x55, 0x3F));
            ordered[i].Root.BorderThickness = new Thickness(ok ? 1.5 : 2.5);
        }

        if (correct == ordered.Count)
        {
            Neaten();
            PuzzleMsg.Text = "✓ 单词顺序正确，这就是这句话";
        }
        else
        {
            PuzzleMsg.Text = $"顺序对了 {correct}/{ordered.Count}，红框的是位置不对的词";
        }
    }

    /// <summary>拼对后按原句排整齐。</summary>
    private void Neaten()
    {
        double width = PuzzleCanvas.ActualWidth > 80 ? PuzzleCanvas.ActualWidth : PuzzleHost.ActualWidth - 2;
        double x = 12, y = 14, rowHeight = 0;

        foreach (var piece in _pieces.OrderBy(p => p.Index))
        {
            piece.Root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double w = piece.Root.DesiredSize.Width;
            double h = piece.Root.DesiredSize.Height;
            if (x + w > width - 12 && x > 12)
            {
                x = 12;
                y += rowHeight + 8;
                rowHeight = 0;
            }
            Canvas.SetLeft(piece.Root, x);
            Canvas.SetTop(piece.Root, y);
            x += w + 8;
            rowHeight = Math.Max(rowHeight, h);
        }
    }

    private void CheckPuzzle_Click(object sender, RoutedEventArgs e) => CheckPuzzle();

    private void ShufflePuzzle_Click(object sender, RoutedEventArgs e)
    {
        if (_pieces.Count == 0) return;
        PuzzleMsg.Text = "";
        foreach (var piece in _pieces)
        {
            piece.Root.BorderBrush = (Brush)FindResource("InkBrush");
            piece.Root.BorderThickness = new Thickness(1.5);
        }
        ScatterPieces();
    }


    private void BuildDictation()
    {
        DictPanel.Children.Clear();
        _mark.Clear();
        if (_current == null) return;

        for (int i = 0; i < _current.Chunks.Count; i++)
        {
            var part = _current.Chunks[i];
            string hint = $"{ChunkStore.RoleName(part.Role)} · {part.Text.Split(' ').Length} 词 · {part.Text[0]}…";
            var label = new TextBlock
            {
                Text = hint,
                FontSize = 10.5,
                Foreground = (Brush)FindResource("MutedBrush"),
                Margin = new Thickness(0, 0, 0, 3)
            };
            var input = new TextBox
            {
                Width = 132,
                FontSize = 14.5,
                Padding = new Thickness(9, 7, 9, 7),
                Tag = i
            };
            input.KeyDown += (_, e) => { if (e.Key == Key.Enter) CheckChunks(); };

            DictPanel.Children.Add(new StackPanel
            {
                Margin = new Thickness(0, 0, 9, 0),
                Children = { label, input }
            });
        }
        DictHint.Text = _revealed ? "先看一眼积木，再隐藏默写" : "只按角色和词数回忆";
        RevealBtn.Content = _revealed ? "隐藏积木" : "显示积木";
    }

    private void ToggleReveal_Click(object sender, RoutedEventArgs e)
    {
        if (_current == null || !_current.Structured) return;
        _revealed = !_revealed;
        BuildPuzzle(_current);
        BuildDictation();
    }

    private void CheckChunks()
    {
        if (_current == null) return;
        int correct = 0;
        foreach (var child in DictPanel.Children.OfType<StackPanel>())
        {
            if (child.Children.OfType<TextBox>().FirstOrDefault() is not TextBox box) continue;
            int i = (int)(box.Tag ?? 0);
            bool ok = Normalize(box.Text) == Normalize(_current.Chunks[i].Text);
            _mark[i] = ok;
            box.BorderBrush = ok ? new SolidColorBrush(Color.FromRgb(0x3F, 0x8F, 0x5A))
                                 : new SolidColorBrush(Color.FromRgb(0xC0, 0x55, 0x3F));
            if (ok) correct++;
        }
        DictHint.Text = correct == _current.Chunks.Count ? "✓ 积木全对，进入整句回填" : $"对了 {correct}/{_current.Chunks.Count}，再试一次";
    }

    private void CheckChunks_Click(object sender, RoutedEventArgs e) => CheckChunks();

    private void CheckWhole_Click(object sender, RoutedEventArgs e) => CheckWhole();

    private void WholeBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) CheckWhole();
    }

    private void CheckWhole()
    {
        if (_current == null) return;
        bool ok = Normalize(WholeBox.Text) == Normalize(_current.En);
        WholeBox.BorderBrush = ok ? new SolidColorBrush(Color.FromRgb(0x3F, 0x8F, 0x5A))
                                  : new SolidColorBrush(Color.FromRgb(0xC0, 0x55, 0x3F));
        WholeMsg.Text = ok
            ? "✓ 整句正确：" + _current.En
            : "还差一点。对照骨架：" + string.Join(" · ", _current.Chunks.Select(c => ChunkStore.RoleName(c.Role)));
        WholeMsg.Foreground = ok ? new SolidColorBrush(Color.FromRgb(0x3F, 0x8F, 0x5A))
                                 : new SolidColorBrush(Color.FromRgb(0xC0, 0x55, 0x3F));
    }

    private void BuildSiblings(ChunkSentence s)
    {
        SiblingPanel.Children.Clear();
        if (s.Deck == "external")
        {
            SiblingPanel.Children.Add(new TextBlock
            {
                Text = "外部句子没有同骨架例句；要去成分分析，点上面的「成分分析」。",
                FontSize = 12,
                Foreground = (Brush)FindResource("MutedBrush")
            });
            return;
        }
        if (!s.Structured)
        {
            SiblingPanel.Children.Add(new TextBlock
            {
                Text = "这句是复合句，没有同骨架的拆分例句。",
                FontSize = 12,
                Foreground = (Brush)FindResource("MutedBrush")
            });
            return;
        }

        var siblings = ChunkStore.SiblingsOf(s, 3).ToList();
        foreach (var sib in siblings)
        {
            var button = new Button
            {
                Tag = sib,
                Style = (Style)FindResource("LinkButton"),
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(0, 4, 0, 4),
                Cursor = Cursors.Hand,
                Content = new StackPanel
                {
                    Children =
                    {
                        new TextBlock
                        {
                            Text = sib.En,
                            FontSize = 13,
                            Foreground = (Brush)FindResource("BlueTealBrush"),
                            TextWrapping = TextWrapping.Wrap
                        },
                        new TextBlock
                        {
                            Text = sib.Zh,
                            FontSize = 10.5,
                            Foreground = (Brush)FindResource("MutedBrush"),
                            TextWrapping = TextWrapping.Wrap
                        }
                    }
                }
            };
            button.Click += (_, _) => SelectSentence(sib);
            SiblingPanel.Children.Add(button);
        }
    }

    private void SelectSentence(ChunkSentence s)
    {
        int index = _filtered.IndexOf(s);
        if (index < 0)
        {
            SearchBox.Text = "";
            OnlyStructBox.IsChecked = false;
            RebuildList();
            index = _filtered.IndexOf(s);
        }
        if (index >= 0) SentenceList.SelectedIndex = index;
    }

    // ===== ② 积木仓库 =====
    private void BuildLibFilters()
    {
        LibFilterPanel.Children.Clear();
        string[] roles = new[] { "all" }.Concat(ChunkStore.RoleOrder).ToArray();
        foreach (string role in roles)
        {
            var button = new Button
            {
                Content = role == "all" ? "全部" : ChunkStore.RoleName(role),
                Tag = role,
                FontSize = 12,
                Padding = new Thickness(11, 5, 11, 5),
                Margin = new Thickness(0, 0, 4, 0),
                MinHeight = 30,
                Cursor = Cursors.Hand
            };
            button.Click += (_, _) => { _libRole = role; RefreshLibFilterState(); RenderLib(); };
            button.Style = (Style)FindResource("SmallGhostButton");
            LibFilterPanel.Children.Add(button);
        }
        RefreshLibFilterState();
    }

    private void RefreshLibFilterState()
    {
        foreach (Button b in LibFilterPanel.Children.OfType<Button>())
        {
            bool on = (b.Tag as string) == _libRole;
            b.Background = on ? (Brush)FindResource("InkBrush") : (Brush)FindResource("CardBrush");
            b.Foreground = on ? Brushes.White : (Brush)FindResource("InkBrush");
        }
    }

    private void LibSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        _libQuery = LibSearch.Text.Trim().ToLowerInvariant();
        RenderLib();
    }

    private void RenderLib()
    {
        LibBody.Children.Clear();
        string[] roles = _libRole == "all" ? ChunkStore.RoleOrder : new[] { _libRole };

        foreach (string role in roles)
        {
            var items = ChunkStore.BlocksOfRole(role)
                .Where(b => _libQuery.Length == 0 || b.En.ToLowerInvariant().Contains(_libQuery))
                .ToList();
            if (items.Count == 0) continue;

            LibBody.Children.Add(new TextBlock
            {
                Text = $"{ChunkStore.RoleName(role)} · {items.Count} 块",
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Accent[role]),
                Margin = new Thickness(0, 10, 0, 7)
            });

            var wrap = new WrapPanel();
            foreach (var item in items) wrap.Children.Add(BuildBlockChip(item));
            LibBody.Children.Add(wrap);
        }
    }

    private UIElement BuildBlockChip(ChunkBlock block)
    {
        var accent = new SolidColorBrush(Accent[block.Role]);
        var button = new Button
        {
            Tag = block,
            Cursor = Cursors.Hand,
            Margin = new Thickness(0, 0, 7, 7),
            Padding = new Thickness(10, 5, 10, 5),
            MinHeight = 32,
            Background = new SolidColorBrush(Tint[block.Role]),
            BorderBrush = (Brush)FindResource("InkBrush"),
            BorderThickness = new Thickness(1.5),
            FontSize = 13,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    new TextBlock { Text = block.En, Foreground = (Brush)FindResource("InkBrush") },
                    new TextBlock
                    {
                        Text = $"  {block.N}·{block.Decks}课",
                        FontSize = 10,
                        Foreground = accent,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                }
            }
        };
        button.Click += (_, _) => PushBlockToBuilder(block);
        return button;
    }

    private void PushBlockToBuilder(ChunkBlock block)
    {
        if (_buildSkeleton == null) return;
        var slots = SlotRoles(_buildSkeleton);
        int index = slots.FindIndex(r => r == block.Role);
        if (index < 0 || index >= _slotBoxes.Count) return;

        var box = _slotBoxes[index];
        var match = box.Items.OfType<ChunkBlock>().FirstOrDefault(b => b.En == block.En);
        if (match != null) box.SelectedItem = match;
        UpdatePreview();
        TabBuild.IsChecked = true;
        Tab_Click(TabBuild, new RoutedEventArgs());
    }

    // ===== ③ 换块造句 =====
    private void BuildSkeletonList()
    {
        SkeletonPanel.Children.Clear();
        foreach (var sk in ChunkStore.Skeletons.Take(16))
        {
            var button = new Button
            {
                Content = $"{sk.Name} · {sk.Count}",
                Tag = sk,
                FontSize = 12,
                Padding = new Thickness(11, 6, 11, 6),
                Margin = new Thickness(0, 0, 7, 7),
                MinHeight = 32,
                Cursor = Cursors.Hand,
                Style = (Style)FindResource("SmallGhostButton")
            };
            button.Click += (_, _) => SelectSkeleton(sk);
            SkeletonPanel.Children.Add(button);
        }
        if (ChunkStore.Skeletons.Count > 0) SelectSkeleton(ChunkStore.Skeletons[0]);
    }

    private static List<string> SlotRoles(ChunkSkeleton sk)
    {
        var names = sk.Sk.Split('·').Select(x => x.Trim()).Where(x => x != "疑问").ToList();
        return names.Select(n => ChunkStore.RoleOrder.FirstOrDefault(r => ChunkStore.RoleName(r) == n))
                    .Where(r => r != null).Select(r => r!).ToList();
    }

    private void SelectSkeleton(ChunkSkeleton sk)
    {
        _buildSkeleton = sk;
        foreach (Button b in SkeletonPanel.Children.OfType<Button>())
        {
            bool on = b.Tag is ChunkSkeleton s && s.Sk == sk.Sk;
            b.Background = on ? (Brush)FindResource("InkBrush") : (Brush)FindResource("CardBrush");
            b.Foreground = on ? Brushes.White : (Brush)FindResource("InkBrush");
        }
        BuildSlots();
    }

    private void BuildSlots()
    {
        SlotPanel.Children.Clear();
        _slotBoxes.Clear();
        if (_buildSkeleton == null) return;

        var roles = SlotRoles(_buildSkeleton);
        for (int i = 0; i < roles.Count; i++)
        {
            string role = roles[i];
            var label = new TextBlock
            {
                Text = ChunkStore.RoleName(role),
                Width = 52,
                FontSize = 12,
                Foreground = new SolidColorBrush(Accent[role]),
                VerticalAlignment = VerticalAlignment.Center
            };
            var box = new ComboBox
            {
                Width = 240,
                FontSize = 13,
                Margin = new Thickness(0, 0, 0, 8),
                ItemsSource = ChunkStore.BlocksOfRole(role).Take(30).ToList(),
                DisplayMemberPath = "En"
            };
            box.SelectionChanged += (_, _) => UpdatePreview();
            _slotBoxes.Add(box);

            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 2),
                Children = { label, box }
            };
            SlotPanel.Children.Add(row);
        }
        UpdatePreview();
    }

    private void UpdatePreview()
    {
        if (_buildSkeleton == null) return;
        var parts = _slotBoxes.Select(b => (b.SelectedItem as ChunkBlock)?.En ?? "").ToList();
        int filled = parts.Count(p => p.Length > 0);

        if (filled == 0)
        {
            PreviewText.Text = "选完每个槽，这里生成整句";
            PreviewText.Foreground = (Brush)FindResource("MutedBrush");
        }
        else
        {
            string sentence = string.Join(" ", parts.Where(p => p.Length > 0));
            sentence = char.ToUpperInvariant(sentence[0]) + sentence.Substring(1);
            bool question = _buildSkeleton.Sk.StartsWith("q:");
            PreviewText.Text = sentence + (question ? "?" : ".");
            PreviewText.Foreground = (Brush)FindResource("InkBrush");
        }

        var missing = _slotBoxes.Where(b => b.SelectedItem == null).Count();
        if (filled == _slotBoxes.Count && _slotBoxes.Count > 0)
        {
            BuildMsg.Text = "✓ 槽位齐了。换三个人称、再换一次时态，这句才算会。";
            BuildMsg.Foreground = new SolidColorBrush(Color.FromRgb(0x3F, 0x8F, 0x5A));
        }
        else
        {
            BuildMsg.Text = missing > 0 ? $"还缺 {missing} 个槽" : "";
            BuildMsg.Foreground = (Brush)FindResource("MutedBrush");
        }
    }

    private void Randomize_Click(object sender, RoutedEventArgs e)
    {
        if (_buildSkeleton == null) return;
        var random = new Random();
        foreach (var box in _slotBoxes)
        {
            var items = box.Items.OfType<ChunkBlock>().ToList();
            if (items.Count > 0) box.SelectedItem = items[random.Next(Math.Min(items.Count, 12))];
        }
        UpdatePreview();
    }

    private void ResetBuild_Click(object sender, RoutedEventArgs e)
    {
        foreach (var box in _slotBoxes) box.SelectedIndex = -1;
        UpdatePreview();
    }

    // ===== 工具 =====
    private static string Normalize(string text) =>
        Regex.Replace(text.ToLowerInvariant().Replace('’', '\''), @"[.,!?;:""“”]", "")
             .Replace("  ", " ")
             .Trim();
}
