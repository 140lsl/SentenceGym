using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using SentenceGym.Controls;
using SentenceGym.Services;

namespace SentenceGym.Views;

public partial class DashboardView : UserControl
{
    private readonly MainWindow _shell;
    private Deck? _heroDeck;
    private int _dueCount;
    private DispatcherTimer? _speakResetTimer;

    public DashboardView(MainWindow shell)
    {
        InitializeComponent();
        _shell = shell;
        ApplyBubuStage();
        Loaded += (_, _) => LoadData();
    }

    private void ApplyBubuStage()
    {
        bool bubu = ThemeService.ShowMascots;
        HeroBubbles.Visibility = bubu ? Visibility.Collapsed : Visibility.Visible;
        BubuHeroStage.Visibility = bubu ? Visibility.Visible : Visibility.Collapsed;
        BubuHeroCarry.Visibility = bubu ? Visibility.Visible : Visibility.Collapsed;
        BubuHeroAngry.Visibility = bubu ? Visibility.Visible : Visibility.Collapsed;
        BubuQuoteSticker.Visibility = bubu ? Visibility.Visible : Visibility.Collapsed;
        BubuStatRun.Visibility = bubu ? Visibility.Visible : Visibility.Collapsed;
        BubuStatPush.Visibility = bubu ? Visibility.Visible : Visibility.Collapsed;
        BubuReviewShy.Visibility = bubu ? Visibility.Visible : Visibility.Collapsed;
        BubuSectionLeaf.Visibility = bubu ? Visibility.Visible : Visibility.Collapsed;
        BubuFooterHug.Visibility = bubu ? Visibility.Visible : Visibility.Collapsed;
        if (ThemeService.IsSurreal)
        {
            HeroDeckSubtitle.Foreground = (Brush)Application.Current.Resources["OnAccentBrush"];
            HeroDeckTitle.FontFamily = new FontFamily("Georgia, STSong, Microsoft YaHei UI");
            HeroDeckTitle.FontStyle = FontStyles.Italic;
        }
        else
        {
            HeroDeckSubtitle.Foreground = ThemeService.IsSwitch
                ? (Brush)Application.Current.Resources["OnAccentBrush"]
                : new SolidColorBrush(Color.FromRgb(0x3D, 0x44, 0x2F));
            HeroDeckTitle.ClearValue(TextBlock.FontFamilyProperty);
            HeroDeckTitle.ClearValue(TextBlock.FontStyleProperty);
        }
    }

