using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using SentenceGym.Services;

namespace SentenceGym.Views;

/// <summary>
/// 语法微课：12 节短课。浏览课卡 → 看场景钩子 → 拆三步规则 → 读三个例句与正误对比
/// → 做三道检查 → 用一句造句收尾。音频和发音专项共用 SpeechService。
/// </summary>
public partial class GrammarView : UserControl
{
    private readonly MainWindow _shell;
    private string _filter = "all";
    private bool _showAllLessons;
    private GrammarLesson? _lesson;
    private int _checkIndex;
    private int _checkCorrect;
    private bool _answered;
    private List<GrammarCheckOptionItem> _options = new();
    private List<GrammarDrillItem> _gymItems = new();
    private List<GrammarCheckOptionItem> _gymOptions = new();
    private GrammarDrillItem? _gymItem;
    private string _gymMode = "gentle";
    private string? _gymLessonId;
    private int _gymIndex;
    private int _gymCorrect;
    private int _gymSessionXp;
    private int _gymStreak;
    private int _gymBestInSession;
    private bool _gymAnswered;
    private List<GrammarDrillItem> _speakItems = new();
    private GrammarDrillItem? _speakItem;
    private int _speakIndex;
    private int _speakDone;
    private int _speakSmooth;
    private int _speakSessionXp;
    private bool _speakRated;
    /// <summary>这一句已经跟读了几遍；不录音，只用来对齐「听 → 说 → 再说 → 同步说」的节奏。</summary>
    private int _speakReps;

    public GrammarView(MainWindow shell)
    {
        InitializeComponent();
        _shell = shell;
        Loaded += (_, _) => LoadData();
    }

    private void LoadData()
    {
        int total = GrammarStore.TotalLessons;

        GrammarLesson? next = GrammarStore.Lessons
            .FirstOrDefault(lesson => !GrammarStore.ProgressOf(lesson.Id).Completed);
        var weakLessons = WeakGrammarLessons(3);
        GrammarLesson? heroLesson = weakLessons.Count > 0 ? weakLessons[0].Lesson : next;
        bool weakMode = weakLessons.Count > 0;
        HeroStartButton.Tag = heroLesson ?? GrammarStore.Lessons.FirstOrDefault();
        bool passedToday = RefreshHeroRun(heroLesson, weakMode);
        GrammarLesson? completedToday = CompletedTodayLesson();
        HeroNextText.Text = heroLesson == null
            ? "12 节都已上完，可以随时复看"
            : passedToday
                ? $"今天已通关 · 想加练：第 {heroLesson.Number:00} 节 · {heroLesson.Title}"
                : completedToday != null
                    ? $"今天这一课已看：第 {completedToday.Number:00} 节 · {completedToday.Title}"
                    : weakMode
                        ? $"今天先补：第 {heroLesson.Number:00} 节 · {heroLesson.Title}"
                        : $"今天这一课：第 {heroLesson.Number:00} 节 · {heroLesson.Title}";

        var weakIds = weakLessons.Select(item => item.Lesson.Id).ToHashSet(StringComparer.Ordinal);
        var matching = GrammarStore.Lessons.Where(MatchesFilter).ToList();
        List<GrammarLesson> visibleLessons = matching;
        if (_filter == "all" && !_showAllLessons && matching.Count > 3)
        {
            visibleLessons = new List<GrammarLesson>();
            void AddIfMissing(GrammarLesson? lesson)
            {
                if (lesson == null || visibleLessons.Count >= 3) return;
                if (visibleLessons.All(item => item.Id != lesson.Id))
                    visibleLessons.Add(lesson);
            }

            AddIfMissing(heroLesson);
            AddIfMissing(next);
            foreach (GrammarLesson lesson in matching)
                AddIfMissing(lesson);
        }

        var lessons = visibleLessons
            .Select(lesson => new GrammarCardItem(
                lesson, lesson.Id == next?.Id, weakIds.Contains(lesson.Id), weakMode))
            .ToList();
        LessonList.ItemsSource = lessons;
        EmptyText.Visibility = lessons.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowAllLessonsButton.Visibility = _filter == "all" && matching.Count > 3
            ? Visibility.Visible
            : Visibility.Collapsed;
        ShowAllLessonsButton.Content = _showAllLessons
            ? "收起，只看今天 →"
            : $"展开全部 {matching.Count} 节 →";
        CourseHintText.Text = _filter == "all"
            ? (_showAllLessons ? "全部 12 节都在这里，按顺序上就好" : "先看今天这 3 节，剩下的按顺序")
            : $"当前筛选 {matching.Count} 节";
        FilterRow.Visibility = _filter == "all" && !_showAllLessons
            ? Visibility.Collapsed
            : Visibility.Visible;

        FilterAll.Content = $"全部 {total}";
        FilterBone.Content = $"句子骨架 {Count("句子骨架")}";
        FilterTense.Content = $"时态 {Count("时态")}";
        FilterClause.Content = $"从句 {Count("从句")}";
        FilterNonFinite.Content = $"非谓语 {Count("非谓语")}";
        FilterArticle.Content = $"冠词与介词 {Count("冠词与介词")}";
        RefreshGymStats();
        GymBankText.Text = $"{GrammarDrillBank.Count} 个核心判断 · " +
            (weakLessons.Count > 0 ? "智能抽题，优先补最弱的三课" : "随机抽题，可无限轮转");
        RefreshWeakMap(weakLessons, passedToday);
    }

    /// <summary>
    /// 首屏只讲今天的三步：看一课、刷 5 题、写 1 句。完成一步就点亮一步，
    /// 不把 12 节和 304 题一次性压在用户脸上。
    /// </summary>
    private bool RefreshHeroRun(GrammarLesson? heroLesson, bool weakMode)
    {
        GrammarLesson? completedToday = CompletedTodayLesson();
        bool step1Done = completedToday != null;
        bool step2Done = DataStore.Data.GrammarDrill.TodayCount >= 5;
        bool step3Done = WroteToday();
        bool passed = step1Done && step2Done && step3Done;
        int done = (step1Done ? 1 : 0) + (step2Done ? 1 : 0) + (step3Done ? 1 : 0);

        RunStep1Detail.Text = step1Done
            ? $"第 {completedToday!.Number:00} 节 已看"
            : heroLesson != null ? $"第 {heroLesson.Number:00} 节" : "挑一节复看";
        RunStep2Detail.Text = step2Done
            ? "5 题已完成"
            : $"{Math.Min(DataStore.Data.GrammarDrill.TodayCount, 5)} / 5 题";
        RunStep3Detail.Text = step3Done ? "已留 1 句" : "还差 1 句";

        SetRunStep(RunStep1, RunStep1Mark, "1", step1Done, current: !step1Done);
        SetRunStep(RunStep2, RunStep2Mark, "2", step2Done, current: step1Done && !step2Done);
        SetRunStep(RunStep3, RunStep3Mark, "3", step3Done, current: step1Done && step2Done && !step3Done);

        HeroCompletedText.Text = done.ToString();
        HeroCompletedText.Foreground = passed ? Palette.Success : Palette.Coral;
        HeroProgressBar.Maximum = 3;
        HeroProgressBar.Value = done;
        HeroProgressBar.Foreground = passed ? Palette.Success : Palette.Coral;
        HeroProgressText.Foreground = passed ? Palette.Success : Palette.Muted;
        HeroRunText.Foreground = passed ? Palette.Success : Palette.Muted;
        HeroRunText.FontWeight = passed ? FontWeights.Bold : FontWeights.Normal;
        HeroProgressText.Text = passed
            ? "今天三步已经走完"
            : !step1Done
                ? "先看一课，今天就能走完"
                : !step2Done
                    ? "已经看了一课，接着刷 5 题"
                    : "只差最后一步";

        HeroRunText.Text = done >= 3
            ? "今天 3/3 步 · 已无伤通关"
            : done == 0 ? "今天 0/3 步 · 全程不扣分" : $"今天 {done}/3 步 · 只差 {3 - done} 步";

        HeroStartButton.Content = heroLesson == null && completedToday == null
            ? "从头复看"
            : !step1Done
                ? (weakMode && heroLesson != null ? "先补这一课" : "开始第 1 步")
                : !step2Done
                    ? "第 2 步 · 刷 5 题"
                    : !step3Done ? "第 3 步 · 写 1 句" : "今天通关 · 想再上一节";
        return passed;
    }

