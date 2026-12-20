using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using SentenceGym.Services;

namespace SentenceGym.Views;

/// <summary>
/// 独立词表页：左边是一条可搜索、可筛选的完整词表，右边是纸片式详情。
/// 不把词表塞进背单词卡片流里——这里的目标是「查得到、扫得快」。
/// </summary>
public partial class WordListView : UserControl
{
    private static readonly Brush MasteredBrush = Freeze("#2E9E5B");
    private static readonly Brush LearnedBrush = Freeze("#8C9B3B");
    private static readonly Brush NewBrush = Freeze("#B8B0A2");
    private static readonly Brush HighScopeBrush = Freeze("#F3EDDF");
    private static readonly Brush Cet4ScopeBrush = Freeze("#EAF1FF");
    private static readonly Brush StatusMasteredBg = Freeze("#DDF5D8");
    private static readonly Brush StatusLearnedBg = Freeze("#EEF6D8");
    private static readonly Brush StatusNewBg = Freeze("#F3EDDF");

    private readonly List<WordRow> _rows = new();
    private readonly Dictionary<string, CoreWord> _lookup = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _confusableWords = new(StringComparer.OrdinalIgnoreCase);
    private readonly MainWindow _host;

    private bool _ready;
    private string _scope = "all";
    private string _state = "all";
    private bool _alphaSort;
    private bool _onlyConfusable;

    public WordListView(MainWindow host)
    {
        InitializeComponent();
        _host = host;

        foreach (ConfusableItem item in VocabStore.AllGroups.SelectMany(group => group.Items))
        {
            _confusableWords.Add(item.Word.Trim());
        }

        for (int i = 0; i < VocabStore.AllWords.Count; i++)
        {
            CoreWord word = VocabStore.AllWords[i];
            _lookup[word.Word.Trim()] = word;
            _rows.Add(BuildRow(word, i));
        }

        ScopeAll.IsChecked = true;
        StateAll.IsChecked = true;
        ConfusableToggle.IsChecked = false;
        _ready = true;
        ApplyFilter(preserveSelection: false);
    }