    private void LoadData()
    {
        AppData data = _shell.Data;
        DataStore.NormalizeToday();

        StatStreakText.Text = $"{data.StreakDays} 天";
        StatTodayText.Text = $"{data.TodayBareSentences} / {data.DailyGoal}";
        int saySmooth = Math.Max(0, data.TodaySaySmooth);
        int sayStuck = Math.Max(0, data.TodaySayStuck);
        StatTodaySubText.Text = saySmooth + sayStuck > 0
            ? $"已练 {data.TodaySentences} 句 · 开口顺 {saySmooth}/卡 {sayStuck}"
            : $"已练 {data.TodaySentences} 句 · 不看提示一次说对";
        LoadTodayPlan();

        MainlineStation? station = MainlineService.CurrentStation();
        if (station != null)
        {
            _heroDeck = station.Deck;
            MainlineStage stage = MainlineService.Stages[station.StageIndex];
            HeroTagText.Text = station.NeedsCheck
                ? $"主线 · {station.StageIndex + 1}/{station.StageCount} 段 · 第 {station.StationIndex + 1}/{MainlineService.StationCount} 站 · {(station.LegacyMakeup ? "待补考" : "待检查")}"
                : $"主线 · {station.StageIndex + 1}/{station.StageCount} 段 · 第 {station.StationIndex + 1}/{MainlineService.StationCount} 站";
            HeroDeckTitle.Text = stage.Title;
            HeroDeckSubtitle.Text = station.NeedsCheck
                ? (station.LegacyMakeup
                    ? $"旧进度补考 · {MainlineService.CheckSize} 题随机抽测 · 答对 {MainlineService.PassCheckScore} 题过站"
                    : station.CheckAttempts > 0
                        ? $"上次 {station.LastCheckScore}/{MainlineService.CheckSize} · 答对 {MainlineService.PassCheckScore} 题过站"
                        : $"{MainlineService.CheckSize} 题随机抽测 · 答对 {MainlineService.PassCheckScore} 题过站")
                : $"{stage.Hint} · 已见 {station.Seen}/{station.Total}";
            HeroProgress.Value = station.NeedsCheck ? 100 : (station.Total == 0 ? 0 : station.Seen * 100.0 / station.Total);
            HeroProgressText.Text = $"已见 {station.Seen}/{station.Total}";
            HeroActionButton.Content = station.NeedsCheck
                ? (station.LegacyMakeup || station.CheckAttempts > 0 ? "补考" : "开始检查")
                : "继续主线";
            HeroSecondaryButton.Visibility = Visibility.Visible;
        }
        else if (MainlineService.IsComplete)
        {
            _heroDeck = null;
            HeroTagText.Text = $"主线 · {MainlineService.Stages.Count}/{MainlineService.Stages.Count} 段 · 已完成";
            HeroDeckTitle.Text = "主线走完了";
            HeroDeckSubtitle.Text = $"{MainlineService.TotalSentences} 句全部过完 · 接下来用课程库和复习保持手感。";
            HeroProgress.Value = 100;
            HeroProgressText.Text = $"{MainlineService.TotalSentences} / {MainlineService.TotalSentences}";
            HeroActionButton.Content = "查看全部课程";
            HeroSecondaryButton.Visibility = Visibility.Collapsed;
        }
        else
        {
            _heroDeck = DataStore.GetRecommendedDeck();
            if (_heroDeck != null)
            {
                var progress = DataStore.GetDeckProgress(_heroDeck);
                HeroTagText.Text = $"今日句练 · {_heroDeck.Level}";
                HeroDeckTitle.Text = _heroDeck.Title;
                HeroDeckSubtitle.Text = _heroDeck.Subtitle;
                HeroProgress.Value = progress.Total == 0 ? 0 : progress.Learned * 100.0 / progress.Total;
                HeroProgressText.Text = $"{progress.Learned} / {progress.Total}";
            }
            HeroActionButton.Content = "开始练习";
            HeroSecondaryButton.Visibility = Visibility.Visible;
        }

        UpdatePriorityCourse();
        UpdatePronunciationSummary();
        UpdateGrammarSummary();

        var due = DataStore.GetDueItems(99);
        _dueCount = due.Count;
        DueCountText.Text = _dueCount.ToString();
        if (_dueCount > 0)
        {
            DueHintText.Text = "趁热打铁，把快忘的句子捞回来。";
            ReviewButton.Content = "开始复习";
        }
        else
        {
            DateTime? next = DataStore.GetNextDueDate();
            DueHintText.Text = next == null ? "学完新句子后，这里会自动排期。" : $"下次复习：{next:MM 月 dd 日}";
            ReviewButton.Content = "查看计划";
        }

        WeekBars.ItemsSource = ThemedWeekBars();

        RecommendedCourses.ItemsSource = DataStore.GetRecommendedDecks(4).Select(deck =>
        {
            var progress = DataStore.GetDeckProgress(deck);
            return new DeckCardItem
            {
                Deck = deck,
                Learned = progress.Learned,
                Total = progress.Total,
                Percent = progress.Total == 0 ? 0 : progress.Learned * 100.0 / progress.Total
            };
        }).ToList();

        var all = DataStore.AllDecks.SelectMany(deck => deck.Sentences).ToList();
        if (all.Count > 0)
        {
            SentenceItem quote = all[new Random().Next(all.Count)];
            // 每日一句也照全站规矩：词泡泡 + 成分链，首页就能顺手看一眼主谓宾
            _quoteEnglish = quote.English;
            QuoteEnglish.Content = SentenceBubbles.BuildBlock(
                quote.English, null, BubbleStyle.Primary, center: true,
                onWordClickWithAnchor: (token, anchor) => _shell.ShowWordCard(token.Text, token, anchor));
            QuoteChinese.Text = quote.Chinese;
        }
    }

