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
/// 固定三轮对话：对方一句、你一句，三轮走完就是一段完整对话。
/// 和练习页的区别是——这里练的是“接得上”，不是“背得准”：
/// 判分用宽松口径，答完立刻给你自己的句子再听一遍。
/// </summary>
public partial class DialogueView : UserControl
{
    private readonly MainWindow _shell;
    private readonly List<Border> _dots = new();

    private ChatDialogue _dialogue = null!;
    private int _round;
    private int _correct;
    private int _answered;
    private bool _waiting;
    private bool _finished;

    public DialogueView(MainWindow shell)
    {
        _shell = shell;
        InitializeComponent();
        Loaded += (_, _) =>
        {
            StartDialogue();
            Dispatcher.BeginInvoke(new Action(() => { AnswerBox.Focus(); Keyboard.Focus(AnswerBox); }),
                DispatcherPriority.Input);
        };
    }

    // ==================== 开场 ====================

    private void StartDialogue()
    {
        ChatDialogue? dialogue = ChatDialogueService.Build();
        if (dialogue == null)
        {
            SceneText.Text = "暂时没有可用的聊天课";
            SceneHintText.Text = "课程库里需要 chat-01 到 chat-05 这五门聊天课。";
            Composer.Visibility = Visibility.Collapsed;
            return;
        }

        _dialogue = dialogue;
        _round = 0;
        _correct = 0;
        _answered = 0;
        _waiting = false;
        _finished = false;

        SceneText.Text = _dialogue.Title;
        SceneHintText.Text = _dialogue.Scene;
        ChatPanel.Children.Clear();
        FinishPanel.Visibility = Visibility.Collapsed;
        Composer.Visibility = Visibility.Visible;
        BuildDots();
        BeginRound();
    }

    private void BuildDots()
    {
        DotsPanel.Children.Clear();
        _dots.Clear();
        for (int i = 0; i < _dialogue.Rounds.Count; i++)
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
        UpdateDots();
    }

    private void UpdateDots()
    {
        for (int i = 0; i < _dots.Count; i++)
        {
            _dots[i].Background = i < _round
                ? (Brush)FindResource("InkBrush")
                : i == _round
                    ? (Brush)FindResource("SkyFillBrush")
                    : (Brush)FindResource("SoftBorderBrush");
        }
    }

    private void BeginRound()
    {
        ChatRound round = _dialogue.Rounds[_round];
        _waiting = false;

        AddBubble(round.Partner.English, round.Partner.Chinese, mine: false, round.Partner.English);

        RoundText.Text = $"第 {_round + 1} / {_dialogue.Rounds.Count} 轮";
        ComposerPrompt.Text = $"轮到你：{round.Mine.Chinese}";
        AnswerBox.Text = "";
        AnswerBox.IsReadOnly = false;
        AnswerBox.Foreground = (Brush)FindResource("InkBrush");
        AnswerBox.BorderBrush = (Brush)FindResource("OutlineBrush");
        ComposerHint.Text = $"用英文接一句 · 意思对就算过 · Enter 发送（对方：{round.Partner.English}）";
        ComposerHint.Foreground = (Brush)FindResource("MutedBrush");
        SubmitButton.Content = "发送  Enter";
        _questionWatch.Restart();
        UpdateDots();

        AnswerBox.Focus();
        Keyboard.Focus(AnswerBox);
        SpeechService.TrySpeak(round.Partner.English);
    }

