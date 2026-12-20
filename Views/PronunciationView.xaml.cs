using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using SentenceGym.Services;

namespace SentenceGym.Views;

/// <summary>
/// 发音专项：课程卡浏览 + 单节练习。练习顺序固定为
/// 听辨（可跳过）→ 成对跟读 → 放进句子，完成状态写入 AppData.Pronunciation。
/// </summary>
public partial class PronunciationView : UserControl
{
    private readonly MainWindow _shell;
    private string _filter = "all";
    private PronunciationLesson? _lesson;
    private List<PronunciationStep> _steps = new();
    private int _stepIndex;
    private int _quizCorrect;
    private int _quizTotal;
    private bool _answered;
    private bool _targetIsB;

    public PronunciationView(MainWindow shell)
    {
        InitializeComponent();
        _shell = shell;
        Loaded += (_, _) => LoadData();
    }

    private void LoadData()
    {
        int total = PronunciationStore.TotalLessons;
        int completed = PronunciationStore.CompletedLessons;
        HeroCompletedText.Text = completed.ToString();
        HeroProgressBar.Value = total == 0 ? 0 : completed * 100.0 / total;
        HeroProgressText.Text = total == 0
            ? "内容资源没有加载出来"
            : completed >= total
                ? "全部完成，随时回来复练"
                : $"完成 {completed} 节 · 还剩 {total - completed} 节";

        PronunciationLesson? next = PronunciationStore.Lessons
            .FirstOrDefault(lesson => !PronunciationStore.ProgressOf(lesson.Id).Completed);
        HeroStartButton.Content = next == null
            ? "从头复练"
            : $"从第 {next.Number} 节开始";
        HeroStartButton.Tag = next ?? PronunciationStore.Lessons.FirstOrDefault();

        var lessons = PronunciationStore.Lessons
            .Where(MatchesFilter)
            .Select(lesson => new PronunciationCardItem(lesson, lesson.Id == next?.Id))
            .ToList();
        LessonList.ItemsSource = lessons;
        EmptyText.Visibility = lessons.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private bool MatchesFilter(PronunciationLesson lesson)
    {
        if (_filter == "all") return true;
        if (_filter == "节奏") return lesson.Group is "节奏" or "语调";
        return string.Equals(lesson.Group, _filter, StringComparison.Ordinal);
    }

    private void Filter_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as RadioButton)?.Tag is not string filter) return;
        _filter = filter;
        LoadData();
    }

    private void StartFirstLesson_Click(object sender, RoutedEventArgs e)
    {
        if (HeroStartButton.Tag is PronunciationLesson lesson)
            StartLesson(lesson);
    }

    private void LessonCard_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is PronunciationLesson lesson)
            StartLesson(lesson);
    }

    private void StartLesson(PronunciationLesson lesson)
    {
        _lesson = lesson;
        _steps = BuildSteps(lesson);
        _stepIndex = 0;
        _quizCorrect = 0;
        _quizTotal = _steps.Count(step => step.Kind == "quiz");
        _answered = false;

        PracticeNumber.Text = lesson.Number.ToString("00");
        PracticeLessonTitle.Text = lesson.Title;
        PracticeFocus.Text = lesson.Focus;
        BrowserPanel.Visibility = Visibility.Collapsed;
        PracticePanel.Visibility = Visibility.Visible;
        RenderStep();
        PracticePanel.BringIntoView();
    }

    private static List<PronunciationStep> BuildSteps(PronunciationLesson lesson)
    {
        var steps = new List<PronunciationStep>();
        if (lesson.DoQuiz)
        {
            for (int index = 0; index < lesson.Pairs.Count; index++)
                steps.Add(new PronunciationStep("quiz", index, -1));
        }
        for (int index = 0; index < lesson.Pairs.Count; index++)
            steps.Add(new PronunciationStep("repeat", index, -1));
        for (int index = 0; index < lesson.Sentences.Count; index++)
            steps.Add(new PronunciationStep("sentence", -1, index));
        return steps;
    }

    private void RenderStep()
    {
        if (_lesson == null || _stepIndex >= _steps.Count)
        {
            FinishLesson();
            return;
        }

        QuizPanel.Visibility = Visibility.Collapsed;
        RepeatPanel.Visibility = Visibility.Collapsed;
        SentencePanel.Visibility = Visibility.Collapsed;
        FinishPanel.Visibility = Visibility.Collapsed;

        PronunciationStep step = _steps[_stepIndex];
        PracticeProgress.Value = (_stepIndex + 1) * 100.0 / _steps.Count;
        PracticeStepText.Text = StepLabel(step);

        if (step.Kind == "quiz")
        {
            QuizPanel.Visibility = Visibility.Visible;
            RenderQuiz(step.PairIndex);
        }
        else if (step.Kind == "repeat")
        {
            RepeatPanel.Visibility = Visibility.Visible;
            RenderRepeat(step.PairIndex);
        }
        else
        {
            SentencePanel.Visibility = Visibility.Visible;
            RenderSentence(_lesson.Sentences[step.SentenceIndex]);
        }

        Dispatcher.BeginInvoke(FitPracticePanel,
            System.Windows.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>练习卡按当前内容收紧高度；否则 ScrollViewer 会把整张卡拉到视口高度。</summary>
    private void FitPracticePanel()
    {
        if (PracticePanel.Visibility != Visibility.Visible) return;
        FrameworkElement body = QuizPanel.Visibility == Visibility.Visible
            ? QuizPanel
            : RepeatPanel.Visibility == Visibility.Visible
                ? RepeatPanel
                : SentencePanel.Visibility == Visibility.Visible
                    ? SentencePanel
                    : FinishPanel;
        double width = PracticePanel.ActualWidth > 200 ? PracticePanel.ActualWidth - 48 : 900;
        body.InvalidateMeasure();
        body.Measure(new Size(width, double.PositiveInfinity));
        double bodyHeight = body.DesiredSize.Height;
        PracticePanel.Height = Math.Max(320, bodyHeight + 158);
    }

    private string StepLabel(PronunciationStep step)
    {
        int index = _steps.Take(_stepIndex + 1).Count(item => item.Kind == step.Kind);
        int total = _steps.Count(item => item.Kind == step.Kind);
        return step.Kind switch
        {
            "quiz" => $"听辨 {index} / {total}",
            "repeat" => $"跟读 {index} / {total}",
            _ => $"句子 {index} / {total}"
        };
    }

    private void RenderQuiz(int pairIndex)
    {
        if (_lesson == null) return;
        PronunciationPair pair = _lesson.Pairs[pairIndex];
        _targetIsB = Random.Shared.Next(2) == 1;
        _answered = false;

        QuizPrompt.Text = "你听到的是哪个词？";
        QuizFeedback.Text = "";
        QuizNoteText.Text = string.IsNullOrWhiteSpace(pair.Note) ? _lesson.Tip : pair.Note;
        QuizNoteCard.Visibility = Visibility.Collapsed;
        QuizNextButton.Visibility = Visibility.Collapsed;
        SetOption(OptionAButton, OptionAText, OptionAIpa, OptionAMeaning, pair.A, pair.IpaA, pair.MeaningA);
        SetOption(OptionBButton, OptionBText, OptionBIpa, OptionBMeaning, pair.B, pair.IpaB, pair.MeaningB);
        ResetOptionBrushes();
        Dispatcher.BeginInvoke(() => PlayQuizTarget(), System.Windows.Threading.DispatcherPriority.Background);
    }

    private void PlayQuizTarget()
    {
        if (_lesson == null || _stepIndex >= _steps.Count) return;
        PronunciationStep step = _steps[_stepIndex];
        if (step.Kind != "quiz") return;
        PronunciationPair pair = _lesson.Pairs[step.PairIndex];
        SpeechService.TrySpeak(_targetIsB ? pair.B : pair.A);
    }

    private void QuizPlay_Click(object sender, RoutedEventArgs e) => PlayQuizTarget();

    private void OptionA_Click(object sender, RoutedEventArgs e) => AnswerQuiz(targetIsB: false);
    private void OptionB_Click(object sender, RoutedEventArgs e) => AnswerQuiz(targetIsB: true);

    private void AnswerQuiz(bool targetIsB)
    {
        if (_answered || _lesson == null || _stepIndex >= _steps.Count) return;
        PronunciationStep step = _steps[_stepIndex];
        if (step.Kind != "quiz") return;
        PronunciationPair pair = _lesson.Pairs[step.PairIndex];
        bool correct = targetIsB == _targetIsB;
        _answered = true;
        if (correct) _quizCorrect++;

        string heard = _targetIsB ? pair.B : pair.A;
        string ipa = _targetIsB ? pair.IpaB : pair.IpaA;
        QuizFeedback.Text = correct
            ? $"✓ 对，刚才听到的是 {heard} {ipa}"
            : $"✗ 再听一次：刚才听到的是 {heard} {ipa}";
        QuizFeedback.Foreground = correct
            ? (Brush)FindResource("SuccessBrush")
            : (Brush)FindResource("DangerBrush");
        QuizNoteCard.Visibility = Visibility.Visible;

        Brush correctBrush = (Brush)FindResource("SuccessSoftBrush");
        Brush wrongBrush = (Brush)FindResource("DangerSoftBrush");
        if (correct)
        {
            (targetIsB ? OptionBButton : OptionAButton).Background = correctBrush;
        }
        else
        {
            (targetIsB ? OptionBButton : OptionAButton).Background = wrongBrush;
            (_targetIsB ? OptionBButton : OptionAButton).Background = correctBrush;
        }
        QuizNextButton.Visibility = Visibility.Visible;
        QuizNextButton.Content = _stepIndex == _steps.Count - 1 ? "完成这一节 →" : "继续 →";
        Dispatcher.BeginInvoke(FitPracticePanel,
            System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private static void SetOption(Button button, TextBlock word, TextBlock ipa, TextBlock meaning,
                                  string text, string phonetic, string meaningText)
    {
        word.Text = text;
        ipa.Text = phonetic;
        meaning.Text = meaningText;
        button.Tag = text;
    }

    private void ResetOptionBrushes()
    {
        Brush normal = (Brush)FindResource("CardBrush");
        OptionAButton.Background = normal;
        OptionBButton.Background = normal;
    }

    private void RenderRepeat(int pairIndex)
    {
        if (_lesson == null) return;
        PronunciationPair pair = _lesson.Pairs[pairIndex];
        RepeatPrompt.Text = "先听两个词，再跟着读；读不顺就再来一遍。";
        RepeatAText.Text = pair.A;
        RepeatAIpa.Text = pair.IpaA;
        RepeatAMeaning.Text = pair.MeaningA;
        RepeatBText.Text = pair.B;
        RepeatBIpa.Text = pair.IpaB;
        RepeatBMeaning.Text = pair.MeaningB;
        RepeatNote.Text = string.IsNullOrWhiteSpace(pair.Note) ? _lesson.Tip : pair.Note;
        RepeatDoneButton.Content = _stepIndex == _steps.Count - 1 ? "完成这一节 →" : "两个都读顺了 →";
        Dispatcher.BeginInvoke(() => SpeechService.TrySpeak(pair.A),
            System.Windows.Threading.DispatcherPriority.Background);
    }

    private void RepeatA_Click(object sender, RoutedEventArgs e)
    {
        if (_lesson != null && _stepIndex < _steps.Count && _steps[_stepIndex].Kind == "repeat")
            SpeechService.TrySpeak(_lesson.Pairs[_steps[_stepIndex].PairIndex].A);
    }

    private void RepeatB_Click(object sender, RoutedEventArgs e)
    {
        if (_lesson != null && _stepIndex < _steps.Count && _steps[_stepIndex].Kind == "repeat")
            SpeechService.TrySpeak(_lesson.Pairs[_steps[_stepIndex].PairIndex].B);
    }

    private void RenderSentence(PronunciationSentence sentence)
    {
        SentenceEnglish.Inlines.Clear();
        var stresses = new HashSet<string>(sentence.StressWords.Select(NormalizeToken),
            StringComparer.OrdinalIgnoreCase);
        foreach (string part in Regex.Split(sentence.English, @"(\s+)"))
        {
            if (part.Length == 0) continue;
            Run run = new(part);
            if (stresses.Contains(NormalizeToken(part)))
            {
                run.FontWeight = FontWeights.Bold;
                run.Foreground = Palette.Coral;
            }
            SentenceEnglish.Inlines.Add(run);
        }
        SentenceChinese.Text = sentence.Chinese;
        SentenceTip.Text = sentence.Tip;
        SentenceDoneButton.Content = _stepIndex == _steps.Count - 1 ? "完成这一节 →" : "跟读完成 →";
        Dispatcher.BeginInvoke(() => SpeechService.TrySpeak(sentence.English),
            System.Windows.Threading.DispatcherPriority.Background);
    }

    private static string NormalizeToken(string token) =>
        token.Trim().TrimEnd('.', '?', '!', ',', ';', ':', '"', '\'').ToLowerInvariant();

    private void SentencePlay_Click(object sender, RoutedEventArgs e)
    {
        if (_lesson != null && _stepIndex < _steps.Count && _steps[_stepIndex].Kind == "sentence")
            SpeechService.TrySpeak(_lesson.Sentences[_steps[_stepIndex].SentenceIndex].English);
    }

    private void SentenceSlow_Click(object sender, RoutedEventArgs e)
    {
        if (_lesson != null && _stepIndex < _steps.Count && _steps[_stepIndex].Kind == "sentence")
            SpeechService.TrySpeakSlow(_lesson.Sentences[_steps[_stepIndex].SentenceIndex].English);
    }

    private void NextStep_Click(object sender, RoutedEventArgs e)
    {
        _stepIndex++;
        RenderStep();
    }

    private void FinishLesson()
    {
        QuizPanel.Visibility = Visibility.Collapsed;
        RepeatPanel.Visibility = Visibility.Collapsed;
        SentencePanel.Visibility = Visibility.Collapsed;
        FinishPanel.Visibility = Visibility.Visible;
        FinishTitle.Text = _lesson?.Focus ?? "发音专项";
        FinishSummary.Text = _quizTotal > 0
            ? $"听辨 {_quizCorrect} / {_quizTotal}，跟读和句子都完成。"
            : "跟读和句子都完成；下一节继续把耳朵和嘴连起来。";
        PronunciationStore.MarkCompleted(_lesson!, _quizCorrect, _quizTotal);
        FinishNextButton.Content = NextLesson() == null ? "回到列表" : "下一节 →";
        Dispatcher.BeginInvoke(FitPracticePanel,
            System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private PronunciationLesson? NextLesson()
    {
        if (_lesson == null) return null;
        int index = PronunciationStore.Lessons.ToList().FindIndex(item => item.Id == _lesson.Id);
        return index >= 0 && index + 1 < PronunciationStore.Lessons.Count
            ? PronunciationStore.Lessons[index + 1]
            : null;
    }

    private void FinishNext_Click(object sender, RoutedEventArgs e)
    {
        PronunciationLesson? next = NextLesson();
        if (next == null) BackToBrowser_Click(sender, e);
        else StartLesson(next);
    }

    private void RestartLesson_Click(object sender, RoutedEventArgs e)
    {
        if (_lesson != null) StartLesson(_lesson);
    }

    private void BackToBrowser_Click(object sender, RoutedEventArgs e)
    {
        PracticePanel.Visibility = Visibility.Collapsed;
        BrowserPanel.Visibility = Visibility.Visible;
        _lesson = null;
        LoadData();
        BrowserPanel.BringIntoView();
    }
}

internal sealed record PronunciationStep(string Kind, int PairIndex, int SentenceIndex);

public sealed class PronunciationCardItem
{
    public PronunciationCardItem(PronunciationLesson lesson, bool isNext)
    {
        Lesson = lesson;
        PronunciationProgress progress = PronunciationStore.ProgressOf(lesson.Id);
        Percent = progress.Completed ? 100 : 0;
        ProgressText = progress.Completed
            ? (progress.QuizTotal > 0 ? $"已完成 · 听辨 {progress.Correct}/{progress.QuizTotal}" : "已完成")
            : "未开始";
        ActionText = progress.Completed ? "可以复练" : isNext ? "优先练这一节" : "按顺序练";
        ButtonText = progress.Completed ? "再练一次" : "开始练习";
    }

    public PronunciationLesson Lesson { get; }
    public string Group => Lesson.Group;
    public string NumberText => Lesson.Number.ToString("00");
    public double Percent { get; }
    public string ProgressText { get; }
    public string ActionText { get; }
    public string ButtonText { get; }
    public Brush AccentBrush => Palette.For(Lesson.Group switch
    {
        "元音" => "coral",
        "辅音" => "sky",
        "重音" => "yellow",
        "节奏" or "语调" => "purple",
        _ => "lime"
    });
}