    private static void SetRunStep(Border step, TextBlock mark, string number, bool done, bool current)
    {
        step.Opacity = done || current ? 1 : 0.7;
        step.Background = done ? Palette.Lime : current ? Palette.Yellow : Palette.Card;
        step.BorderBrush = done ? Palette.Lime : current ? Palette.Yellow : Palette.Soft;
        mark.Text = done ? "✓" : number;
    }

    private static void SetLessonStep(Border step, TextBlock mark, string number, bool done, bool current)
    {
        step.Opacity = done || current ? 1 : 0.7;
        step.Background = done ? Palette.Lime : current ? Palette.Yellow : Palette.Card;
        step.BorderBrush = done ? Palette.Lime : current ? Palette.Yellow : Palette.Soft;
        mark.Text = done ? "✓" : number;
    }

    private static GrammarLesson? CompletedTodayLesson()
    {
        DateTime today = DateTime.Today;
        return GrammarStore.Lessons
            .Select(lesson => new { Lesson = lesson, Progress = GrammarStore.ProgressOf(lesson.Id) })
            .Where(item => item.Progress.Completed && item.Progress.LastAt?.Date == today)
            .OrderByDescending(item => item.Progress.LastAt)
            .Select(item => item.Lesson)
            .FirstOrDefault();
    }

    private static bool WroteToday()
    {
        Dictionary<string, GrammarLessonStat>? stats = DataStore.Data.GrammarDrill.LessonStats;
        if (stats == null) return false;
        DateTime today = DateTime.Today;
        return stats.Values.Any(stat => !string.IsNullOrWhiteSpace(stat.LastSentence)
            && stat.LastSentenceAt?.Date == today);
    }

    private void ShowAllLessons_Click(object sender, RoutedEventArgs e)
    {
        _showAllLessons = !_showAllLessons;
        LoadData();
    }

    private void RefreshWeakMap(List<GrammarWeakLesson> weakLessons, bool passedToday)
    {
        int practiced = DataStore.Data.GrammarDrill.LessonStats?
            .Values.Count(stat => stat.Attempts >= 2) ?? 0;
        if (practiced == 0)
        {
            WeakPanel.Visibility = Visibility.Collapsed;
            WeakStartButton.Visibility = Visibility.Collapsed;
            WeakStartButton.Tag = null;
            return;
        }

        WeakPanel.Visibility = Visibility.Visible;
        if (weakLessons.Count == 0)
        {
            WeakTitleText.Text = passedToday ? "今天已通关" : "今天先补";
            WeakBadgeText.Text = passedToday ? "不加练也不扣分" : "只挑最该补的，不扣分";
            WeakInlineText.Text = passedToday
                ? "今天三步已经走完。想加练就回去复看；不加练也不扣分。"
                : "目前没有明显弱项。继续保持混合刷题，别只刷自己熟的课。";
            WeakStartButton.Visibility = Visibility.Collapsed;
            WeakStartButton.Tag = null;
            return;
        }

        GrammarWeakLesson first = weakLessons[0];
        string list = string.Join(" · ", weakLessons.Select(item =>
            $"第 {item.Lesson.Number:00} 节 {item.Lesson.Focus} {item.AccuracyText}"));
        if (passedToday)
        {
            WeakTitleText.Text = "想加练？先补";
            WeakBadgeText.Text = "可选 · 不扣分";
            WeakInlineText.Text = $"今天已通关。想多练一点：{list}。点右边直接进最弱的那一课。";
            WeakStartButton.Content = $"加练第 {first.Lesson.Number:00} 节";
        }
        else
        {
            WeakTitleText.Text = "今天先补";
            WeakBadgeText.Text = "只挑最该补的，不扣分";
            WeakInlineText.Text = $"最该补：{list}。点右边直接进最弱的那一课。";
            WeakStartButton.Content = $"先补第 {first.Lesson.Number:00} 节";
        }
        WeakStartButton.Tag = first.Lesson;
        WeakStartButton.Visibility = Visibility.Visible;
    }

    private static List<GrammarWeakLesson> WeakGrammarLessons(int count)
    {
        Dictionary<string, GrammarLessonStat>? stats = DataStore.Data.GrammarDrill.LessonStats;
        if (stats == null || stats.Count == 0) return new List<GrammarWeakLesson>();
        return GrammarStore.Lessons
            .Select(lesson => new
            {
                Lesson = lesson,
                Stat = stats.TryGetValue(lesson.Id, out GrammarLessonStat? stat) ? stat : null
            })
            .Where(item => item.Stat != null && item.Stat.Attempts >= 2)
            .Select(item => new GrammarWeakLesson(item.Lesson, item.Stat!))
            .Where(item => item.Accuracy < 85)
            .OrderBy(item => item.Accuracy)
            .ThenByDescending(item => item.Attempts)
            .Take(count)
            .ToList();
    }

    private void WeakStart_Click(object sender, RoutedEventArgs e)
    {
        if (WeakStartButton.Tag is GrammarLesson lesson)
            StartLesson(lesson);
    }

    private void RefreshGymStats()
    {
        GrammarDrillProgress progress = DataStore.Data.GrammarDrill;
        if (progress.Today?.Date != DateTime.Today)
        {
            progress.Today = DateTime.Today;
            progress.TodayCount = 0;
            DataStore.Save();
        }
        string todayText = progress.TodayCount >= GrammarDrillProgress.DailyGoal
            ? $"今天 {progress.TodayCount} 题 · 目标已完成"
            : $"今天 {progress.TodayCount} / {GrammarDrillProgress.DailyGoal} 题";
        GymStatsText.Text = $"{todayText} · 累计 {progress.Total} · 连对 {progress.CurrentStreak} · 最佳 {progress.BestStreak}";
        GymGoalProgress.Maximum = GrammarDrillProgress.DailyGoal;
        GymGoalProgress.Value = Math.Min(progress.TodayCount, GrammarDrillProgress.DailyGoal);
        GymGoalText.Text = progress.TodayCount switch
        {
            0 => $"每日 {GrammarDrillProgress.DailyGoal} 题 · 从 5 题开始",
            var count when count >= GrammarDrillProgress.DailyGoal => "今日目标已完成 · 继续刷不设上限",
            var count => $"还差 {GrammarDrillProgress.DailyGoal - count} 题达标"
        };

        int due = DataStore.DueGrammarDrillMistakeIds().Count;
        int reviewTake = Math.Min(5, due);
        GymReviewButton.Content = due > 5
            ? $"错题回炉 {reviewTake} / {due} 题"
            : $"错题回炉 {due} 题";
        GymReviewButton.Visibility = due > 0 ? Visibility.Visible : Visibility.Collapsed;

        GrammarSpeakProgress speak = DataStore.Data.GrammarSpeak;
        GymSpeakText.Text = $"口语 {speak.Total} 句 · 说顺 {speak.Smooth}";
    }

