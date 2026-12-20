using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SentenceGym.Services;

namespace SentenceGym;

/// <summary>
/// 60 秒快练：一屏一道题，答完就换，5 题收工。
/// 设计目标只有一个——打开就能玩，玩完就能关：没有入口菜单、没有说明页、没有结算长页。
/// 每答一题都走正式账本，所以“随手玩”也会进复习计划，不是假练。
/// </summary>
public partial class QuickDrillView : UserControl
{
    private readonly MainWindow _shell;
    private readonly QuickDrillMode _mode;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly List<Button> _optionButtons = new();
    private readonly List<Border> _dots = new();

    private QuickRound _round = null!;
    private int _index;
    private int _correct;
    private int _misses;
    private int _combo;
    private int _maxCombo;
    private int _seconds;
    private bool _answered;
    private bool _finished;

    /// <summary>单局软上限：到点就收，不让人陷在一局里。</summary>
    private const int SoftLimitSeconds = 90;

    public QuickDrillView(MainWindow shell, QuickDrillMode mode = QuickDrillMode.Today)
    {
        _shell = shell;
        _mode = mode;
        InitializeComponent();
        _timer.Tick += Timer_Tick;
        Loaded += (_, _) =>
        {
            StartRound();
            Focus();
            // 截图/自检用：SG_QUICK_SHOT=result 直接摊开结算页（正式使用不会命中）
            if (string.Equals(Environment.GetEnvironmentVariable("SG_QUICK_SHOT"), "result",
                    StringComparison.OrdinalIgnoreCase))
                Dispatcher.BeginInvoke(new Action(() => FinishRound("整局跑完")), DispatcherPriority.Background);
        };
        Unloaded += (_, _) => _timer.Stop();
    }

    // ==================== 一局 ====================

    private void StartRound()
    {
        _round = QuickDrillService.Build(_mode);
        _index = 0;
        _correct = 0;
        _misses = 0;
        _combo = 0;
        _maxCombo = 0;
        _seconds = 0;
        _finished = false;
        _sawReveal = false;

        SourceText.Text = _round.SourceLabel;
        ResultCard.Visibility = Visibility.Collapsed;
        QuestionCard.Visibility = Visibility.Visible;
        BuildDots();
        UpdateHud();
        _timer.Start();
        RenderQuestion();
    }

    private void BuildDots()
    {
        DotsPanel.Children.Clear();
        _dots.Clear();
        for (int i = 0; i < _round.Total; i++)
        {
            var dot = new Border
            {
                Width = 9,
                Height = 9,
                CornerRadius = new CornerRadius(5),
                Margin = new Thickness(0, 0, 5, 0),
                Background = (Brush)FindResource("SoftBorderBrush")
            };
            _dots.Add(dot);
            DotsPanel.Children.Add(dot);
        }
    }

    private void RenderQuestion()
    {
        if (_finished) return;
        if (_index >= _round.Questions.Count)
        {
            FinishRound("跑完 5 题");
            return;
        }

        _answered = false;
        _questionWatch.Restart();
        QuickQuestion question = _round.Questions[_index];

        KindText.Text = question.KindLabel;
        PromptText.Text = question.Prompt;
        PromptText.FontSize = question.Kind == QuickKind.SentenceWrite ? 34 : 46;
        SubPromptText.Text = question.Kind == QuickKind.Spell
            ? $"{question.SubPrompt} · {question.Pattern}"
            : question.SubPrompt;
        SubPromptText.Visibility = string.IsNullOrWhiteSpace(SubPromptText.Text)
            ? Visibility.Collapsed : Visibility.Visible;

        FeedbackPanel.Visibility = Visibility.Collapsed;
        SpeakButton.Visibility = question.IsListening ? Visibility.Visible : Visibility.Collapsed;

        OptionsPanel.Children.Clear();
        _optionButtons.Clear();
        TypedPanel.Visibility = question.IsTyped ? Visibility.Visible : Visibility.Collapsed;
        OptionsPanel.Visibility = question.IsTyped ? Visibility.Collapsed : Visibility.Visible;

        if (question.IsTyped)
        {
            AnswerBox.Text = "";
            AnswerBox.Foreground = (Brush)FindResource("InkBrush");
            AnswerBox.BorderBrush = (Brush)FindResource("OutlineBrush");
            TypedHint.Text = question.Kind == QuickKind.Spell
                ? "拼对就过 · Enter 提交"
                : "想到什么写什么，意思对就算过 · Enter 提交";
        }
        else
        {
            for (int i = 0; i < question.Options.Count; i++)
                OptionsPanel.Children.Add(MakeOptionButton(i, question.Options[i]));
        }

        UpdateDots();
        if (question.IsListening) Dispatcher.BeginInvoke(new Action(SpeakCurrent), DispatcherPriority.Background);
        if (question.IsTyped)
            Dispatcher.BeginInvoke(new Action(() => { AnswerBox.Focus(); Keyboard.Focus(AnswerBox); }), DispatcherPriority.Input);
        else
            Dispatcher.BeginInvoke(new Action(() => Focus()), DispatcherPriority.Input);
    }

