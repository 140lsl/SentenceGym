using System.Windows;
using System.Windows.Controls;
using SentenceGym.Services;

namespace SentenceGym.Views;

public partial class CoursesView : UserControl
{
    private readonly MainWindow _shell;
    private static bool _systemCollapsed;
    private static bool _newsCollapsed;
    private static bool _customCollapsed;
    private string _filter = "all";

    public CoursesView(MainWindow shell)
    {
        InitializeComponent();
        _shell = shell;
        ApplySectionState();
        Loaded += (_, _) => LoadData();
    }

    public void LoadData()
    {
        string query = SearchBox.Text.Trim();
        var progressById = DataStore.AllDecks.ToDictionary(
            deck => deck.Id,
            deck => DataStore.GetDeckProgress(deck),
            StringComparer.OrdinalIgnoreCase);
        bool MatchStatus(Deck deck)
        {
            if (_filter == "all") return true;
            var progress = progressById[deck.Id];
            return _filter switch
            {
                "learning" => progress.Learned > 0 && progress.Learned < progress.Total,
                "new" => progress.Learned == 0,
                "done" => progress.Total > 0 && progress.Learned >= progress.Total,
                _ => true
            };
        }

        bool Match(Deck deck) =>
            MatchStatus(deck) &&
            (query.Length == 0 ||
             deck.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
             deck.Subtitle.Contains(query, StringComparison.OrdinalIgnoreCase) ||
             deck.Sentences.Any(sentence =>
                 sentence.English.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                 sentence.Chinese.Contains(query, StringComparison.OrdinalIgnoreCase)));

        var builtIn = DataStore.OrderByLevel(DataStore.AllDecks.Where(deck => !deck.IsCustom && Match(deck))).ToList();
        var customAll = DataStore.AllDecks.Where(deck => deck.IsCustom).ToList();
        var custom = customAll.Where(Match).ToList();

        NewsCache? newsCache = NewsService.LoadArticlesForToday();

        NewsSection.Visibility = newsCache is { Articles.Count: > 0 } ? Visibility.Visible : Visibility.Collapsed;
        NewsArticleList.ItemsSource = newsCache?.Articles
            .Select(article => new NewsArticleCardItem
            {
                Article = article,
                IsSaved = DataStore.IsNewsSaved(article)
            })
            .ToList() ?? new List<NewsArticleCardItem>();
        if (newsCache is { Articles.Count: > 0 })
        {
            int sentenceCount = newsCache.Articles.Sum(a => a.Sentences.Count);
            string updated = newsCache.GeneratedAt > DateTime.MinValue
                ? $" · {newsCache.GeneratedAt:HH:mm} 更新"
                : "";
            NewsStatusText.Text = newsCache.OfflineSample
                ? $"离线样例 · {newsCache.Articles.Count} 篇 · {sentenceCount} 句"
                : $"{newsCache.Articles.Count} 篇 · {sentenceCount} 句{updated} · 未保存的刷新后会换新";
        }

        SystemDeckList.ItemsSource = builtIn.Select(deck => ToCard(deck, query, progressById[deck.Id])).ToList();
        CustomDeckList.ItemsSource = custom.Select(deck => ToCard(deck, query, progressById[deck.Id])).ToList();
        CustomEmptyCard.Visibility = customAll.Count == 0 && query.Length == 0 && _filter == "all"
            ? Visibility.Visible
            : Visibility.Collapsed;
        bool filtered = query.Length > 0 || _filter != "all";
        SearchEmptyText.Visibility = filtered && builtIn.Count == 0 && custom.Count == 0
            ? Visibility.Visible
            : Visibility.Collapsed;
        SearchEmptyText.Text = query.Length > 0
            ? "没有匹配的课程或句子，换个关键词试试。"
            : "当前筛选下没有课程，换个筛选试试。";
        ApplyFilterCounts(progressById);
        UpdatePronunciationSummary();
        UpdateGrammarSummary();
        ApplySectionState();
    }

    private void UpdatePronunciationSummary()
    {
        int total = PronunciationStore.TotalLessons;
        int done = PronunciationStore.CompletedLessons;
        CoursePronProgress.Value = total == 0 ? 0 : done * 100.0 / total;
        CoursePronText.Text = total == 0 ? "内容未加载" : $"{done} / {total} 节";
    }

    private void UpdateGrammarSummary()
    {
        int total = GrammarStore.TotalLessons;
        int done = GrammarStore.CompletedLessons;
        CourseGrammarProgress.Value = total == 0 ? 0 : done * 100.0 / total;
        CourseGrammarText.Text = total == 0 ? "内容未加载" : $"{done} / {total} 节";
    }

    private void Pronunciation_Click(object sender, RoutedEventArgs e) =>
        _shell.NavigateTo("pronunciation");

    private void Grammar_Click(object sender, RoutedEventArgs e) =>
        _shell.NavigateTo("grammar");