    private static int Count(string group) =>
        GrammarStore.Lessons.Count(lesson => string.Equals(lesson.Group, group, StringComparison.Ordinal));

    private bool MatchesFilter(GrammarLesson lesson) =>
        _filter == "all" || string.Equals(lesson.Group, _filter, StringComparison.Ordinal);

    private void Filter_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as RadioButton)?.Tag is not string filter) return;
        _filter = filter;
        LoadData();
    }

    private void HeroRun_Click(object sender, RoutedEventArgs e)
    {
        GrammarLesson? hero = HeroStartButton.Tag as GrammarLesson;
        GrammarLesson? completedToday = CompletedTodayLesson();
        bool step1Done = completedToday != null;
        bool step2Done = DataStore.Data.GrammarDrill.TodayCount >= 5;
        bool step3Done = WroteToday();

        if (!step1Done)
        {
            if (hero != null) StartLesson(hero);
            return;
        }
        if (!step2Done)
        {
            StartGym("gentle");
            return;
        }
        if (!step3Done)
        {
            GrammarLesson? writeLesson = completedToday
                ?? hero
                ?? GrammarStore.Lessons.FirstOrDefault();
            if (writeLesson != null) OpenWritingOnly(writeLesson);
            return;
        }

        GrammarLesson? optionalNext = hero
            ?? GrammarStore.Lessons.FirstOrDefault(lesson => !GrammarStore.ProgressOf(lesson.Id).Completed)
            ?? GrammarStore.Lessons.FirstOrDefault();
        if (optionalNext != null) StartLesson(optionalNext);
    }

    private void StartFirstLesson_Click(object sender, RoutedEventArgs e)
    {
        if (HeroStartButton.Tag is GrammarLesson lesson)
            StartLesson(lesson);
    }

    private void LessonCard_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is GrammarLesson lesson)
            StartLesson(lesson);
    }

    private void StartLesson(GrammarLesson lesson)
    {
        _lesson = lesson;
        _checkIndex = 0;
        _checkCorrect = 0;
        _answered = false;
        _shell.SetHeader("语法微课", "今天只走三步：看一课 → 刷 5 题 → 写 1 句。错了不扣分。");
        Brush accent = AccentFor(lesson.Group);
        LessonNumber.Foreground = accent;
        HookAccent.Background = accent;
        LessonNumber.Text = lesson.Number.ToString("00");
        LessonTitle.Text = lesson.Title;
        LessonGroup.Text = lesson.Group;
        LessonFocus.Text = lesson.Focus;
        HookText.Text = lesson.Hook;
        OutcomeText.Text = $"学完你能：{lesson.Outcome}";
        RuleText.Text = lesson.Rule;
        MnemonicText.Text = lesson.Mnemonic;
        TipText.Text = lesson.Tip;
        StepsList.ItemsSource = lesson.Steps
            .Select((step, index) => new GrammarStepItem(step, index + 1, accent))
            .ToList();
        ExampleList.ItemsSource = lesson.Examples
            .Select((example, index) => new GrammarExampleItem(example, index + 1, accent))
            .ToList();
        ContrastPanel.Visibility = lesson.Contrast == null ? Visibility.Collapsed : Visibility.Visible;
        ContrastWrong.Text = lesson.Contrast?.Wrong ?? "";
        ContrastRight.Text = lesson.Contrast?.Right ?? "";
        ContrastWhy.Text = lesson.Contrast?.Why ?? "";
        FinishMnemonic.Text = lesson.Mnemonic;
        FinishDrillPrompt.Text = lesson.DrillPrompt;
        FinishDrillModel.Text = lesson.DrillModel;
        FinishDrillModelPanel.Visibility = Visibility.Collapsed;
        FinishDrillButton.Visibility = Visibility.Visible;
        FinishDrillButton.Content = "我写好了，对照示范 →";
        string savedSentence = DataStore.Data.GrammarDrill.LessonStats?
            .GetValueOrDefault(lesson.Id)?.LastSentence ?? "";
        FinishDrillInput.Text = savedSentence;
        FinishDrillHint.Text = string.IsNullOrWhiteSpace(savedSentence)
            ? "先自己写一句；写完再点对照。"
            : "上次写的这句已经带回，可以改一改再对照。";
        FinishNextButton.Visibility = Visibility.Visible;
        FinishGymButton.Visibility = Visibility.Visible;

        CheckPanel.Visibility = Visibility.Visible;
        FinishPanel.Visibility = Visibility.Collapsed;
        BrowserPanel.Visibility = Visibility.Collapsed;
        GymPanel.Visibility = Visibility.Collapsed;
        SpeakPanel.Visibility = Visibility.Collapsed;
        LessonPanel.Visibility = Visibility.Visible;
        LessonRunText.Text = $"第 2 步 · 检查 1 / {lesson.Checks.Count}";
        SetLessonStep(LessonStep1, LessonStep1Mark, "1", done: true, current: false);
        SetLessonStep(LessonStep2, LessonStep2Mark, "2", done: false, current: true);
        SetLessonStep(LessonStep3, LessonStep3Mark, "3", done: false, current: false);
        RenderCheck();
        LessonPanel.BringIntoView();
    }

    /// <summary>
    /// 今天只差最后一句：直接展开完成页的写作区，不逼用户重做三道检查。
    /// </summary>
    private void OpenWritingOnly(GrammarLesson lesson)
    {
        StartLesson(lesson);
        CheckPanel.Visibility = Visibility.Collapsed;
        FinishPanel.Visibility = Visibility.Visible;
        FinishTitle.Text = $"最后一步 · {lesson.Focus}";
        FinishSummary.Text = "这一节已经上过。今天不重做检查，只把最后一句写上。";
        FinishNextButton.Visibility = Visibility.Collapsed;
        FinishGymButton.Visibility = Visibility.Collapsed;
        FinishDrillModelPanel.Visibility = Visibility.Collapsed;
        FinishDrillButton.Visibility = Visibility.Visible;
        LessonRunText.Text = "第 3 步 · 留 1 句";
        SetLessonStep(LessonStep1, LessonStep1Mark, "1", done: true, current: false);
        SetLessonStep(LessonStep2, LessonStep2Mark, "2", done: true, current: false);
        SetLessonStep(LessonStep3, LessonStep3Mark, "3", done: false, current: true);
        ScrollToTopWithAir(FinishPanel);
    }

    private void ExamplePlay_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is GrammarExampleItem item)
            SpeechService.TrySpeak(item.Example.English);
    }

    private void ExampleSlow_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is GrammarExampleItem item)
            SpeechService.TrySpeakSlow(item.Example.English);
    }

    private void ListenExamples_Click(object sender, RoutedEventArgs e)
    {
        if (_lesson == null) return;
        _ = SpeechService.SpeakSequenceAsync(_lesson.Examples.Select(example => example.English), 260);
    }

    private void JumpToChecks_Click(object sender, RoutedEventArgs e) => CheckPanel.BringIntoView();

    internal static Brush AccentFor(string group) => Palette.For(group switch
    {
        "句子骨架" => "coral",
        "时态" => "sky",
        "从句" => "purple",
        "非谓语" => "yellow",
        _ => "lime"
    });

    private void RenderCheck()
    {
        if (_lesson == null) return;
        if (_checkIndex >= _lesson.Checks.Count)
        {
            FinishLesson();
            return;
        }

        CheckPanel.Visibility = Visibility.Visible;
        FinishPanel.Visibility = Visibility.Collapsed;
        GrammarCheck check = _lesson.Checks[_checkIndex];
        CheckPrompt.Text = check.Prompt;
        CheckProgress.Value = (_checkIndex + 1) * 100.0 / _lesson.Checks.Count;
        CheckStepText.Text = $"检查 {_checkIndex + 1} / {_lesson.Checks.Count}";
        LessonRunText.Text = $"第 2 步 · 检查 {_checkIndex + 1} / {_lesson.Checks.Count}";
        SetLessonStep(LessonStep1, LessonStep1Mark, "1", done: true, current: false);
        SetLessonStep(LessonStep2, LessonStep2Mark, "2", done: false, current: true);
        SetLessonStep(LessonStep3, LessonStep3Mark, "3", done: false, current: false);
        CheckFeedback.Text = "";
        CheckNextButton.Visibility = Visibility.Collapsed;
        CheckOptions.IsEnabled = true;
        _answered = false;

        _options = check.Options.Select((text, index) => new GrammarCheckOptionItem
        {
            Text = text,
            Index = index,
            Label = index switch { 0 => "A", 1 => "B", _ => "C" },
            BackgroundBrush = (Brush)FindResource("CardBrush")
        }).ToList();
        CheckOptions.ItemsSource = _options;
    }

    private void CheckOption_Click(object sender, RoutedEventArgs e)
    {
        if (_answered || _lesson == null) return;
        if ((sender as Button)?.Tag is not GrammarCheckOptionItem picked) return;
        GrammarCheck check = _lesson.Checks[_checkIndex];
        bool correct = picked.Index == check.AnswerIndex;
        _answered = true;
        if (correct) _checkCorrect++;

        Brush successSoft = (Brush)FindResource("SuccessSoftBrush");
        Brush dangerSoft = (Brush)FindResource("DangerSoftBrush");
        foreach (GrammarCheckOptionItem option in _options)
        {
            option.BackgroundBrush = option.Index == check.AnswerIndex
                ? successSoft
                : option.Index == picked.Index
                    ? dangerSoft
                    : (Brush)FindResource("CardBrush");
        }
        CheckOptions.Items.Refresh();
        CheckOptions.IsEnabled = false;

        string correctText = check.Options[check.AnswerIndex];
        string checkId = $"{_lesson.Id}:check:{_checkIndex}";
        if (correct)
            MistakeBook.MarkCorrect(MistakeBook.Grammar, checkId);
        else
            MistakeBook.RecordWrong(MistakeBook.Grammar, checkId, _lesson.Id, _lesson.Title,
                check.Prompt, correctText, MistakeBook.ReasonGrammar);
        DataStore.Save();
        CheckFeedback.Text = correct
            ? $"✓ 对了。{check.Explain}"
            : $"✗ 正确答案是 {correctText}。{check.Explain}";
        CheckFeedback.Foreground = correct
            ? (Brush)FindResource("SuccessBrush")
            : (Brush)FindResource("DangerBrush");
        CheckNextButton.Visibility = Visibility.Visible;
        CheckNextButton.Content = _checkIndex == _lesson.Checks.Count - 1 ? "看结果 →" : "下一题 →";
        ScrollIntoViewWithAir(CheckNextButton);
    }

    private void ScrollIntoViewWithAir(FrameworkElement element, double air = 54)
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            element.BringIntoView();
            ScrollViewer? scroller = FindAncestor<ScrollViewer>(element);
            if (scroller != null)
                scroller.ScrollToVerticalOffset(scroller.VerticalOffset + air);
        }));
    }

    /// <summary>
    /// 把一整块面板的顶部对齐到视口，适合完成页这种比一屏还高的卡片。
    /// </summary>
    private void ScrollToTopWithAir(FrameworkElement element, double air = 24)
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            ScrollViewer? scroller = FindAncestor<ScrollViewer>(element);
            if (scroller == null)
            {
                element.BringIntoView();
                return;
            }
            scroller.UpdateLayout();
            Point point = element.TranslatePoint(new Point(0, 0), scroller);
            scroller.ScrollToVerticalOffset(Math.Max(0, scroller.VerticalOffset + point.Y - air));
        }));
    }

    private static T? FindAncestor<T>(DependencyObject? start) where T : DependencyObject
    {
        while (start != null)
        {
            if (start is T match) return match;
            start = VisualTreeHelper.GetParent(start);
        }
        return null;
    }

    private void CheckNext_Click(object sender, RoutedEventArgs e)
    {
        _checkIndex++;
        RenderCheck();
    }

    private void FinishLesson()
    {
        if (_lesson == null) return;
        CheckPanel.Visibility = Visibility.Collapsed;
        FinishPanel.Visibility = Visibility.Visible;
        FinishTitle.Text = _lesson.Focus;
        FinishSummary.Text = $"检查 {_checkCorrect} / {_lesson.Checks.Count} 走完 · 不扣分 · 再留一句就收工。";
        GrammarStore.MarkCompleted(_lesson, _checkCorrect, _lesson.Checks.Count);
        FinishNextButton.Content = NextLesson() == null ? "回到列表" : "下一节 →";
        FinishNextButton.Visibility = Visibility.Visible;
        FinishGymButton.Visibility = Visibility.Visible;
        LessonRunText.Text = "第 3 步 · 留 1 句";
        SetLessonStep(LessonStep1, LessonStep1Mark, "1", done: true, current: false);
        SetLessonStep(LessonStep2, LessonStep2Mark, "2", done: true, current: false);
        SetLessonStep(LessonStep3, LessonStep3Mark, "3", done: false, current: true);
        FinishDrillModelPanel.Visibility = Visibility.Collapsed;
        FinishDrillButton.Visibility = Visibility.Visible;
        FinishDrillButton.Content = "我写好了，对照示范 →";
        string savedSentence = DataStore.Data.GrammarDrill.LessonStats?
            .GetValueOrDefault(_lesson.Id)?.LastSentence ?? "";
        FinishDrillInput.Text = savedSentence;
        FinishDrillHint.Text = string.IsNullOrWhiteSpace(savedSentence)
            ? "先自己写一句；写完再点对照。"
            : "上次写的这句已经带回，可以改一改再对照。";
        ScrollToTopWithAir(FinishPanel);
    }

    private void ShowDrillModel_Click(object sender, RoutedEventArgs e)
    {
        if (_lesson == null) return;
        string sentence = FinishDrillInput.Text.Trim();
        if (sentence.Length > 0)
        {
            DataStore.SaveGrammarSentence(_lesson.Id, sentence);
            LessonRunText.Text = "3/3 步 · 这一关通关";
            SetLessonStep(LessonStep1, LessonStep1Mark, "1", done: true, current: false);
            SetLessonStep(LessonStep2, LessonStep2Mark, "2", done: true, current: false);
            SetLessonStep(LessonStep3, LessonStep3Mark, "3", done: true, current: false);
        }
        FinishDrillHint.Text = sentence.Length == 0
            ? "这次先看示范；下一次试着先自己写一句，再对照。"
            : "这句已经留在这节课里。边对照边改：主语、谓语、修饰语各归位了吗？";
        FinishDrillModelPanel.Visibility = Visibility.Visible;
        FinishDrillButton.Visibility = Visibility.Collapsed;
        ScrollIntoViewWithAir(FinishDrillPlayButton);
    }

    private void FinishDrillInput_TextChanged(object sender, TextChangedEventArgs e)
    {
        int length = FinishDrillInput.Text.Trim().Length;
        FinishDrillHint.Text = length == 0
            ? "先自己写一句；写完再点对照。"
            : $"已写 {length} 个字符 · 点「对照示范」看差别。";
    }

    private void DrillPlay_Click(object sender, RoutedEventArgs e)
    {
        if (_lesson != null) SpeechService.TrySpeak(_lesson.DrillModel);
    }

    private GrammarLesson? NextLesson()
    {
        if (_lesson == null) return null;
        int index = GrammarStore.Lessons.ToList().FindIndex(item => item.Id == _lesson.Id);
        return index >= 0 && index + 1 < GrammarStore.Lessons.Count
            ? GrammarStore.Lessons[index + 1]
            : null;
    }

    private void FinishNext_Click(object sender, RoutedEventArgs e)
    {
        GrammarLesson? next = NextLesson();
        if (next == null) BackToBrowser_Click(sender, e);
        else StartLesson(next);
    }

    private void RestartLesson_Click(object sender, RoutedEventArgs e)
    {
        if (_lesson != null) StartLesson(_lesson);
    }

    private void StartGym_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is string mode)
            StartGym(mode);
    }

    private void StartLessonGym_Click(object sender, RoutedEventArgs e)
    {
        if (_lesson != null) StartGym("mild", _lesson.Id);
    }

    private void StartGym(string mode, string? lessonId = null)
    {
        _gymMode = mode;
        _gymLessonId = lessonId;
        int wanted = mode switch
        {
            "gentle" => 5,
            "mild" => 10,
            "normal" => 20,
            _ => 5
        };

        IEnumerable<GrammarDrillItem> pool = GrammarDrillBank.Items;
        if (lessonId != null)
            pool = pool.Where(item => string.Equals(item.LessonId, lessonId, StringComparison.Ordinal));
        if (mode == "gentle")
            pool = pool.Where(item => item.Difficulty == 1);
        else if (mode == "mild")
            pool = pool.Where(item => item.Difficulty <= 2);

        if (mode == "review")
        {
            var byId = GrammarDrillBank.Items.ToDictionary(item => item.Id, StringComparer.Ordinal);
            _gymItems = DataStore.DueGrammarDrillMistakeIds()
                .Where(byId.ContainsKey)
                .Select(id => byId[id])
                .Take(5)
                .ToList();
        }
        else
        {
            _gymItems = BuildGymItems(pool, wanted, lessonId);
        }
        _gymIndex = 0;
        _gymCorrect = 0;
        _gymSessionXp = 0;
        _gymStreak = 0;
        _gymBestInSession = 0;
        _gymAnswered = false;

        GymModeText.Text = mode switch
        {
            "gentle" => "无痛刷题 · 只做最简单的判断",
            "mild" => "微痛刷题 · 判断 + 结构",
            "normal" => "正常刷题 · 主语、结构、正误混合",
            _ => "错题回炉 · 只刷刚错过的判断"
        };
        GymStreakText.Text = "连对 0 · +0 XP";
        _shell.SetHeader("语法刷题", mode == "review"
            ? "错题回炉：只刷自己错过的判断，连续答对两次就移出队列。"
            : "一次只判断一件事：无痛 5 题、微痛 10 题、正常 20 题；答完立刻给反馈。");
        BrowserPanel.Visibility = Visibility.Collapsed;
        LessonPanel.Visibility = Visibility.Collapsed;
        SpeakPanel.Visibility = Visibility.Collapsed;
        GymPanel.Visibility = Visibility.Visible;

        if (_gymItems.Count == 0)
        {
            GymQuestionPanel.Visibility = Visibility.Collapsed;
            GymFinishPanel.Visibility = Visibility.Visible;
            GymCounterText.Text = mode == "review" ? "回炉队列为空" : "本组完成";
            GymFinishTitle.Text = mode == "review" ? "没有待回炉的错题" : "这一档暂时没有题";
            GymFinishScore.Text = "0 / 0";
            GymFinishSummary.Text = mode == "review"
                ? "先刷一组，答错的题会自动进回炉队列。"
                : "换一档试试，题库会从 12 节里重新抽。";
            return;
        }

        RenderGymQuestion();
        GymPanel.BringIntoView();
    }

    private static List<GrammarDrillItem> BuildGymItems(
        IEnumerable<GrammarDrillItem> pool, int wanted, string? lessonId)
    {
        var shuffled = pool.ToList();
        Shuffle(shuffled);
        if (lessonId != null || shuffled.Count <= wanted)
            return shuffled.Take(Math.Min(wanted, shuffled.Count)).ToList();

        var weakIds = WeakGrammarLessons(3)
            .Select(item => item.Lesson.Id)
            .ToHashSet(StringComparer.Ordinal);
        if (weakIds.Count == 0)
            return shuffled.Take(wanted).ToList();

        int weakTake = Math.Min(wanted, Math.Max(1, (int)Math.Ceiling(wanted * 0.6)));
        var weakPool = shuffled
            .Where(item => weakIds.Contains(item.LessonId))
            .Take(weakTake)
            .ToList();
        var selectedIds = weakPool.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        var rest = shuffled
            .Where(item => !selectedIds.Contains(item.Id))
            .Take(wanted - weakPool.Count)
            .ToList();
        weakPool.AddRange(rest);
        return weakPool;
    }

    private static void Shuffle<T>(IList<T> items)
    {
        var random = new Random();
        for (int i = items.Count - 1; i > 0; i--)
        {
            int swap = random.Next(i + 1);
            (items[i], items[swap]) = (items[swap], items[i]);
        }
    }

    private void RenderGymQuestion()
    {
        if (_gymIndex >= _gymItems.Count)
        {
            FinishGym();
            return;
        }

        _gymItem = _gymItems[_gymIndex];
        _gymAnswered = false;
        GymQuestionPanel.Visibility = Visibility.Visible;
        GymFinishPanel.Visibility = Visibility.Collapsed;
        GymCounterText.Text = $"第 {_gymIndex + 1} / {_gymItems.Count} 题";
        GymProgress.Value = _gymItems.Count == 0 ? 0 : _gymIndex * 100.0 / _gymItems.Count;
        GymStreakText.Text = $"连对 {_gymStreak} · +{_gymSessionXp} XP";

        GrammarLesson? lesson = GrammarStore.Lessons
            .FirstOrDefault(item => string.Equals(item.Id, _gymItem.LessonId, StringComparison.Ordinal));
        GymLessonTag.Text = lesson == null
            ? ""
            : $"第 {lesson.Number:00} 节 · {lesson.Title}";

        GymSentence.Text = _gymItem.Sentence;
        GymSentence.Visibility = _gymItem.Sentence.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        GymChinese.Text = _gymItem.Chinese;
        GymChinese.Visibility = _gymItem.Chinese.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        GymPrompt.Text = _gymItem.Prompt;
        GymKindText.Text = KindLabel(_gymItem.Kind);

        _gymOptions = _gymItem.Options
            .Select((text, index) => new GrammarCheckOptionItem
            {
                Label = ((char)('A' + index)).ToString(),
                Text = DisplayOption(text),
                Index = index,
                BackgroundBrush = Palette.Card
            })
            .ToList();
        GymOptions.ItemsSource = _gymOptions;
        GymOptions.IsEnabled = true;
        GymFeedback.Text = "";
        GymFeedback.Foreground = Palette.Ink;
        GymNextButton.Visibility = Visibility.Collapsed;
        GymNextButton.Content = _gymIndex == _gymItems.Count - 1 ? "看结果 →" : "下一题 →";
        GymQuestionPanel.BringIntoView();
    }

    private static string DisplayOption(string text)
    {
        string trimmed = text.Trim();
        return trimmed.Length > 3 && char.IsLetter(trimmed[0]) && trimmed[1] == '.' && trimmed[2] == ' '
            ? trimmed[3..].TrimStart()
            : trimmed;
    }

    private static string KindLabel(string kind) => kind switch
    {
        "subject" => "只判断：主语",
        "predicate" => "只判断：谓语",
        "object" => "只判断：宾语",
        "predicative" => "只判断：表语",
        "adverbial" => "只判断：状语",
        "stem" => "只判断：主干顺序",
        "meaning" => "只判断：中文意思",
        "english" => "只判断：对应英文",
        "remove-adverb" => "只判断：去掉状语",
        "move-adverb" => "只判断：谁可以移动",
        "subject-head" => "只判断：主语中心词",
        "main-clause" => "只判断：主句",
        "object-clause" => "只判断：宾语从句",
        "contrast" => "只判断：哪句更自然",
        "contrast-why" => "只判断：为什么这句不对",
        "check" => "只判断：这一节的坑",
        _ => "只判断一件事"
    };

    private void GymOption_Click(object sender, RoutedEventArgs e)
    {
        if (_gymAnswered || _gymItem == null) return;
        if (sender is not Button { Tag: GrammarCheckOptionItem option }) return;

        _gymAnswered = true;
        GymOptions.IsEnabled = false;
        bool correct = option.Index == _gymItem.AnswerIndex;
        if (correct)
        {
            _gymCorrect++;
            _gymStreak++;
            _gymBestInSession = Math.Max(_gymBestInSession, _gymStreak);
        }
        else
        {
            _gymStreak = 0;
        }

        int xp = DataStore.RecordGrammarDrill(_gymItem.Id, correct, _gymStreak);
        _gymSessionXp += xp;
        _shell.RefreshChrome();
        RefreshGymStats();

        string queueNote = "";
        if (correct && _gymMode == "review")
        {
            GrammarDrillProgress progress = DataStore.Data.GrammarDrill;
            queueNote = progress.Mistakes != null
                        && progress.Mistakes.TryGetValue(_gymItem.Id, out GrammarDrillMistake? mistake)
                ? $" · 回炉清账 {mistake.Clears}/2"
                : " · 已移出回炉队列";
        }
        else if (!correct)
        {
            queueNote = " · 已进回炉队列";
        }

        string answer = _gymItem.Options[_gymItem.AnswerIndex];
        GymFeedback.Foreground = correct ? Palette.Success : Palette.Danger;
        GymFeedback.Text = correct
            ? $"✓ 对了 · 连对 {_gymStreak} 题 · +{xp} XP{queueNote}　{_gymItem.Explain}"
            : $"✗ 正确答案是「{DisplayOption(answer)}」· 仍有 +{xp} XP{queueNote}　{_gymItem.Explain}";
        GymStreakText.Text = $"连对 {_gymStreak} · +{_gymSessionXp} XP";
        GymNextButton.Visibility = Visibility.Visible;
        ScrollIntoViewWithAir(GymNextButton, 34);
    }

    private void GymNext_Click(object sender, RoutedEventArgs e)
    {
        _gymIndex++;
        RenderGymQuestion();
    }

    private void FinishGym()
    {
        GymQuestionPanel.Visibility = Visibility.Collapsed;
        GymFinishPanel.Visibility = Visibility.Visible;
        GymCounterText.Text = "本组完成";
        GymProgress.Value = 100;
        GrammarDrillProgress progress = DataStore.Data.GrammarDrill;
        int total = _gymItems.Count;
        int due = DataStore.DueGrammarDrillMistakeIds().Count;
        GymFinishTitle.Text = _gymMode == "review"
            ? _gymCorrect == total
                ? "回炉全对，这几道已经稳了"
                : "回炉了一遍，错题还留着"
            : _gymCorrect == total
                ? "全对，这组已经很稳"
                : _gymCorrect >= total * 0.6
                    ? "刷完了，主干越来越顺"
                    : "刷完了，错题已经顺手讲清";
        GymFinishScore.Text = $"{total} / {total}";
        string goalText = progress.TodayCount >= GrammarDrillProgress.DailyGoal
            ? $"今天 {GrammarDrillProgress.DailyGoal} 题目标已完成"
            : $"今天 {progress.TodayCount} / {GrammarDrillProgress.DailyGoal} 题 · 还差 {GrammarDrillProgress.DailyGoal - progress.TodayCount} 题达标";
        string reviewText = _gymMode == "review"
            ? $"本次回炉 {total} 道 · 待回炉 {due} 道"
            : $"待回炉 {due} 道 · 答错会自动排队";
        GymFinishSummary.Text = $"答对 {_gymCorrect} · 本组最高连对 {_gymBestInSession} · +{_gymSessionXp} XP\n{goalText} · {reviewText}";
        RefreshGymStats();
        GymAgainButton.Content = _gymMode == "review" && due > 0 ? "再回炉一组" : "再来一组";
        GymFinishPanel.BringIntoView();
    }

    private void GymAgain_Click(object sender, RoutedEventArgs e)
    {
        if (_gymMode == "review" && DataStore.DueGrammarDrillMistakeIds().Count == 0)
        {
            StartGym("gentle");
            return;
        }
        StartGym(_gymMode, _gymLessonId);
    }

    private void StartSpeak_Click(object sender, RoutedEventArgs e) => StartSpeak();

    private void StartSpeak()
    {
        var random = new Random();
        var candidates = GrammarDrillBank.Items
            .Where(item => item.Sentence.Trim().Length > 0 && item.Chinese.Trim().Length > 0)
            .GroupBy(item => item.Sentence.Trim(), StringComparer.Ordinal)
            .Select(group => group.First())
            .ToList();
        for (int i = candidates.Count - 1; i > 0; i--)
        {
            int swap = random.Next(i + 1);
            (candidates[i], candidates[swap]) = (candidates[swap], candidates[i]);
        }

        _speakItems = candidates.Take(3).ToList();
        _speakIndex = 0;
        _speakDone = 0;
        _speakSmooth = 0;
        _speakSessionXp = 0;
        _speakRated = false;

        SpeakModeText.Text = "开口练 · 先自己说，再看原句";
        SpeakStatsText.Text = "说顺 0 · +0 XP";
        _shell.SetHeader("语法开口", "先看中文提示自己说，再点开原句跟读；说顺了 +6 XP，跳过也有 +2 XP 参与奖。");
        BrowserPanel.Visibility = Visibility.Collapsed;
        LessonPanel.Visibility = Visibility.Collapsed;
        GymPanel.Visibility = Visibility.Collapsed;
        SpeakPanel.Visibility = Visibility.Visible;

        if (_speakItems.Count == 0)
        {
            SpeakQuestionPanel.Visibility = Visibility.Collapsed;
            SpeakFinishPanel.Visibility = Visibility.Visible;
            SpeakCounterText.Text = "暂时没有可开口的句子";
            SpeakFinishTitle.Text = "题库里还没有可开口的句子";
            SpeakFinishScore.Text = "0 / 0";
            SpeakFinishSummary.Text = "先回去刷几道判断题，再回来开口。";
            return;
        }

        RenderSpeakQuestion();
        SpeakPanel.BringIntoView();
    }

    private void RenderSpeakQuestion()
    {
        if (_speakIndex >= _speakItems.Count)
        {
            FinishSpeak();
            return;
        }

        _speakItem = _speakItems[_speakIndex];
        _speakRated = false;
        ResetSpeakReps();
        SpeakQuestionPanel.Visibility = Visibility.Visible;
        SpeakFinishPanel.Visibility = Visibility.Collapsed;
        SpeakCounterText.Text = $"第 {_speakIndex + 1} / {_speakItems.Count} 句";
        SpeakProgress.Value = _speakItems.Count == 0 ? 0 : _speakDone * 100.0 / _speakItems.Count;
        SpeakStatsText.Text = $"说顺 {_speakSmooth} · +{_speakSessionXp} XP";

        GrammarLesson? lesson = GrammarStore.Lessons
            .FirstOrDefault(item => string.Equals(item.Id, _speakItem.LessonId, StringComparison.Ordinal));
        SpeakLessonTag.Text = lesson == null
            ? ""
            : $"第 {lesson.Number:00} 节 · {lesson.Title}";
        SpeakKindText.Text = "中文 → 英文";
        SpeakChinese.Text = _speakItem.Chinese;
        SpeakEnglish.Text = "";
        SpeakEnglishPanel.Visibility = Visibility.Collapsed;
        SpeakRevealButton.Visibility = Visibility.Visible;
        SpeakRatePanel.Visibility = Visibility.Collapsed;
        SpeakNextButton.Visibility = Visibility.Collapsed;
        SpeakFeedback.Text = "";
        SpeakFeedback.Foreground = Palette.Ink;
        ScrollSpeakToTop();
    }

    private void ScrollSpeakToTop()
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            ScrollViewer? scroller = FindAncestor<ScrollViewer>(SpeakQuestionPanel);
            if (scroller != null) scroller.ScrollToTop();
        }));
    }

    private void SpeakReveal_Click(object sender, RoutedEventArgs e)
    {
        if (_speakItem == null || _speakRated) return;
        SpeakEnglish.Text = _speakItem.Sentence;
        SpeakEnglishPanel.Visibility = Visibility.Visible;
        SpeakRevealButton.Visibility = Visibility.Collapsed;
        SpeakRatePanel.Visibility = Visibility.Visible;
        SpeakFeedback.Text = "不录音、不评分：跟着三遍走完，自己判顺不顺。";
        SpeakFeedback.Foreground = Palette.Ink;
        SpeechService.TrySpeak(_speakItem.Sentence);
    }

    private void SpeakPlay_Click(object sender, RoutedEventArgs e)
    {
        if (_speakItem != null) SpeechService.TrySpeak(_speakItem.Sentence);
    }

    private void SpeakSlow_Click(object sender, RoutedEventArgs e)
    {
        if (_speakItem != null) SpeechService.TrySpeakSlow(_speakItem.Sentence);
    }

    private void SpeakRep_Click(object sender, RoutedEventArgs e)
    {
        if (_speakItem == null) return;

        if (_speakReps >= 3)
        {
            _speakReps = 0;
            SpeakFeedback.Text = "从头再来一遍：先听，再跟着说。";
            SpeakFeedback.Foreground = Palette.Muted;
        }

        _speakReps++;
        SpeechService.TrySpeak(_speakItem.Sentence);

        SpeakRepDots.Text = string.Join(" ", Enumerable.Range(1, 3).Select(i => i <= _speakReps ? "●" : "○"));
        if (_speakReps == 1)
        {
            SpeakRepHint.Text = "第 1 遍 · 看着句子跟读，慢半拍也没关系";
            SpeakRepHint.Foreground = Palette.Muted;
            SpeakRepButton.Content = "开始第 2 遍 ▶";
        }
        else if (_speakReps == 2)
        {
            SpeakRepHint.Text = "第 2 遍 · 把句子遮住，只听原声跟";
            SpeakRepHint.Foreground = Palette.Muted;
            SpeakRepButton.Content = "开始第 3 遍 ▶";
        }
        else
        {
            SpeakRepHint.Text = "第 3 遍 · 跟原声同步说，别停；三遍到位就可以判了";
            SpeakRepHint.Foreground = Palette.Success;
            SpeakRepButton.Content = "再来一遍 ↺";
        }
    }

    /// <summary>换句/换页时把跟读进度收干净。</summary>
    private void ResetSpeakReps()
    {
        _speakReps = 0;
        if (SpeakRepDots != null) SpeakRepDots.Text = "○ ○ ○";
        if (SpeakRepButton != null) SpeakRepButton.Content = "开始第 1 遍 ▶";
        if (SpeakRepHint != null)
        {
            SpeakRepHint.Text = "① 看句子跟读 → ② 遮住句子再说 → ③ 跟原声同步说";
            SpeakRepHint.Foreground = Palette.Muted;
        }
    }

    private void SpeakSmooth_Click(object sender, RoutedEventArgs e)
    {
        if (_speakItem == null || _speakRated) return;
        _speakRated = true;
        int xp = DataStore.RecordGrammarSpeak(true);
        _speakSessionXp += xp;
        _speakSmooth++;
        _speakDone++;
        _shell.RefreshChrome();
        RefreshGymStats();

        SpeakStatsText.Text = $"说顺 {_speakSmooth} · +{_speakSessionXp} XP";
        SpeakFeedback.Text = $"✓ 记下了 +{xp} XP · 这句说顺了";
        SpeakFeedback.Foreground = Palette.Success;
        SpeakRatePanel.Visibility = Visibility.Collapsed;
        SpeakNextButton.Content = _speakIndex == _speakItems.Count - 1 ? "看结果 →" : "下一句 →";
        SpeakNextButton.Visibility = Visibility.Visible;
        SpeakNextButton.BringIntoView();
    }

    private void SpeakRetry_Click(object sender, RoutedEventArgs e)
    {
        if (_speakItem == null || _speakRated) return;
        ResetSpeakReps();
        SpeakEnglishPanel.Visibility = Visibility.Collapsed;
        SpeakRatePanel.Visibility = Visibility.Collapsed;
        SpeakRevealButton.Visibility = Visibility.Visible;
        SpeakFeedback.Text = "先听一遍原句，跟着读两遍，再点「看原句」对照。";
        SpeakFeedback.Foreground = Palette.Ink;
        SpeechService.TrySpeak(_speakItem.Sentence);
        SpeakRevealButton.BringIntoView();
    }

    private void SpeakSkip_Click(object sender, RoutedEventArgs e)
    {
        if (_speakItem == null || _speakRated) return;
        _speakRated = true;
        int xp = DataStore.RecordGrammarSpeak(false);
        _speakSessionXp += xp;
        _speakDone++;
        _shell.RefreshChrome();
        RefreshGymStats();

        SpeakStatsText.Text = $"说顺 {_speakSmooth} · +{_speakSessionXp} XP";
        SpeakFeedback.Text = $"先跳过 · +{xp} XP 参与奖，下一句继续";
        SpeakFeedback.Foreground = Palette.Muted;
        SpeakRatePanel.Visibility = Visibility.Collapsed;
        SpeakNextButton.Content = _speakIndex == _speakItems.Count - 1 ? "看结果 →" : "下一句 →";
        SpeakNextButton.Visibility = Visibility.Visible;
        SpeakNextButton.BringIntoView();
    }

    private void SpeakNext_Click(object sender, RoutedEventArgs e)
    {
        _speakIndex++;
        RenderSpeakQuestion();
    }

    private void FinishSpeak()
    {
        ResetSpeakReps();
        SpeakQuestionPanel.Visibility = Visibility.Collapsed;
        SpeakFinishPanel.Visibility = Visibility.Visible;
        SpeakCounterText.Text = "本组完成";
        SpeakProgress.Value = 100;
        GrammarSpeakProgress progress = DataStore.Data.GrammarSpeak;
        int total = _speakItems.Count;
        SpeakFinishTitle.Text = _speakSmooth == total
            ? "三句都顺了，嘴上开始有感觉"
            : _speakSmooth > 0
                ? "说完了，能开口就是进展"
                : "三句都试过了，先把嘴张开";
        SpeakFinishScore.Text = $"{total} / {total}";
        SpeakFinishSummary.Text =
            $"说顺 {_speakSmooth} · 跳过 {total - _speakSmooth} · +{_speakSessionXp} XP\n口语累计 {progress.Total} 句 · 说顺 {progress.Smooth} 句";
        SpeakStatsText.Text = $"说顺 {_speakSmooth} · +{_speakSessionXp} XP";
        RefreshGymStats();
        SpeakFinishPanel.BringIntoView();
    }

    private void SpeakAgain_Click(object sender, RoutedEventArgs e) => StartSpeak();

    private void BackToBrowser_Click(object sender, RoutedEventArgs e)
    {
        ResetSpeakReps();
        LessonPanel.Visibility = Visibility.Collapsed;
        GymPanel.Visibility = Visibility.Collapsed;
        SpeakPanel.Visibility = Visibility.Collapsed;
        BrowserPanel.Visibility = Visibility.Visible;
        _shell.SetHeader("语法微课", "今天只走三步：看一课 → 刷 5 题 → 写 1 句。错了不扣分。");
        _lesson = null;
        LoadData();
        ScrollToTopWithAir(BrowserPanel, 0);
    }
}

