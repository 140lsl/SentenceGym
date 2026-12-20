using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SentenceGym.Controls;
using System.Linq;

namespace SentenceGym.Views;

public partial class ReviewView : UserControl
{
    private readonly MainWindow _shell;
    private const int MistakePreviewLimit = 12;
    private string _mistakeType = "all";
    private string _mistakeCourse = "全部课程";
    private string _mistakeSort = "最近出错";
    private string _mistakeCountFilter = "全部次数";
    private string[] _mistakeCourses = Array.Empty<string>();
    private List<MistakeRecord> _filteredMistakes = new();
    private bool _mistakeShowAll;
    private bool _mistakeLoading;

    public ReviewView(MainWindow shell)
    {
        InitializeComponent();
        _shell = shell;
        MistakeOpenOnly.Checked += MistakeFilter_Changed;
        MistakeOpenOnly.Unchecked += MistakeFilter_Changed;
        DueBigNumber.Text = "…";
        DueHeadline.Text = "正在读取复习计划";
        DueSubline.Text = "";
        StartReviewButton.IsEnabled = false;
        DueListHeader.Visibility = Visibility.Collapsed;
        DueList.Visibility = Visibility.Collapsed;
        // 先把页面骨架放上屏，再在后台优先级构建句子泡泡，切页不会先卡一下。
        Loaded += (_, _) => Dispatcher.BeginInvoke(new Action(LoadData), DispatcherPriority.Background);
    }

    private void LoadData()
    {
        // 和首页“到期”桶用同一个口径：还在开放错题账里的句子不算到期，
        // 否则同一句会在两个桶里各出现一次，数字也对不上。
        var due = TodayPlanService.GetDueReviewItems(30);
        DueBigNumber.Text = due.Count.ToString();
        DueHeadline.Text = due.Count > 0 ? $"今天有 {due.Count} 句到期" : "今天没有到期句子";
        DueSubline.Text = due.Count > 0
            ? "先从最容易混淆的开始，答错也没关系，它会再回来找你。"
            : "去学几句新的，复习计划会自动排好。";
        StartReviewButton.IsEnabled = due.Count > 0;
        StartReviewButton.Content = due.Count > 0 ? "开始复习" : "暂无复习";
        EmptyDueCard.Visibility = due.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        DueList.Visibility = due.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        DueListHeader.Visibility = due.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        // 预览只画前 12 句：每句都要做一次成分分析，30 句全画会在打开页面的瞬间卡住。
        var preview = due.Take(12).Select(item => new DuePreviewItem
        {
            English = item.Sentence.English,
            Chinese = item.Sentence.Chinese,
            DeckTitle = item.Deck.Title
        }).ToList();
        DueList.ItemsSource = preview;
        DueCountLabel.Text = due.Count == 0
            ? ""
            : due.Count > preview.Count
                ? $"共 {due.Count} 句 · 先显示 {preview.Count} 句"
                : $"共 {due.Count} 句";

        IntervalList.ItemsSource = new[]
        {
            new { Step = "1", Label = "第 1 天" },
            new { Step = "2", Label = "第 2 天" },
            new { Step = "3", Label = "第 4 天" },
            new { Step = "4", Label = "第 7 天" },
            new { Step = "5", Label = "第 30 天" }
        };

        TodayLabel.Text = $"{_shell.Data.TodaySentences} 句";

        LoadWordReview();
        LoadConsolidation();
        LoadMistakes();
    }