    private void ApplyFilterCounts(IReadOnlyDictionary<string, (int Learned, int Mastered, int Total)> progressById)
    {
        int total = progressById.Count;
        int learning = progressById.Values.Count(progress =>
            progress.Learned > 0 && progress.Learned < progress.Total);
        int fresh = progressById.Values.Count(progress => progress.Learned == 0);
        int done = progressById.Values.Count(progress =>
            progress.Total > 0 && progress.Learned >= progress.Total);
        FilterAll.Content = $"全部 {total}";
        FilterLearning.Content = $"在学 {learning}";
        FilterNew.Content = $"未开始 {fresh}";
        FilterDone.Content = $"已完成 {done}";
    }

    private void CourseFilter_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as RadioButton)?.Tag is not string filter) return;
        _filter = filter;
        LoadData();
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsLoaded) return;
        LoadData();
    }

    private void ApplySectionState()
    {
        ApplySectionState(SystemBody, SystemToggle, _systemCollapsed);
        ApplySectionState(NewsBody, NewsToggle, _newsCollapsed);
        ApplySectionState(CustomBody, CustomToggle, _customCollapsed);
    }

    private static void ApplySectionState(FrameworkElement body, Button button, bool collapsed)
    {
        body.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
        button.Content = collapsed ? "展开" : "收起";
    }

    private async void RefreshNews_Click(object sender, RoutedEventArgs e)
    {
        RefreshNewsButton.IsEnabled = false;
        RefreshNewsButton.Content = "拉取中…";
        NewsStatusText.Text = "正在抓取公开 RSS 文章正文，自动拆句…";
        try
        {
            NewsRefreshResult result = await NewsService.RefreshTodayAsync(force: true);
            LoadData();
            NewsStatusText.Text = result.Message;
        }
        catch
        {
            NewsStatusText.Text = "这次没连上新闻源，先读现有内容。";
        }
        finally
        {
            RefreshNewsButton.Content = "更新今日新闻";
            RefreshNewsButton.IsEnabled = true;
        }
    }

    private void NewsArticle_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is NewsArticle article)
            _shell.ShowNewsArticle(article);
    }

    private void SaveNews_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not NewsArticle article) return;
        bool saved = DataStore.SaveNewsArticle(article);
        LoadData();
        NewsStatusText.Text = saved
            ? "已归档到「我的课程」；刷新新闻不会删掉它。"
            : "这篇已经在「我的课程」里了。";
    }

    private void ToggleSystem_Click(object sender, RoutedEventArgs e) =>
        ToggleSection(SystemBody, SystemToggle, ref _systemCollapsed);

    private void ToggleNews_Click(object sender, RoutedEventArgs e) =>
        ToggleSection(NewsBody, NewsToggle, ref _newsCollapsed);

    private void ToggleCustom_Click(object sender, RoutedEventArgs e) =>
        ToggleSection(CustomBody, CustomToggle, ref _customCollapsed);

    /// <summary>课程越加越多，标题旁的“收起”只藏正文，标题和数量说明仍然留在页面上。</summary>
    private static void ToggleSection(FrameworkElement body, Button button, ref bool collapsed)
    {
        collapsed = !collapsed;
        ApplySectionState(body, button, collapsed);
    }

    private static DeckCardItem ToCard(Deck deck, string query,
                                      (int Learned, int Mastered, int Total) progress)
    {
        List<SentenceItem> matches = query.Length == 0
            ? new List<SentenceItem>()
            : deck.Sentences.Where(sentence =>
                sentence.English.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                sentence.Chinese.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
        return new DeckCardItem
        {
            Deck = deck,
            Learned = progress.Learned,
            Total = progress.Total,
            Percent = progress.Total == 0 ? 0 : progress.Learned * 100.0 / progress.Total,
            MatchedSentence = matches.FirstOrDefault(),
            MatchedCount = matches.Count
        };
    }

    private void DeckCard_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is not DeckCardItem card) return;
        if (card.MatchedSentence is { } sentence)
            _shell.StartSearchHit(card.Deck, sentence);
        else
            _shell.StartDeckSession(card.Deck);
    }

    private void Import_Click(object sender, RoutedEventArgs e) => _shell.NavigateTo("import");

    private void CancelDeck_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not Deck deck) return;
        MessageBoxResult result = MessageBox.Show(
            $"要取消「{deck.Title}」的在学状态吗？\n\n这门课的在学进度会清零；同一句也在别的课里时，共享的句子记忆会保留，别的课不受影响。课程本身保留，之后可以从头再学。",
            "取消在学", MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (result != MessageBoxResult.OK) return;

        DataStore.ResetDeckProgress(deck);
        LoadData();
    }

    private void DeleteDeck_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not Deck deck) return;
        MessageBoxResult result = MessageBox.Show(
            $"确定删除「{deck.Title}」吗？\n\n该课程会删除；只有这门课独有的句子记忆会清掉，和系统课程共享的句子会保留。",
            "删除课程", MessageBoxButton.OKCancel, MessageBoxImage.Warning);
        if (result != MessageBoxResult.OK) return;

        DataStore.DeleteCustomDeck(deck);
        LoadData();
    }
}