    private void AddBubble(string english, string chinese, bool mine, string speakText)
    {
        var content = new StackPanel();
        var head = new StackPanel { Orientation = Orientation.Horizontal };
        head.Children.Add(new TextBlock
        {
            Text = mine ? "你" : "对方",
            FontSize = 11,
            FontWeight = FontWeights.Bold,
            Foreground = (Brush)FindResource("MutedBrush"),
            VerticalAlignment = VerticalAlignment.Center
        });

        var speak = new Button
        {
            Content = "🔊",
            Style = (Style)FindResource("SmallGhostButton"),
            MinHeight = 22,
            Padding = new Thickness(7, 0, 7, 0),
            FontSize = 11,
            Margin = new Thickness(8, 0, 0, 0),
            Tag = speakText
        };
        speak.Click += (_, _) => SpeechService.TrySpeak((string)speak.Tag);
        head.Children.Add(speak);

        content.Children.Add(head);
        content.Children.Add(new TextBlock
        {
            Text = english,
            FontSize = 19,
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 5, 0, 0),
            Foreground = (Brush)FindResource("InkBrush")
        });
        if (!string.IsNullOrWhiteSpace(chinese))
        {
            content.Children.Add(new TextBlock
            {
                Text = chinese,
                FontSize = 12.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 0),
                Foreground = (Brush)FindResource("MutedBrush")
            });
        }

        var bubble = new Border
        {
            Style = (Style)FindResource(mine ? "BubbleRight" : "BubbleLeft"),
            Child = content
        };
        ChatPanel.Children.Add(bubble);
        ChatScroll.ScrollToEnd();
    }

    // ==================== 作答 ====================

    private void Submit_Click(object sender, RoutedEventArgs e) => Submit();

    private void Submit()
    {
        if (_finished || _waiting) return;
        string typed = AnswerBox.Text.Trim();
        if (typed.Length == 0) return;

        ChatRound round = _dialogue.Rounds[_round];
        bool correct = FreeTranslation.IsAcceptable(round.Mine.English, typed,
            out double coverage, out _);
        double seconds = Math.Max(1, _questionWatch.Elapsed.TotalSeconds);

        if (!correct && !_retried)
        {
            _retried = true;
            ComposerHint.Text = $"{FreeTranslation.Diagnose(round.Mine.English, typed, coverage)} · 再改一版，还是 Enter 发送";
            ComposerHint.Foreground = (Brush)FindResource("DangerBrush");
            AnswerBox.BorderBrush = (Brush)FindResource("DangerBrush");
            return;
        }

        bool firstTry = correct && !_retried;
        _waiting = true;
        _retried = false;
        _answered++;
        if (correct) _correct++;
        DataStore.RecordAnswer(round.Mine, correct, correct ? 1 : 0, seconds,
            correct ? "" : "对话接句未达", "chat-dialogue", _dialogue.CourseTitle,
            bareSay: firstTry);
        _shell.RefreshChrome();

        AddBubble(typed, correct ? "（你的说法）" : $"参考：{round.Mine.English}",
            mine: true, typed);
        if (!correct)
        {
            ChatPanel.Children.Add(new Border
            {
                Style = (Style)FindResource("BubbleLeft"),
                BorderBrush = (Brush)FindResource("CoralBrush"),
                Child = new TextBlock
                {
                    Text = $"这一轮参考说法：{round.Mine.English}",
                    FontSize = 13,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = (Brush)FindResource("MutedBrush")
                }
            });
        }

        AnswerBox.IsReadOnly = true;
        AnswerBox.Foreground = (Brush)FindResource(correct ? "SuccessBrush" : "DangerBrush");
        SubmitButton.Content = _round + 1 >= _dialogue.Rounds.Count ? "收尾  Enter" : "下一轮  Enter";
        ComposerHint.Text = correct ? "接上了 · Enter 继续" : "先看一眼参考说法 · Enter 继续";
        ComposerHint.Foreground = (Brush)FindResource("MutedBrush");
        _round++;
        AnswerBox.Focus();
    }

    private bool _retried;

    private void Advance()
    {
        if (_finished) return;
        if (_round >= _dialogue.Rounds.Count)
        {
            Finish();
            return;
        }
        BeginRound();
    }

    private void Finish()
    {
        _finished = true;
        Composer.Visibility = Visibility.Collapsed;
        FinishPanel.Visibility = Visibility.Visible;
        FinishTitle.Text = _correct == _answered ? "三轮全接上，可以换场景了" : "这一段走完了";
        FinishStats.Text = $"{_answered} 轮 · 接上 {_correct} 轮 · 已记进今天的账。Enter 换一段，或整段连读。";
        UpdateDots();
        Keyboard.Focus(NextButton);
    }

    private void Replay_Click(object sender, RoutedEventArgs e)
    {
        var lines = new List<string>();
        foreach (ChatRound round in _dialogue.Rounds)
        {
            lines.Add(round.Partner.English);
            lines.Add(round.Mine.English);
        }
        _ = SpeechService.SpeakSequenceAsync(lines, 220);
    }

    private void Next_Click(object sender, RoutedEventArgs e)
    {
        _finished = false;
        StartDialogue();
    }

    private void ListenMine_Click(object sender, RoutedEventArgs e)
    {
        string text = AnswerBox.Text.Trim();
        if (text.Length > 0) SpeechService.TrySpeak(text);
    }

    private void AnswerBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        if (_waiting) Advance();
        else Submit();
    }

    private void Root_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Exit_Click(sender, e);
        }
        else if (e.Key == Key.Enter && _finished)
        {
            e.Handled = true;
            Next_Click(sender, e);
        }
    }

    private void Exit_Click(object sender, RoutedEventArgs e)
    {
        _finished = true;
        _shell.ExitOpenPlay();
    }

    private readonly System.Diagnostics.Stopwatch _questionWatch = System.Diagnostics.Stopwatch.StartNew();
}