    private static Brush Freeze(string hex)
    {
        SolidColorBrush brush = new((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    private WordRow BuildRow(CoreWord word, int order)
    {
        bool mastered = VocabStore.IsMastered(word.Id);
        bool learned = VocabStore.IsIntroduced(word.Id) || VocabStore.IsSeen(word.Id);

        return new WordRow
        {
            Word = word,
            Order = order,
            ScopeText = word.Band >= 4 ? "四级" : $"高频 {word.Band}",
            ScopeBrush = word.Band >= 4 ? Cet4ScopeBrush : HighScopeBrush,
            StatusText = mastered ? "已掌握" : learned ? "已学" : "未学",
            StatusBrush = mastered ? MasteredBrush : learned ? LearnedBrush : NewBrush,
            InConfusable = _confusableWords.Contains(word.Word.Trim())
        };
    }

    // ---------------------------------------------------------------- 筛选

    private void ApplyFilter(bool preserveSelection)
    {
        string? keepId = preserveSelection
            ? (WordList.SelectedItem as WordRow)?.Word.Id
            : null;

        IEnumerable<WordRow> query = _rows;

        if (_scope == "starter")
        {
            query = query.Where(row => row.Word.Band < 4);
        }
        else if (_scope == "cet4")
        {
            query = query.Where(row => row.Word.Cet4Rank > 0);
        }

        if (_state == "new")
        {
            query = query.Where(row => row.StatusText == "未学");
        }
        else if (_state == "learned")
        {
            query = query.Where(row => row.StatusText != "未学");
        }
        else if (_state == "mastered")
        {
            query = query.Where(row => row.StatusText == "已掌握");
        }

        if (_onlyConfusable)
        {
            query = query.Where(row => row.InConfusable);
        }

        string keyword = SearchBox.Text.Trim();
        if (keyword.Length > 0)
        {
            query = query.Where(row => Matches(row.Word, keyword));
        }

        List<WordRow> result;
        if (!string.IsNullOrEmpty(keyword))
        {
            result = query
                .OrderBy(row => SearchRank(row.Word, keyword))
                .ThenBy(row => _alphaSort
                    ? row.Word.Word
                    : row.Order.ToString("D8"))
                .ToList();
        }
        else
        {
            result = _alphaSort
                ? query.OrderBy(row => row.Word.Word, StringComparer.CurrentCultureIgnoreCase)
                       .ThenBy(row => row.Order)
                       .ToList()
                : query.OrderBy(row => row.Order).ToList();
        }

        WordList.ItemsSource = result;
        CountText.Text = $"当前 {result.Count:N0} 词 · 全库 {_rows.Count:N0} 词";

        if (result.Count == 0)
        {
            WordList.SelectedItem = null;
            RenderDetail(null);
            return;
        }

        WordRow? selected = keepId == null
            ? null
            : result.FirstOrDefault(row => row.Word.Id == keepId);
        selected ??= result[0];

        WordList.SelectedItem = selected;
        WordList.ScrollIntoView(selected);
        RenderDetail(selected.Word);
    }

    private static bool Matches(CoreWord word, string keyword)
    {
        return Contains(word.Word, keyword)
            || Contains(word.Meaning, keyword)
            || Contains(word.Example, keyword)
            || Contains(word.ExampleZh, keyword)
            || Contains(word.PartOfSpeech, keyword);
    }

    /// <summary>搜索结果先给完全命中的单词，再给释义、例句命中，避免搜 tell 时先看到 down。</summary>
    private static int SearchRank(CoreWord word, string keyword)
    {
        string trimmed = keyword.Trim();
        if (word.Word.Equals(trimmed, StringComparison.OrdinalIgnoreCase)) return 0;
        if (word.Word.StartsWith(trimmed, StringComparison.OrdinalIgnoreCase)) return 1;
        if (word.Word.Contains(trimmed, StringComparison.OrdinalIgnoreCase)) return 1;
        if (Contains(word.Meaning, trimmed)) return 2;
        if (Contains(word.Example, trimmed)) return 3;
        if (Contains(word.ExampleZh, trimmed)) return 4;
        return 5;
    }

    private static bool Contains(string? text, string keyword) =>
        !string.IsNullOrEmpty(text) && text.Contains(keyword, StringComparison.OrdinalIgnoreCase);

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (SearchHint != null)
        {
            SearchHint.Visibility = string.IsNullOrEmpty(SearchBox.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        if (_ready)
        {
            ApplyFilter(preserveSelection: true);
        }
    }

    private void Scope_Checked(object sender, RoutedEventArgs e)
    {
        if (!_ready || sender is not RadioButton radio || radio.Tag is not string scope) return;
        _scope = scope;
        ApplyFilter(preserveSelection: true);
    }

    private void State_Checked(object sender, RoutedEventArgs e)
    {
        if (!_ready || sender is not RadioButton radio || radio.Tag is not string state) return;
        _state = state;
        ApplyFilter(preserveSelection: true);
    }

    private void SortButton_Click(object sender, RoutedEventArgs e)
    {
        _alphaSort = !_alphaSort;
        SortButton.Content = _alphaSort ? "排序 · A–Z" : "排序 · 频率";
        ApplyFilter(preserveSelection: false);
    }

    private void ConfusableToggle_Click(object sender, RoutedEventArgs e)
    {
        _onlyConfusable = ConfusableToggle.IsChecked == true;
        ApplyFilter(preserveSelection: true);
    }

    private void WordList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (WordList.SelectedItem is WordRow row)
        {
            RenderDetail(row.Word);
        }
    }

    private void WordText_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is not TextBlock text || text.DataContext is not WordRow row) return;
        e.Handled = true;
        WordList.SelectedItem = row;
        _host.ShowWordCard(row.Word.Word, null, text);
    }

    // ---------------------------------------------------------------- 右侧详情

    private void RenderDetail(CoreWord? word)
    {
        DetailPanel.Children.Clear();
        DetailScroll.ScrollToTop();

        if (word == null)
        {
            DetailPanel.Children.Add(Text("词表", 30, FontWeights.Bold, 0));
            DetailPanel.Children.Add(Text("左边是全部内置词条。", 16, FontWeights.Normal, 10, "MutedBrush"));
            DetailPanel.Children.Add(Text("点一行，右边看例句、同句词和易混词。", 16, FontWeights.Normal, 6, "MutedBrush"));
            DetailPanel.Children.Add(Text("没有匹配的词时，清空搜索，或把范围/状态切回「全部」。", 15.5, FontWeights.Normal, 18, "MutedBrush"));
            return;
        }

        TextBlock wordTitle = Text(word.Word, 36, FontWeights.Bold, 0);
        wordTitle.Cursor = Cursors.Hand;
        wordTitle.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            _host.ShowWordCard(word.Word, null, wordTitle);
        };
        DetailPanel.Children.Add(wordTitle);

        if (!string.IsNullOrWhiteSpace(word.PhoneticLine))
        {
            DetailPanel.Children.Add(Text(word.PhoneticLine, 16.5, FontWeights.Normal, 3, "MutedBrush"));
        }

        DetailPanel.Children.Add(Text(word.Meaning, 20, FontWeights.Normal, 14));

        bool mastered = VocabStore.IsMastered(word.Id);
        bool learned = VocabStore.IsIntroduced(word.Id) || VocabStore.IsSeen(word.Id);
        string status = mastered ? "已掌握" : learned ? "已学" : "未学";

        WrapPanel tags = new() { Margin = new Thickness(0, 14, 0, 0) };
        if (word.Band < 4)
        {
            tags.Children.Add(Badge($"高频 · 第 {word.Band} 档", HighScopeBrush));
        }
        if (word.Cet4Rank > 0)
        {
            tags.Children.Add(Badge($"四级 No.{word.Cet4Rank}", Cet4ScopeBrush));
        }
        tags.Children.Add(Badge(status, mastered ? StatusMasteredBg : learned ? StatusLearnedBg : StatusNewBg));
        DetailPanel.Children.Add(tags);

        List<(string Label, string Form)> forms = WordFormHelper.Collect(word.Word, word.PartOfSpeech);
        if (forms.Count > 0)
        {
            AddSection("词形变化");
            WrapPanel formChips = new() { Margin = new Thickness(0, 0, 0, -6) };
            foreach ((string label, string form) in forms)
            {
                var line = new StackPanel { Orientation = Orientation.Horizontal };
                line.Children.Add(new TextBlock
                {
                    Text = label + " ",
                    FontSize = 12.5,
                    Foreground = (Brush)FindResource("MutedBrush"),
                    VerticalAlignment = VerticalAlignment.Center
                });
                line.Children.Add(new TextBlock
                {
                    Text = form,
                    FontSize = 15,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = (Brush)FindResource("InkBrush"),
                    VerticalAlignment = VerticalAlignment.Center
                });
                formChips.Children.Add(new Border
                {
                    Background = (Brush)FindResource("SkySoftBrush"),
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(9, 5, 9, 5),
                    Margin = new Thickness(0, 0, 7, 7),
                    Child = line
                });
            }
            DetailPanel.Children.Add(formChips);
        }
        else if (word.Word.Length >= 2 && !word.Word.Contains(' ') && !word.Word.Contains('-'))
        {
            AddSection("词形变化");
            DetailPanel.Children.Add(new TextBlock
            {
                Text = WordFormHelper.NoFormReason(word.PartOfSpeech),
                FontSize = 14,
                Foreground = (Brush)FindResource("MutedBrush"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            });
        }

        AddSection("例句");
        DetailPanel.Children.Add(Text(word.Example, 19, FontWeights.Normal, 0));
        if (!string.IsNullOrWhiteSpace(word.ExampleZh))
        {
            DetailPanel.Children.Add(Text(word.ExampleZh, 18, FontWeights.Normal, 7, "MutedBrush"));
        }

        List<CoreWord> related = BuildRelatedWords(word);
        if (related.Count > 0)
        {
            AddSection("同句词");
            WrapPanel chips = new() { Margin = new Thickness(0, 0, 0, -6) };
            foreach (CoreWord entry in related)
            {
                Button chip = new()
                {
                    Content = $"{entry.Word}  {ShortMeaning(entry.Meaning)}",
                    Tag = entry.Word,
                    Style = (Style)FindResource("RelationChip")
                };
                chip.Click += RelatedWord_Click;
                chips.Children.Add(chip);
            }
            DetailPanel.Children.Add(chips);
        }

        string morphology = Morphology.Describe(word.Word);
        if (!string.IsNullOrWhiteSpace(morphology))
        {
            AddSection("构词");
            DetailPanel.Children.Add(Text(morphology, 15.5, FontWeights.Normal, 0));
        }

        ConfusableGroup? group = VocabStore.AllGroups.FirstOrDefault(candidate =>
            candidate.Items.Any(item => item.Word.Equals(word.Word, StringComparison.OrdinalIgnoreCase)));
        if (group != null)
        {
            AddSection("易混词");
            DetailPanel.Children.Add(Text(group.Title, 17, FontWeights.Bold, 0));
            if (!string.IsNullOrWhiteSpace(group.Tip))
            {
                DetailPanel.Children.Add(Text(group.Tip, 15.5, FontWeights.Normal, 6, "MutedBrush"));
            }

            foreach (ConfusableItem item in group.Items)
            {
                TextBlock line = new()
                {
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 15,
                    Margin = new Thickness(0, 9, 0, 0)
                };
                line.Inlines.Add(new Run(item.Word) { FontWeight = FontWeights.Bold });
                if (!string.IsNullOrWhiteSpace(item.Difference))
                {
                    line.Inlines.Add(new Run("  " + item.Difference));
                }
                DetailPanel.Children.Add(line);
            }
        }

        // 朗读放在详情最下面：先把词义、词形、例句看完，再决定要不要听。
        StackPanel actions = new()
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 26, 0, 0)
        };
        Button speakWord = new()
        {
            Content = "🔊 朗读单词",
            Style = (Style)FindResource("SmallGhostButton")
        };
        speakWord.Click += (_, _) => SpeechService.TrySpeak(word.Word);
        actions.Children.Add(speakWord);
        Button speak = new()
        {
            Content = "🔊 朗读例句",
            Style = (Style)FindResource("SmallGhostButton"),
            Margin = new Thickness(8, 0, 0, 0),
            IsEnabled = !string.IsNullOrWhiteSpace(word.Example)
        };
        speak.Click += (_, _) => SpeechService.TrySpeak(word.Example);
        actions.Children.Add(speak);
        DetailPanel.Children.Add(actions);
    }

    private static TextBlock Text(string value, double size, FontWeight weight, double top = 0,
                                  string brushKey = "InkBrush")
    {
        TextBlock block = new()
        {
            Text = value,
            FontSize = size,
            FontWeight = weight,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, top, 0, 0)
        };
        block.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
        return block;
    }

    private static Border Badge(string value, Brush background)
    {
        Border border = new()
        {
            Background = background,
            CornerRadius = new CornerRadius(11),
            Padding = new Thickness(9, 3, 9, 3),
            Margin = new Thickness(0, 0, 7, 0),
            Child = new TextBlock
            {
                Text = value,
                FontSize = 12.5,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#17181A"))
            }
        };
        return border;
    }

    private void AddSection(string title)
    {
        DetailPanel.Children.Add(new Border
        {
            Height = 1,
            Background = (Brush)FindResource("SoftBrush"),
            Margin = new Thickness(0, 22, 0, 13)
        });
        DetailPanel.Children.Add(Text(title, 13, FontWeights.Bold, 0, "MutedBrush"));
    }

    private List<CoreWord> BuildRelatedWords(CoreWord word)
    {
        List<CoreWord> result = new();
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase) { word.Word.Trim() };

        foreach (Match match in Regex.Matches(word.Example ?? "", @"[A-Za-z][A-Za-z'\-]*"))
        {
            CoreWord? entry = _lookup.GetValueOrDefault(match.Value);
            if (entry == null || !seen.Add(entry.Word.Trim())) continue;
            result.Add(entry);
        }

        return result;
    }

    private static string ShortMeaning(string meaning)
    {
        string trimmed = (meaning ?? "").Trim();
        int cut = trimmed.IndexOfAny(new[] { '；', ';', '，', ',' });
        if (cut > 0) trimmed = trimmed[..cut];
        return trimmed.Length > 12 ? trimmed[..12] + "…" : trimmed;
    }

    private void RelatedWord_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not string word) return;

        WordRow? row = WordList.Items.OfType<WordRow>()
            .FirstOrDefault(candidate => candidate.Word.Word.Equals(word, StringComparison.OrdinalIgnoreCase));

        if (row != null)
        {
            WordList.SelectedItem = row;
            WordList.ScrollIntoView(row);
            RenderDetail(row.Word);
            return;
        }

        // 当前筛选里没有这个词：把搜索框切成它，至少让用户能直接看到。
        SearchBox.Text = word;
        SearchBox.Focus();
        SearchBox.CaretIndex = SearchBox.Text.Length;
    }

    private sealed class WordRow
    {
        public required CoreWord Word { get; init; }
        public required int Order { get; init; }
        public required string ScopeText { get; init; }
        public required Brush ScopeBrush { get; init; }
        public required string StatusText { get; init; }
        public required Brush StatusBrush { get; init; }
        public required bool InConfusable { get; init; }

        public string WordText => Word.Word;
        public string PhoneticLine => Word.PhoneticLine;
        public string Meaning => Word.Meaning;
    }
}