public sealed class GrammarCardItem
{
    public GrammarCardItem(GrammarLesson lesson, bool isNext, bool isWeak, bool weakMode)
    {
        Lesson = lesson;
        GrammarProgress progress = GrammarStore.ProgressOf(lesson.Id);
        GrammarLessonStat? stat = DataStore.Data.GrammarDrill.LessonStats?
            .GetValueOrDefault(lesson.Id);
        int attempts = stat?.Attempts ?? 0;
        int correct = stat?.Correct ?? 0;
        double accuracy = attempts == 0 ? 0 : correct * 100.0 / attempts;
        Percent = progress.Completed ? 100 : 0;
        string progressText = attempts == 0
            ? (progress.Completed
                ? $"已完成 · 检查 {progress.Correct}/{progress.Total} · 还没练"
                : "未开始")
            : $"{(progress.Completed ? "已完成 · " : "")}练了 {attempts} 题 · 正确率 {accuracy:0}%";
        ProgressText = string.IsNullOrWhiteSpace(stat?.LastSentence)
            ? progressText
            : progressText + " · 留了 1 句";
        ActionText = isWeak
            ? "最该补这一课"
            : progress.Completed
                ? "可以复看"
                : isNext ? (weakMode ? "下一节新课" : "今天先上这一节") : "按顺序上";
        ButtonText = progress.Completed ? "复看这一节" : "开始上课";
    }