    private void LoadTodayPlan()
    {
        TodayPlanSnapshot plan = TodayPlanService.Build();
        TodayPlanSummaryText.Text = plan.AllDone
            ? "四桶都空了 · 今天可以轻复习或休息"
            : $"今天已练 {plan.TodayDone} / {plan.DailyGoal} 句";

        SetBucketChip(PlanNewButton, "新学", plan.NewCount);
        SetBucketChip(PlanDueButton, "到期", plan.DueCount);
        SetBucketChip(PlanMistakeButton, "错题", plan.MistakeCount);
        SetBucketChip(PlanKeepButton, "巩固", plan.KeepCount);
        if (plan.NewCount == 0 && plan.NewBlockedByCheck)
        {
            PlanNewButton.Content = "新学 0 · 补考";
            PlanNewButton.IsEnabled = true;
            PlanNewButton.Opacity = 1;
        }

        // 只推一件：到期 > 错题 > 新学 > 巩固 > 都空了就推快练
        string tag;
        string title;
        string hint;
        string cta;
        if (plan.DueCount > 0)
        {
            tag = "due";
            title = $"到期 {plan.DueCount} 句";
            hint = "在快忘记的时候再见一面；先从最容易混的开始，答错也没关系。";
            cta = $"开始 {plan.DueCount} 句";
        }
        else if (plan.MistakeCount > 0)
        {
            tag = "mistake";
            title = $"错题 {plan.MistakeCount} 条";
            hint = "没掌握的，加上 30 天该回访的；今天只清这个就够。";
            cta = $"开始 {plan.MistakeCount} 条";
        }
        else if (plan.NewCount > 0)
        {
            tag = "new";
            title = $"新学 {plan.NewCount} 句";
            hint = "主线里还没学的句子，按顺序往下走，不用挑。";
            cta = $"开始 {plan.NewCount} 句";
        }
        else if (plan.KeepCount > 0)
        {
            tag = "keep";
            title = $"巩固 {plan.KeepCount} 句";
            hint = "已经掌握、但该主动回忆一遍的；不看提示说出来才算数。";
            cta = $"开始 {plan.KeepCount} 句";
        }
        else
        {
            tag = "drill";
            title = "今天清空了";
            hint = "想练就开一局快练，不想练就明天见。";
            cta = "开一局快练";
        }

        TodayNextButton.Tag = tag;
        TodayNextButton.Content = cta;
        TodayNextTitle.Text = title;
        TodayNextHint.Text = hint;
        TodayNextMeta.Text = $"新学 {plan.NewCount} · 到期 {plan.DueCount} · 错题 {plan.MistakeCount} · 巩固 {plan.KeepCount}";

        // 快练不设门槛：有账就按账配题，没账就用巩固词和已学词兜底，保证点开一定有题。
        QuickDrillHint.Text = plan.AllDone
            ? "今天四个桶都空了 · 快练会拿巩固词兜底，当热身也行"
            : $"按今天的账配题：到期 {plan.DueCount} · 错题 {plan.MistakeCount} · 巩固 {plan.KeepCount} · 再补几个新词";
    }

    private static void SetBucketChip(Button button, string label, int count)
    {
        button.Content = $"{label} {count}";
        button.IsEnabled = count > 0;
        button.Opacity = count > 0 ? 1 : 0.5;
    }

    private void QuickDrill_Click(object sender, RoutedEventArgs e) =>
        _shell.StartQuickDrill(QuickDrillMode.Today);

    private void QuickMix_Click(object sender, RoutedEventArgs e) =>
        _shell.StartQuickDrill(QuickDrillMode.Consolidation);

    private void Dialogue_Click(object sender, RoutedEventArgs e) =>
        _shell.StartChatDialogue();