    /// <summary>
    /// 单词复习和句子复习各自独立计时：句子到期不代表词到期，反之亦然。
    /// 到期词只做「检验」不再「讲解」——复习页不插学习卡。
    /// </summary>
    private void LoadWordReview()
    {
        List<CoreWord> dueWords = VocabStore.GetDueWords(20);
        WordDueNumber.Text = dueWords.Count.ToString();
        WordDueSub.Text = dueWords.Count > 0
            ? $"有 {dueWords.Count} 个词到期。练过的词会按 1 / 2 / 4 / 7 / 30 天的节奏自己回来。"
            : VocabStore.ReviewPoolCount() > 0
                ? $"当前 {VocabStore.ReviewPoolCount()} 个词在复习循环里，今天没有到期的。"
                : "还没有进入复习循环的词。学完一课之后，这里会自动开始排期。";
        StartWordReviewButton.IsEnabled = dueWords.Count > 0;
        StartWordReviewButton.Content = dueWords.Count > 0 ? "复习单词" : "暂无到期";

        WordDueList.Children.Clear();
        foreach (CoreWord word in dueWords.Take(10))
        {
            var pill = new Border
            {
                Background = (Brush)FindResource("SkySoftBrush"),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(9, 4, 9, 4),
                Margin = new Thickness(0, 0, 6, 6)
            };
            pill.Child = new TextBlock { Text = word.Word, FontSize = 13 };
            string rawWord = word.Word;
            TextBlock label = (TextBlock)pill.Child;
            label.Cursor = Cursors.Hand;
            label.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                _shell.ShowWordCard(rawWord, null, label);
            };
            WordDueList.Children.Add(pill);
        }
    }

    /// <summary>
    /// 排队里的句子同样按全站规矩画：词泡泡 + 中文触手 + 成分链。
    /// 列表里位置紧，用 Compact 档，但一个信息都不少。
    /// </summary>
    private void DueSentence_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is not ContentControl host || host.Content is not string sentence) return;
        if (string.IsNullOrWhiteSpace(sentence)) return;
        host.Content = SentenceBubbles.BuildBlock(
            sentence, null, BubbleStyle.Compact, center: true,
            onWordClickWithAnchor: (token, anchor) => _shell.ShowWordCard(token.Text, token, anchor));
    }

    /// <summary>巩固包只抽已掌握且尚未到期的句子，数量少，不把全库铺成复习债。</summary>
    private void LoadConsolidation()
    {
        int count = DataStore.ConsolidationCount();
        int pack = Math.Min(2, count);
        ConsolidationNumber.Text = pack.ToString();
        ConsolidationButton.IsEnabled = count > 0;
        ConsolidationButton.Content = count > 0
            ? $"巩固 {pack} 句"
            : "暂无可巩固";
        ConsolidationSub.Text = count > 0
            ? $"已掌握、还没到期 {count} 句。抽 {pack} 句再主动回忆一次，答完按原记忆账排下一次。"
            : "还没有已掌握且未到期的句子。先练完一组新句，这里会自动出现。";
    }

    /// <summary>统一错题本：类型 / 课程 / 错误次数筛选，默认只看未掌握。</summary>
    private void LoadMistakes()
    {
        if (_mistakeLoading) return;
        _mistakeLoading = true;
        try
        {
            List<MistakeRecord> all = MistakeBook.Entries().ToList();
            int openCount = all.Count(mistake => mistake.IsOpen);
            int maintenanceCount = MistakeBook.MaintenanceCount();
            MistakeSummary.Text = all.Count == 0
                ? "暂无记录"
                : $"共 {all.Count} 条 · 未掌握 {openCount} · 今日回访 {maintenanceCount}";

            string selectedCourse = _mistakeCourse;
            string[] courses = all
                .Select(mistake => string.IsNullOrWhiteSpace(mistake.CourseTitle)
                    ? "未分类"
                    : mistake.CourseTitle)
                .Distinct()
                .OrderBy(course => course)
                .ToArray();
            _mistakeCourses = courses;
            if (selectedCourse != "全部课程" && !courses.Contains(selectedCourse))
                selectedCourse = "全部课程";
            _mistakeCourse = selectedCourse;
            MistakeCourseLabel.Text = selectedCourse;
            MistakeSortLabel.Text = _mistakeSort;
            MistakeCountLabel.Text = _mistakeCountFilter;

            bool openOnly = MistakeOpenOnly.IsChecked == true;
            string sort = _mistakeSort;
            int minWrongCount = _mistakeCountFilter switch
            {
                "错 2 次以上" => 2,
                "错 3 次以上" => 3,
                _ => 0
            };

            List<MistakeRecord> scope = all
                .Where(mistake => !openOnly || mistake.IsOpen)
                .Where(mistake => minWrongCount == 0 || mistake.WrongCount >= minWrongCount)
                .Where(mistake => selectedCourse == "全部课程"
                    || (string.IsNullOrWhiteSpace(mistake.CourseTitle) ? "未分类" : mistake.CourseTitle) == selectedCourse)
                .ToList();
            MistakeTypeAll.Content = $"全部 {scope.Count}";
            MistakeTypeSentence.Content = $"句子 {CountKind(scope, MistakeBook.Sentence)}";
            MistakeTypeWord.Content = $"单词 {CountKind(scope, MistakeBook.Word)}";
            MistakeTypeGrammar.Content = $"语法 {CountKind(scope, MistakeBook.Grammar)}";

            IEnumerable<MistakeRecord> filtered = scope
                .Where(mistake => _mistakeType == "all" || mistake.Kind == _mistakeType);
            filtered = sort == "错误最多"
                ? filtered.OrderByDescending(mistake => mistake.WrongCount)
                    .ThenByDescending(mistake => mistake.LastWrongAt ?? DateTime.MinValue)
                : filtered.OrderByDescending(mistake => mistake.LastWrongAt ?? DateTime.MinValue);

            List<MistakeRecord> matches = filtered.ToList();
            _filteredMistakes = matches;
            if (all.Count > 0)
            {
                string summary = $"共 {all.Count} 条 · 未掌握 {openCount} · 今日回访 {maintenanceCount}";
                if (matches.Count != all.Count) summary += $" · 筛出 {matches.Count}";
                MistakeSummary.Text = summary;
            }

            int dueCount = MistakeBook.DueCount();
            MistakeHint.Text = all.Count == 0
                ? "句子、单词、语法错题会自动记到同一本账。"
                : $"默认只看未掌握；全账今日到期 {dueCount} 条 · 今日回访 {maintenanceCount} 条。连续答对两次进 30 天回访。";
            MistakePracticeButton.Content = matches.Count > 0
                ? $"重练当前筛选 ({matches.Count})"
                : "当前筛选没有题";
            MistakePracticeButton.IsEnabled = matches.Count > 0;
            MistakeDueButton.Content = dueCount > 0
                ? $"今日到期 ({dueCount})"
                : "今日没有到期";
            MistakeDueButton.IsEnabled = dueCount > 0;
            MistakeMaintenanceButton.Content = maintenanceCount > 0
                ? $"今日回访 ({maintenanceCount})"
                : "今日无回访";
            MistakeMaintenanceButton.IsEnabled = maintenanceCount > 0;

            List<MistakeRecord> shown = _mistakeShowAll
                ? matches
                : matches.Take(MistakePreviewLimit).ToList();
            MistakeList.ItemsSource = shown.Select(ToMistakeRow).ToList();
            MistakeList.Visibility = matches.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            MistakeEmptyCard.Visibility = matches.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
            if (matches.Count > MistakePreviewLimit)
            {
                MistakeShowAllButton.Visibility = Visibility.Visible;
                MistakeShowAllButton.Content = _mistakeShowAll
                    ? $"收起，只看前 {MistakePreviewLimit} 条"
                    : $"查看全部（{matches.Count} 条）";
            }
            else
            {
                MistakeShowAllButton.Visibility = Visibility.Collapsed;
            }

            UpdateMistakeTypeButtons();
        }
        finally
        {
            _mistakeLoading = false;
        }
    }

    private static int CountKind(IEnumerable<MistakeRecord> all, string kind) =>
        all.Count(mistake => mistake.Kind == kind);

    private static MistakeRowItem ToMistakeRow(MistakeRecord mistake)
    {
        string kindLabel = mistake.Kind switch
        {
            MistakeBook.Word => "单词",
            MistakeBook.Grammar => "语法",
            _ => "句子"
        };
        Brush kindBrush = mistake.Kind switch
        {
            MistakeBook.Word => Palette.Sky,
            MistakeBook.Grammar => Palette.Yellow,
            _ => Palette.Lime
        };
        string prompt = string.IsNullOrWhiteSpace(mistake.Prompt) ? "题面未记录" : mistake.Prompt;
        string answer = string.IsNullOrWhiteSpace(mistake.Answer) ? "答案未记录" : $"答案：{mistake.Answer}";
        string course = string.IsNullOrWhiteSpace(mistake.CourseTitle) ? "未分类" : mistake.CourseTitle;
        string date = mistake.LastWrongAt?.ToString("MM-dd") ?? "—";
        string due = mistake.Resolved
            ? mistake.DueAt == null
                ? " · 已清账"
                : mistake.DueAt <= DateTime.Now
                    ? " · 待回访"
                    : $" · 回访 {mistake.DueAt:MM-dd}"
            : mistake.DueAt == null
                ? " · 未排期"
                : mistake.DueAt <= DateTime.Now
                    ? " · 今日到期"
                    : $" · 下次 {mistake.DueAt:MM-dd}";
        string reason = string.IsNullOrWhiteSpace(mistake.Reason) ? "未分类" : mistake.Reason;
        return new MistakeRowItem
        {
            Record = mistake,
            KindLabel = kindLabel,
            KindBrush = kindBrush,
            Prompt = prompt,
            Answer = answer,
            Meta = $"{course} · 最近 {date}{due}",
            ReasonLabel = $"错因 · {reason}",
            CountLabel = mistake.Resolved
                ? "已掌握"
                : mistake.IsLegacy
                    ? $"历史约 {Math.Max(1, mistake.WrongCount)} 次"
                    : $"错 {Math.Max(1, mistake.WrongCount)} 次"
        };
    }

    private void UpdateMistakeTypeButtons()
    {
        foreach ((Button button, string kind) in new[]
        {
            (MistakeTypeAll, "all"),
            (MistakeTypeSentence, MistakeBook.Sentence),
            (MistakeTypeWord, MistakeBook.Word),
            (MistakeTypeGrammar, MistakeBook.Grammar)
        })
        {
            bool active = _mistakeType == kind;
            button.Background = (Brush)FindResource(active ? "LimeFillBrush" : "CardBrush");
            button.Foreground = (Brush)FindResource(active ? "InkBrush" : "MutedBrush");
        }
    }

    private void MistakeType_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not string kind) return;
        _mistakeType = kind;
        _mistakeShowAll = false;
        LoadMistakes();
    }

    private void MistakeCourseButton_Click(object sender, RoutedEventArgs e)
    {
        var choices = new List<string> { "全部课程" };
        choices.AddRange(_mistakeCourses);
        OpenMistakeMenu(MistakeCourseButton, choices, _mistakeCourse, choice =>
        {
            _mistakeCourse = choice;
            _mistakeShowAll = false;
            LoadMistakes();
        });
    }

    private void MistakeSortButton_Click(object sender, RoutedEventArgs e)
    {
        OpenMistakeMenu(MistakeSortButton, new[] { "最近出错", "错误最多" }, _mistakeSort, choice =>
        {
            _mistakeSort = choice;
            LoadMistakes();
        });
    }

    private void MistakeCountButton_Click(object sender, RoutedEventArgs e)
    {
        OpenMistakeMenu(MistakeCountButton, new[] { "全部次数", "错 2 次以上", "错 3 次以上" },
            _mistakeCountFilter, choice =>
            {
                _mistakeCountFilter = choice;
                _mistakeShowAll = false;
                LoadMistakes();
            });
    }

    private void MistakePractice_Click(object sender, RoutedEventArgs e)
    {
        if (_filteredMistakes.Count == 0) return;
        _shell.StartMistakePractice(_filteredMistakes, "重练 · 当前筛选");
    }

    private void MistakeDue_Click(object sender, RoutedEventArgs e)
    {
        IReadOnlyList<MistakeRecord> due = MistakeBook.DueEntries();
        if (due.Count == 0) return;
        _shell.StartMistakePractice(due, "重练 · 今日到期");
    }

    private void MistakeMaintenance_Click(object sender, RoutedEventArgs e)
    {
        IReadOnlyList<MistakeRecord> due = MistakeBook.MaintenanceEntries();
        if (due.Count == 0) return;
        _shell.StartMistakePractice(due, "回访 · 30 天");
    }

    private void Consolidation_Click(object sender, RoutedEventArgs e)
    {
        if (!_shell.StartConsolidationSession())
            LoadConsolidation();
    }

    private void MistakeShowAll_Click(object sender, RoutedEventArgs e)
    {
        _mistakeShowAll = !_mistakeShowAll;
        LoadMistakes();
    }

    private void MistakeRow_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement element || element.Tag is not MistakeRecord record) return;
        e.Handled = true;
        _shell.StartMistakePractice(new[] { record }, "重练 · 单条错题");
    }

    private static void OpenMistakeMenu(Button anchor, IEnumerable<string> choices, string current,
        Action<string> select)
    {
        var menu = new ContextMenu
        {
            PlacementTarget = anchor,
            Placement = PlacementMode.Bottom
        };
        foreach (string choice in choices)
        {
            var item = new MenuItem { Header = choice, IsCheckable = true, IsChecked = choice == current };
            string picked = choice;
            item.Click += (_, _) => select(picked);
            menu.Items.Add(item);
        }
        anchor.ContextMenu = menu;
        menu.IsOpen = true;
    }

    private void MistakeFilter_Changed(object sender, RoutedEventArgs e)
    {
        _mistakeShowAll = false;
        LoadMistakes();
    }

    private void StartWordReview_Click(object sender, RoutedEventArgs e) => _shell.StartWordReviewSession();

    private void StartReview_Click(object sender, RoutedEventArgs e) => _shell.StartReviewSession();

    private void GoCourses_Click(object sender, RoutedEventArgs e) => _shell.NavigateTo("courses");
}