    public GrammarLesson Lesson { get; }
    public string Group => Lesson.Group;
    public string NumberText => Lesson.Number.ToString("00");
    public string OutcomeText => $"学完能：{Lesson.Outcome}";
    public string MetaText => $"{Lesson.Examples.Count} 个拆句 · {Lesson.Checks.Count} 道检查 · 1 个造句";
    public double Percent { get; }
    public string ProgressText { get; }
    public string ActionText { get; }
    public string ButtonText { get; }
    public Brush AccentBrush => GrammarView.AccentFor(Lesson.Group);
}

public sealed class GrammarWeakLesson
{
    public GrammarWeakLesson(GrammarLesson lesson, GrammarLessonStat stat)
    {
        Lesson = lesson;
        Attempts = stat.Attempts;
        Accuracy = stat.Accuracy;
    }

    public GrammarLesson Lesson { get; }
    public int Attempts { get; }
    public double Accuracy { get; }
    public string AccuracyText => $"{Accuracy:0}%";
}

public sealed class GrammarStepItem
{
    public GrammarStepItem(GrammarStep step, int number, Brush accent)
    {
        Step = step;
        NumberText = number.ToString();
        AccentBrush = accent;
    }

    public GrammarStep Step { get; }
    public string NumberText { get; }
    public Brush AccentBrush { get; }
}