    private void TodayBucket_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not string bucket) return;
        switch (bucket)
        {
            case "new":
                StartHero_Click(sender, e);
                break;
            case "due":
                _shell.StartTodayDueSession();
                break;
            case "mistake":
                _shell.StartTodayMistakeSession();
                break;
            case "keep":
                if (!_shell.StartConsolidationSession()) _shell.NavigateTo("review");
                break;
            case "drill":
                _shell.StartQuickDrill(QuickDrillMode.Today);
                break;
            case "ten":
                _shell.StartTenMinuteSession();
                break;
        }
    }

    private void UpdatePriorityCourse()
    {
        int lessons = CourseStore.TotalLessons(CourseTrack.Starter);
        int done = CourseStore.CompletedLessons(CourseTrack.Starter);
        int words = CourseStore.TotalWords(CourseTrack.Starter);
        int mastered = CourseStore.MasteredWords(CourseTrack.Starter);
        PriorityCourseProgress.Value = lessons == 0 ? 0 : done * 100.0 / lessons;
        PriorityCourseProgressText.Text = $"{done} / {lessons} 课 · {mastered} / {words} 词";

        if (lessons > 0 && done >= lessons)
        {
            PriorityCourseTitle.Text = "入门 1000 词 · 已全部完成";
            PriorityCourseHint.Text = "完成了，随时回来复习";
            PriorityCourseButton.Content = "复习 1000 词";
        }
        else if (done > 0)
        {
            PriorityCourseTitle.Text = "入门 1000 词 · 接着上一课";
            PriorityCourseHint.Text = $"下一课：第 {CourseStore.CurrentLesson(CourseTrack.Starter)} 课";
            PriorityCourseButton.Content = "继续 1000 词";
        }
        else
        {
            PriorityCourseTitle.Text = "入门 1000 词 · 先把高频词刷熟";
            PriorityCourseHint.Text = "建议先完成这条主线";
            PriorityCourseButton.Content = "去学 1000 词";
        }
    }

    private void UpdatePronunciationSummary()
    {
        int total = PronunciationStore.TotalLessons;
        int done = PronunciationStore.CompletedLessons;
        PronProgress.Value = total == 0 ? 0 : done * 100.0 / total;
        PronProgressText.Text = total == 0 ? "内容未加载" : $"{done} / {total} 节";
        PronunciationLesson? next = PronunciationStore.Lessons
            .FirstOrDefault(lesson => !PronunciationStore.ProgressOf(lesson.Id).Completed);
        if (total == 0)
        {
            PronHint.Text = "资源没有加载出来";
        }
        else if (done >= total)
        {
            PronHint.Text = "全部完成，随时复练";
        }
        else if (done > 0)
        {
            PronHint.Text = $"下一节：第 {next!.Number} 节";
        }
        else
        {
            PronHint.Text = "建议每天 1 节";
        }
    }

    private void Pronunciation_Click(object sender, RoutedEventArgs e) =>
        _shell.NavigateTo("pronunciation");

    private void UpdateGrammarSummary()
    {
        int total = GrammarStore.TotalLessons;
        int done = GrammarStore.CompletedLessons;
        GrammarProgress.Value = total == 0 ? 0 : done * 100.0 / total;
        GrammarProgressText.Text = total == 0 ? "内容未加载" : $"{done} / {total} 节";
        GrammarLesson? next = GrammarStore.Lessons
            .FirstOrDefault(lesson => !GrammarStore.ProgressOf(lesson.Id).Completed);
        if (total == 0)
        {
            GrammarHint.Text = "资源没有加载出来";
        }
        else if (done >= total)
        {
            GrammarHint.Text = "全部读完，随时复看";
        }
        else if (done > 0)
        {
            GrammarHint.Text = $"下一节：第 {next!.Number} 节";
        }
        else
        {
            GrammarHint.Text = "建议每天 1 节";
        }
    }

    private void Grammar_Click(object sender, RoutedEventArgs e) =>
        _shell.NavigateTo("grammar");

    private void StartHero_Click(object sender, RoutedEventArgs e)
    {
        if (_heroDeck == null) { _shell.NavigateTo("courses"); return; }
        if (MainlineService.NeedsCheck(_heroDeck))
        {
            _shell.StartCheckSession(_heroDeck);
            return;
        }
        _shell.StartDeckSession(_heroDeck);
    }

    private void StartPriorityCourse_Click(object sender, RoutedEventArgs e)
    {
        _shell.CourseTrack = CourseTrack.Starter;
        _shell.NavigateTo("course");
    }

    private void Review_Click(object sender, RoutedEventArgs e)
    {
        if (_dueCount > 0) _shell.StartReviewSession();
        else _shell.NavigateTo("review");
    }

    private void Courses_Click(object sender, RoutedEventArgs e) => _shell.NavigateTo("courses");

    /// <summary>主题切换后重排本周柱状图的配色，不能让旧的荧光绿留在粉主题里。</summary>
    public void RefreshTheme()
    {
        if (!IsLoaded) return;
        ApplyBubuStage();
        WeekBars.ItemsSource = ThemedWeekBars();
    }

    private static List<WeekBarItem> ThemedWeekBars()
    {
        return DataStore.GetWeekBars().Select(item =>
        {
            bool isToday = item.DayLabel == "今天";
            bool isEmpty = item.Count == 0;
            return new WeekBarItem
            {
                DayLabel = item.DayLabel,
                Count = item.Count,
                BarHeight = item.BarHeight,
                BarBrush = Res(isEmpty ? "SoftBrush" : isToday ? "CoralBrush" : "LimeBrush", item.BarBrush),
                CountBrush = Res(isEmpty ? "MutedBrush" : isToday ? "CoralBrush" : "InkBrush", item.CountBrush),
                DayBrush = Res(isToday ? "InkBrush" : "MutedBrush", item.DayBrush)
            };
        }).ToList();
    }

    private static Brush Res(string key, Brush fallback) =>
        Application.Current?.TryFindResource(key) as Brush ?? fallback;

    /// <summary>每日一句的原文：显示交给了泡泡，朗读还要用纯文本。</summary>
    private string _quoteEnglish = "Small steps every day.";

    private void DeckCard_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is Deck deck) _shell.StartDeckSession(deck);
    }

    private void SpeakQuote_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_quoteEnglish)) return;

        _speakResetTimer?.Stop();
        QuoteSpeakHint.Visibility = Visibility.Collapsed;
        QuoteSpeakButton.Content = "准备中…";
        QuoteSpeakButton.IsEnabled = false;

        bool started = SpeechService.TrySpeak(_quoteEnglish, status =>
        {
            Dispatcher.BeginInvoke(new Action(() => OnSpeakStatus(status)));
        });

        if (!started) ShowSpeakFailure("朗读不可用，请检查系统的英文语音包。");
    }

    private void OnSpeakStatus(string status)
    {
        if (!IsLoaded) return;

        switch (status)
        {
            case "playing":
                QuoteSpeakButton.Content = "朗读中…";
                QuoteSpeakButton.IsEnabled = true;
                QuoteSpeakHint.Visibility = Visibility.Collapsed;
                ResetSpeakButtonSoon();
                break;
            case "failed":
                ShowSpeakFailure("朗读失败，请检查系统的英文语音包。");
                break;
        }
    }

    private void ShowSpeakFailure(string message)
    {
        _speakResetTimer?.Stop();
        QuoteSpeakButton.Content = "朗读";
        QuoteSpeakButton.IsEnabled = true;
        QuoteSpeakHint.Text = message;
        QuoteSpeakHint.Visibility = Visibility.Visible;
    }

    private void ResetSpeakButtonSoon()
    {
        _speakResetTimer?.Stop();
        _speakResetTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1400) };
        _speakResetTimer.Tick += (_, _) =>
        {
            _speakResetTimer?.Stop();
            if (!IsLoaded) return;
            QuoteSpeakButton.Content = "朗读";
            QuoteSpeakButton.IsEnabled = true;
        };
        _speakResetTimer.Start();
    }
}