    private Button MakeOptionButton(int index, string text)
    {
        var label = new StackPanel { Orientation = Orientation.Horizontal };
        label.Children.Add(new Border
        {
            Background = (Brush)FindResource("SurfaceWarmBrush"),
            BorderBrush = (Brush)FindResource("SoftBorderBrush"),
            BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(7, 1, 7, 1),
            Margin = new Thickness(0, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = (index + 1).ToString(),
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Foreground = (Brush)FindResource("MutedBrush")
            }
        });
        label.Children.Add(new TextBlock
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        });

        var button = new Button
        {
            Style = (Style)FindResource("OptionButton"),
            Content = label,
            Margin = new Thickness(7),
            Tag = index
        };
        button.Click += Option_Click;
        _optionButtons.Add(button);
        return button;
    }

    // ==================== 作答 ====================

    private void Option_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: int index }) SelectOption(index);
    }

    private void SelectOption(int index)
    {
        if (_answered || _finished) return;
        QuickQuestion question = _round.Questions[_index];
        if (question.IsTyped || index < 0 || index >= question.Options.Count) return;

        bool correct = index == question.AnswerIndex;
        _answered = true;
        PaintOptions(index, question.AnswerIndex);
        Grade(question, correct);
    }

    private void SubmitTyped()
    {
        if (_answered || _finished) return;
        QuickQuestion question = _round.Questions[_index];
        if (!question.IsTyped) return;

        string typed = AnswerBox.Text.Trim();
        if (typed.Length == 0) return;

        double coverage = 0, bigram = 0;
        bool correct = question.Kind == QuickKind.Spell
            ? string.Equals(Normalize(typed), Normalize(question.Answer), StringComparison.OrdinalIgnoreCase)
            : FreeTranslation.IsAcceptable(question.Answer, typed, out coverage, out bigram);

        if (!correct && question.Kind != QuickKind.Spell)
        {
            // 第一次没到线：先给诊断，允许改一次；再错就直接看答案，别卡住。
            if (_misses < QuickDrillService.MaxMisses - 1 && !_sawReveal)
            {
                _sawReveal = true;
                TypedHint.Text = $"{FreeTranslation.Diagnose(question.Answer, typed, coverage)} · 改一版再 Enter";
                TypedHint.Foreground = (Brush)FindResource("DangerBrush");
                AnswerBox.BorderBrush = (Brush)FindResource("DangerBrush");
                ClickSound.PlayError();
                return;
            }
        }

        _answered = true;
        AnswerBox.IsReadOnly = true;
        AnswerBox.Foreground = correct
            ? (Brush)FindResource("SuccessBrush")
            : (Brush)FindResource("DangerBrush");
        Grade(question, correct, coverage);
    }

    private bool _sawReveal;

    private void Grade(QuickQuestion question, bool correct, double coverage = 1)
    {
        double seconds = Math.Max(1, _questionSeconds);
        int xp = QuickDrillService.Commit(question, correct, _combo + (correct ? 1 : 0), seconds);

        if (correct)
        {
            _correct++;
            _combo++;
            _maxCombo = Math.Max(_maxCombo, _combo);
            ClickSound.PlaySuccess();
            ShowFeedback(true, _combo >= 3 ? $"连击 {_combo} · +{xp} XP" : $"+{xp} XP",
                question.Kind == QuickKind.SentenceWrite ? question.Reveal : "");
        }
        else
        {
            _misses++;
            _combo = 0;
            ClickSound.PlayError();
            string detail = question.Kind == QuickKind.SentenceWrite
                ? $"原句：{question.Answer}"
                : $"正确答案：{question.Answer}";
            ShowFeedback(false, question.Kind == QuickKind.SentenceWrite
                ? $"{FreeTranslation.ScoreLabel(coverage)}，先看原句"
                : $"记住了：{question.Answer}", detail);
        }

        UpdateHud();
        _shell.RefreshChrome();

        if (_misses >= QuickDrillService.MaxMisses)
        {
            Schedule(TimeSpan.FromMilliseconds(1200), () => FinishRound($"错满 {QuickDrillService.MaxMisses} 题，先停"));
            return;
        }

        Schedule(TimeSpan.FromMilliseconds(correct ? 520 : 980), Advance);
    }

    private void ShowFeedback(bool correct, string title, string detail)
    {
        FeedbackPanel.Visibility = Visibility.Visible;
        FeedbackPanel.Background = (Brush)FindResource(correct ? "LimeFillBrush" : "CoralFillBrush");
        FeedbackTitle.Text = title;
        FeedbackTitle.Foreground = (Brush)FindResource("OnAccentBrush");
        FeedbackDetail.Text = detail;
        FeedbackDetail.Visibility = string.IsNullOrWhiteSpace(detail) ? Visibility.Collapsed : Visibility.Visible;
        FeedbackDetail.Foreground = (Brush)FindResource("OnAccentBrush");
        FeedbackDetail.Opacity = 0.78;
    }

    private void PaintOptions(int picked, int answer)
    {
        for (int i = 0; i < _optionButtons.Count; i++)
        {
            Button button = _optionButtons[i];
            if (i == answer)
            {
                button.Background = (Brush)FindResource("LimeFillBrush");
                button.BorderBrush = (Brush)FindResource("SuccessBrush");
            }
            else if (i == picked)
            {
                button.Background = (Brush)FindResource("CoralFillBrush");
                button.BorderBrush = (Brush)FindResource("DangerBrush");
            }
            else
            {
                button.Opacity = 0.45;
            }
            button.IsHitTestVisible = false;
            button.IsEnabled = false;
        }
    }

    // ==================== 推进 ====================

    private void Advance()
    {
        _index++;
        _sawReveal = false;
        AnswerBox.IsReadOnly = false;
        if (_index >= _round.Questions.Count) FinishRound("整局跑完");
        else RenderQuestion();
    }

    private void FinishRound(string reason)
    {
        if (_finished) return;
        _finished = true;
        _timer.Stop();
        QuestionCard.Visibility = Visibility.Collapsed;
        ResultCard.Visibility = Visibility.Visible;

        int answered = _correct + _misses;
        int total = answered == 0 ? _round.Total : answered;
        ResultTitle.Text = reason;
        ResultBig.Text = $"{_correct} / {total}";
        ResultBig.Foreground = (Brush)FindResource(_correct >= total ? "SuccessBrush" : "InkBrush");
        ResultLine.Text = ResultPhrase(_correct, answered);
        ResultStats.Text = answered == 0
            ? "一题都没答，也算来过。"
            : $"用时 {_seconds} 秒 · 最高连击 {_maxCombo} · 已写入记忆和错题本";
        Focus();
        Keyboard.Focus(AgainButton);
    }

    private static string ResultPhrase(int correct, int answered)
    {
        if (answered == 0) return "撤得够快，下次再玩。";
        double rate = correct * 1.0 / answered;
        if (rate >= 0.99) return "全对，这一局够干净。";
        if (rate >= 0.8) return "很稳，可以再来一局。";
        if (rate >= 0.6) return "过线了，错的题已经排队等你。";
        return "错的多，说明这些正好是该练的。";
    }

    private void UpdateDots()
    {
        for (int i = 0; i < _dots.Count; i++)
        {
            _dots[i].Background = i < _index
                ? (Brush)FindResource("InkBrush")
                : i == _index
                    ? (Brush)FindResource("CoralBrush")
                    : (Brush)FindResource("SoftBorderBrush");
        }
    }

    private void UpdateHud()
    {
        ComboText.Text = _combo >= 2 ? $"连击 {_combo}" : "";
        TimeText.Text = $"{_seconds / 60}:{_seconds % 60:00}";
    }

    private void Timer_Tick(object? sender, EventArgs e)
    {
        _seconds++;
        UpdateHud();
        if (_seconds >= SoftLimitSeconds && !_finished)
            FinishRound("90 秒到，先收这一局");
    }

    private void Schedule(TimeSpan delay, Action action)
    {
        var timer = new DispatcherTimer { Interval = delay };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (!_finished) action();
        };
        timer.Start();
    }

    // ==================== 输入 ====================

    private void Root_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            ExitToDashboard();
            return;
        }

        if (_finished)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                StartRound();
            }
            return;
        }

        if (e.Key is >= Key.D1 and <= Key.D9 && !_answered && !_round.Questions[_index].IsTyped)
        {
            int index = e.Key - Key.D1;
            if (index < _round.Questions[_index].Options.Count)
            {
                e.Handled = true;
                SelectOption(index);
            }
            return;
        }

        if (e.Key == Key.Enter && !_answered)
        {
            QuickQuestion question = _round.Questions[_index];
            if (question.IsTyped) SubmitTyped();
            e.Handled = true;
        }
    }

    private void AnswerBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            SubmitTyped();
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            ExitToDashboard();
        }
    }

    private void Speak_Click(object sender, RoutedEventArgs e) => SpeakCurrent();

    private void SpeakCurrent()
    {
        QuickQuestion question = _round.Questions[_index];
        if (question.Word != null) SpeechService.TrySpeak(question.Word.Word);
    }

    private void Again_Click(object sender, RoutedEventArgs e) => StartRound();

    private void Exit_Click(object sender, RoutedEventArgs e) => ExitToDashboard();

    private void ExitToDashboard()
    {
        _finished = true;
        _timer.Stop();
        _shell.ExitOpenPlay();
    }

    private double _questionSeconds => _questionWatch.Elapsed.TotalSeconds;

    private readonly System.Diagnostics.Stopwatch _questionWatch = System.Diagnostics.Stopwatch.StartNew();

    private static string Normalize(string text) =>
        new(text.Where(c => char.IsLetter(c)).Select(char.ToLowerInvariant).ToArray());
}