public sealed class GrammarExampleItem
{
    public GrammarExampleItem(GrammarExample example, int number, Brush accent)
    {
        Example = example;
        NumberText = $"例句 {number}";
        AccentBrush = accent;
        Parts = example.Parts.Select(part => new GrammarPartItem(part)).ToList();
    }

    public GrammarExample Example { get; }
    public string NumberText { get; }
    public Brush AccentBrush { get; }
    public List<GrammarPartItem> Parts { get; }
}

public sealed class GrammarPartItem
{
    public GrammarPartItem(GrammarPart part)
    {
        Text = part.Text;
        Role = part.Role;
    }

    public string Text { get; }
    public string Role { get; }
    public Brush RoleBrush => Palette.For(Role switch
    {
        var role when role.Contains("主语") => "coral",
        var role when role.Contains("谓语") || role.Contains("系动词") => "lime",
        var role when role.Contains("宾语") => "sky",
        var role when role.Contains("表语") => "yellow",
        var role when role.Contains("状语") => "purple",
        var role when role.Contains("从句") => "purple",
        _ => "sky"
    });
}

public sealed class GrammarCheckOptionItem
{
    public string Label { get; set; } = "";
    public string Text { get; set; } = "";
    public int Index { get; set; }
    public Brush BackgroundBrush { get; set; } = Palette.Card;
}

