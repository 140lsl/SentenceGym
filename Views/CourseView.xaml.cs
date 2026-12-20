using System.Windows;
using System.Windows.Controls;

namespace SentenceGym.Views;

public partial class CourseView : UserControl
{
    private const int PageSize = 100;

    private readonly MainWindow _host;
    private CourseTrack _track;
    private int _page = -1;

    public CourseView(MainWindow host)
    {
        InitializeComponent();
        _host = host;
        _track = host.CourseTrack;
        // 轨道按钮上的词数按词表实算，别写死——词表一扩，写死的数字就会自相矛盾
        StarterTrackButton.Content = $"基础入门 · {CourseStore.TotalWords(CourseTrack.Starter)} 词";
        DailyTrackButton.Content = $"日常生活 · {CourseStore.TotalWords(CourseTrack.Daily)} 词";
        Cet4TrackButton.Content = $"四级拓展 · {CourseStore.TotalWords(CourseTrack.Cet4)} 词";
        SyncTrackButtons();
        Refresh();
    }

    /// <summary>从外部（如答题结束）回到课程页时刷新进度。</summary>
    public void Refresh()
    {
        int total = CourseStore.TotalLessons(_track);
        int done = CourseStore.CompletedLessons(_track);
        int current = CourseStore.CurrentLesson(_track);
        bool cet4 = _track == CourseTrack.Cet4;
        bool daily = _track == CourseTrack.Daily;

        TrackCaptionText.Text = cet4 ? "四级拓展进度" : daily ? "日常生活进度" : "基础入门进度";
        LessonCountText.Text = $"{done} / {total}";

        CourseBar.Maximum = total;
        CourseBar.Value = done;

        if (cet4)
        {
            int mastered = CourseStore.MasteredWords(_track);
            int words = CourseStore.TotalWords(_track);
            CourseSummary.Text = $"四级全量 {words} 词拆成 {total} 课，当前第 {current} 课。" +
                                 $"已掌握 {mastered} 词（{mastered * 100.0 / Math.Max(1, words):0}%）";
            CourseRule.Text = "拓展线：不锁课、不排序，当字典用——缺哪块点哪块。新手先走「基础入门」。";
            GridTitle.Text = $"四级拓展 · {total} 课";
            GridCaption.Text = "按四级词频从高到低排，每课 10 词。全部开放，随时进。绿=已掌握，橙=当前这一课。";
            FootNote.Text = "四级拓展全部开放，不需要按顺序解锁；进度仍按「一课 10 词全掌握」统计，和基础入门口径一致。三轨共用同一份词记忆，其他线里学过的词在这里自动算已掌握。";
        }
        else if (daily)
        {
            int mastered = CourseStore.MasteredWords(_track);
            int words = CourseStore.TotalWords(_track);
            CourseSummary.Text = $"日常生活 {words} 词拆成 {total} 课，当前第 {current} 课。" +
                                 $"已掌握 {mastered} 词（{mastered * 100.0 / Math.Max(1, words):0}%）";
            CourseRule.Text = "生活线：第 2 档生活词，补的是日常话题里的名词、动词、形容词。全开放，缺哪块点哪块。";
            GridTitle.Text = $"日常生活 · {total} 课";
            GridCaption.Text = "按生活场景出现频率排，每课 10 词。全部开放，随时进。绿=已掌握，橙=当前这一课。";
            FootNote.Text = "生活线全部开放，不按顺序锁课；练的是日常话题里最常开口的那批词。它夹在基础入门和四级之间，学完入门想多点生活表达时来这儿。";
        }
        else
        {
            int starterWords = CourseStore.TotalWords(_track);
            CourseSummary.Text = $"最高频的 {starterWords} 词拆成 {total} 课，当前第 {current} 课。" +
                                 $"已掌握 {VocabStore.LearnedWordCount()} 词 · 估算覆盖 {VocabStore.EstimatedCoverage():0}%";
            CourseRule.Text = $"基础线：{starterWords} 个高频词练到脱口而出（≈日常对话 85%），生活词走「日常生活」，书面词再走「四级拓展」。";
            GridTitle.Text = $"{total} 课 · 基础入门";
            GridCaption.Text = "每课 10 个高频词，按出现频率从高到低排。绿=已掌握，橙=当前，浅色=未解锁。";
            FootNote.Text = "掌握口径：一课的 10 个词全部达到「已掌握」才算学完，下一课随之解锁。零散练过的词也算数——这里和高频词页共用同一份记忆，不会各记各的。";
        }

        CurrentLessonText.Text = done >= total ? "全部学完" : $"当前 第 {current} 课";
        ContinueButton.Content = done >= total ? "重练最后一课" : $"继续 第 {current} 课";

        if (cet4)
        {
            PagerPanel.Visibility = Visibility.Visible;
            // 首次进入时直接翻到当前课所在的那一段
            if (_page < 0) _page = Math.Max(0, (current - 1) / PageSize);
            ShowPage(_page);
        }
        else
        {
            PagerPanel.Visibility = Visibility.Collapsed;
            LessonGrid.ItemsSource = CourseStore.Cards(_track);
        }
    }

    private void ShowPage(int page)
    {
        int total = CourseStore.TotalLessons(_track);
        int pages = Math.Max(1, (total + PageSize - 1) / PageSize);
        _page = Math.Clamp(page, 0, pages - 1);

        int from = _page * PageSize + 1;
        int to = Math.Min((_page + 1) * PageSize, total);
        LessonGrid.ItemsSource = CourseStore.Cards(_track, from, to);

        PagerPanel.Children.Clear();
        for (int i = 0; i < pages; i++)
        {
            int start = i * PageSize + 1;
            int end = Math.Min((i + 1) * PageSize, total);
            var button = new Button
            {
                Content = $"{start}–{end}",
                Tag = i,
                Margin = new Thickness(0, 0, 8, 0),
                Style = (Style)FindResource("SmallGhostButton"),
                Opacity = i == _page ? 1.0 : 0.62,
                FontWeight = i == _page ? FontWeights.Bold : FontWeights.Normal
            };
            int target = i;
            button.Click += (_, _) => ShowPage(target);
            PagerPanel.Children.Add(button);
        }
    }

    private void Track_Click(object sender, RoutedEventArgs e)
    {
        CourseTrack track = ((sender as FrameworkElement)?.Tag as string) switch
        {
            "cet4" => CourseTrack.Cet4,
            "daily" => CourseTrack.Daily,
            _ => CourseTrack.Starter
        };
        if (track == _track) return;

        _track = track;
        _page = -1;
        _host.CourseTrack = track;
        SyncTrackButtons();
        Refresh();
    }

    private void SyncTrackButtons()
    {
        StarterTrackButton.IsChecked = _track == CourseTrack.Starter;
        DailyTrackButton.IsChecked = _track == CourseTrack.Daily;
        Cet4TrackButton.IsChecked = _track == CourseTrack.Cet4;
    }

    private void Lesson_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not int lesson) return;
        if (!CourseStore.IsUnlocked(lesson, _track))
        {
            MessageBox.Show("先把上一课的 10 个词都练到「已掌握」，这一课才会解锁。",
                "还没轮到这课", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        _host.StartLessonLearn(lesson, _track);
    }

    private void Continue_Click(object sender, RoutedEventArgs e) =>
        _host.StartLessonLearn(CourseStore.CurrentLesson(_track), _track);

    private void Mixed_Click(object sender, RoutedEventArgs e) => _host.StartVocabSession(0, 10);
}
