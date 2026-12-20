using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SentenceGym.Views;

/// <summary>统一错题重练：先回想，再看答案，用“记住了/还是不会”推进。</summary>
public partial class MistakePracticeView : UserControl
{
    private readonly MainWindow _shell;
    private readonly string _title;
    private readonly List<MistakeRecord> _records;
    private int _index;
    private int _known;
    private int _forgot;

    public MistakePracticeView(MainWindow shell, IReadOnlyList<MistakeRecord> records, string title)
    {
        InitializeComponent();
        _shell = shell;
        _title = string.IsNullOrWhiteSpace(title) ? "错题重练" : title;
        _records = records.Where(record => record != null).ToList();
        Loaded += (_, _) => Render();
    }

    private void Render()
    {
        if (_records.Count == 0)
        {
            ShowFinish();
            return;
        }
        if (_index >= _records.Count)
        {
            ShowFinish();
            return;
        }

        MistakeRecord record = _records[_index];
        QuestionCard.Visibility = Visibility.Visible;
        FinishCard.Visibility = Visibility.Collapsed;
        RoundTitle.Text = _title;
        ProgressText.Text = $"{_index + 1} / {_records.Count}";
        RoundHint.Text = record.Resolved
            ? $"第 {_index + 1} / {_records.Count} 条 · 30 天回访：先自己回答；答对再排 30 天，答错重新入账。"
            : $"第 {_index + 1} / {_records.Count} 条 · 先自己回答；连续答对两次进 30 天回访。";
        KindText.Text = record.Kind switch
        {
            MistakeBook.Word => "单词",
            MistakeBook.Grammar => "语法",
            _ => "句子"
        };
        KindBadge.Background = (Brush)FindResource(record.Kind switch
        {
            MistakeBook.Word => "SkyBrush",
            MistakeBook.Grammar => "YellowBrush",
            _ => "LimeFillBrush"
        });
        string course = string.IsNullOrWhiteSpace(record.CourseTitle) ? "未分类" : record.CourseTitle;
        string reason = string.IsNullOrWhiteSpace(record.Reason) ? "未分类" : record.Reason;
        string due = record.Resolved
            ? record.DueAt == null
                ? " · 已清账"
                : record.DueAt <= DateTime.Now
                    ? " · 待回访"
                    : $" · 回访 {record.DueAt:MM-dd}"
            : record.DueAt == null
                ? " · 未排期"
                : record.DueAt <= DateTime.Now
                    ? " · 今日到期"
                    : $" · 下次 {record.DueAt:MM-dd}";
        CourseText.Text = $"{course} · {reason}{due}";
        PromptText.Text = string.IsNullOrWhiteSpace(record.Prompt) ? "题面未记录" : record.Prompt;
        AnswerText.Text = string.IsNullOrWhiteSpace(record.Answer) ? "答案未记录" : record.Answer;
        FeedbackText.Text = "";

        AnswerPrompt.Visibility = Visibility.Visible;
        AnswerCard.Visibility = Visibility.Collapsed;
        RevealButton.Visibility = Visibility.Visible;
        ForgotButton.Visibility = Visibility.Collapsed;
        KnownButton.Visibility = Visibility.Collapsed;
    }

    private void Reveal_Click(object sender, RoutedEventArgs e)
    {
        AnswerPrompt.Visibility = Visibility.Collapsed;
        AnswerCard.Visibility = Visibility.Visible;
        RevealButton.Visibility = Visibility.Collapsed;
        ForgotButton.Visibility = Visibility.Visible;
        KnownButton.Visibility = Visibility.Visible;
    }

    private void Known_Click(object sender, RoutedEventArgs e)
    {
        if (_index >= _records.Count) return;
        MistakeRecord record = _records[_index];
        MistakeBook.MarkCorrect(record.Kind, record.ItemId);
        DataStore.Save();
        _known++;
        _index++;
        Render();
    }

    private void Forgot_Click(object sender, RoutedEventArgs e)
    {
        if (_index >= _records.Count) return;
        MistakeRecord record = _records[_index];
        MistakeBook.RecordWrong(
            record.Kind,
            record.ItemId,
            record.CourseId,
            record.CourseTitle,
            record.Prompt,
            record.Answer,
            string.IsNullOrWhiteSpace(record.Reason) ? MistakeBook.ReasonRetry : record.Reason);
        DataStore.Save();
        _forgot++;
        _index++;
        Render();
    }

    private void ShowFinish()
    {
        bool maintenance = _title.Contains("回访", StringComparison.Ordinal);
        QuestionCard.Visibility = Visibility.Collapsed;
        FinishCard.Visibility = Visibility.Visible;
        RoundTitle.Text = maintenance ? "这轮回访完成" : "这轮重练完成";
        ProgressText.Text = $"{_records.Count} / {_records.Count}";
        FinishTitle.Text = _records.Count == 0
            ? (maintenance ? "没有可回访的记录" : "没有可重练的记录")
            : (maintenance ? "这轮回访完成" : "这轮重练完成");
        FinishSummary.Text = _records.Count == 0
            ? "回到错题本，换一个筛选再试。"
            : $"共 {_records.Count} 条 · 记住 {_known} 条 · 还会 {_forgot} 条。答对的记录已排进下一次复习，连续两次正确进入 30 天回访。";
        RoundHint.Text = maintenance
            ? "记住的题会在 30 天后再次见面。"
            : "错题不会消失，只会在合适的时间再出现。";
    }

    private void Retry_Click(object sender, RoutedEventArgs e)
    {
        _index = 0;
        _known = 0;
        _forgot = 0;
        Render();
    }

    private void Back_Click(object sender, RoutedEventArgs e) => _shell.NavigateTo("review");
}
