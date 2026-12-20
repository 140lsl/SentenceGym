using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SentenceGym.Views;

public partial class StatsView : UserControl
{
    private readonly MainWindow _shell;
    private List<WeekBarItem> _week = new();
    private string _weekMode = "line";

    public StatsView(MainWindow shell)
    {
        InitializeComponent();
        _shell = shell;
        Loaded += (_, _) => LoadData();
    }

    private void LoadData()
    {
        AppData data = _shell.Data;
        var overall = DataStore.GetOverallProgress();
        var week = DataStore.GetWeekBars();
        _week = week;

        XpValue.Text = data.TotalXp.ToString("N0");
        StreakValue.Text = $"{data.StreakDays} 天";
        int bareGoal = Math.Max(1, data.DailyGoal);
        BareTodayValue.Text = $"{Math.Min(data.TodayBareSentences, bareGoal)} / {bareGoal}";
        BareTodayHint.Text = $"已练 {data.TodaySentences} 句 · 不看提示一次说对";
        int saySmooth = Math.Max(0, data.TodaySaySmooth);
        int sayStuck = Math.Max(0, data.TodaySayStuck);
        SayTodayLine.Visibility = saySmooth + sayStuck > 0 ? Visibility.Visible : Visibility.Collapsed;
        SayTodayLine.Text = saySmooth + sayStuck == 0
            ? ""
            : $"开口验收 顺 {saySmooth} · 卡 {sayStuck}（自评）";
        LearnedValue.Text = overall.Learned.ToString();
        MasteredValue.Text = overall.Mastered.ToString();
        AccuracyValue.Text = $"{DataStore.GetAccuracy():F0}%";
        int weekCount = week.Sum(item => item.Count);
        WeekTotalText.Text = weekCount == 0
            ? "本周还没有练习 · 今天练一句，这里就亮"
            : $"本周共 {weekCount} 句";

        WeekChart.ItemsSource = week;
        WeekMiniChart.ItemsSource = week;
        ApplyWeekMode(_weekMode);

        (List<BareDayBar> bareBars, int bareWeek, string bareSentence) = BuildBareWeek(data);
        BareWeekBars.ItemsSource = bareBars;
        BareWeekTotal.Text = bareWeek.ToString();
        BareWeekSentence.Text = bareSentence;

        ReviewEvidenceSnapshot evidence = TodayPlanService.BuildEvidence();
        EvidenceRetentionText.Text = evidence.RetentionText;
        EvidenceRetentionHint.Text = evidence.RetentionHint;
        EvidenceResponseText.Text = evidence.ResponseText;
        EvidenceResponseHint.Text = evidence.ResponseHint;
        EvidenceErrorText.Text = evidence.ErrorText;
        EvidenceErrorHint.Text = evidence.ErrorHint;
        EvidenceTopReasons.Text = evidence.TopReasons;
        EvidenceTopReasons.ToolTip = evidence.TopReasons;
        EvidenceErrorBars.ItemsSource = evidence.ErrorDays;

        DeckProgressList.ItemsSource = DataStore.OrderByLevel(DataStore.AllDecks).Select(deck =>
        {
            var progress = DataStore.GetDeckProgress(deck);
            return new DeckProgressItem
            {
                Title = deck.Title,
                Detail = $"已学 {progress.Learned}/{progress.Total} 句 · 掌握 {progress.Mastered} 句",
                Percent = progress.Total == 0 ? 0 : progress.Learned * 100.0 / progress.Total,
                AccentBrush = deck.AccentBrush
            };
        }).ToList();
    }

    private void WeekMode_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not string mode) return;
        if (WeekDetailPanel.Visibility == Visibility.Visible)
            WeekDetailPanel.Visibility = Visibility.Collapsed;
        ApplyWeekMode(mode);
    }

    private void ApplyWeekMode(string mode)
    {
        _weekMode = mode is "bar" or "pie" or "line" ? mode : "line";
        bool detail = WeekDetailPanel.Visibility == Visibility.Visible;
        WeekBarPanel.Visibility = _weekMode == "bar" && !detail ? Visibility.Visible : Visibility.Collapsed;
        WeekLinePanel.Visibility = _weekMode == "line" ? Visibility.Visible : Visibility.Collapsed;
        WeekPiePanel.Visibility = _weekMode == "pie" ? Visibility.Visible : Visibility.Collapsed;
        WeekLineButton.IsChecked = _weekMode == "line";
        WeekBarButton.IsChecked = _weekMode == "bar";
        WeekPieButton.IsChecked = _weekMode == "pie";
        WeekToggle.Content = detail ? "收起明细" : "按天明细";
        if (_weekMode == "line") PaintWeekLine();
        if (_weekMode == "pie") PaintWeekPie();
    }

    private void WeekToggle_Click(object sender, RoutedEventArgs e)
    {
        bool open = WeekDetailPanel.Visibility != Visibility.Visible;
        WeekDetailPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        if (open)
        {
            ApplyWeekMode("bar");
        }
        else
        {
            ApplyWeekMode(_weekMode);
        }
    }

    private void WeekLine_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_weekMode == "line") PaintWeekLine();
    }

    private void WeekPie_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_weekMode == "pie") PaintWeekPie();
    }

    /// <summary>折线图：7 个点连着看走势，点上方标句数，下方标星期。</summary>
    private void PaintWeekLine()
    {
        Canvas canvas = WeekLinePanel;
        canvas.Children.Clear();
        if (_week.Count == 0) return;
        double width = canvas.ActualWidth;
        double height = canvas.ActualHeight;
        if (width < 60 || height < 40) return;

        double left = 30;
        double right = 18;
        double top = 24;
        double bottom = 34;
        double plotW = Math.Max(10, width - left - right);
        double plotH = Math.Max(10, height - top - bottom);
        double max = Math.Max(1, _week.Max(item => item.Count));

        // 三条水平参考线：0、半程、峰值，读数不用靠猜
        for (int i = 0; i < 3; i++)
        {
            double y = top + plotH * i / 2.0;
            var line = new Line
            {
                X1 = left, X2 = width - right, Y1 = y, Y2 = y,
                Stroke = i == 2 ? Palette.Soft : Palette.Soft,
                StrokeThickness = 1
            };
            canvas.Children.Add(line);
            var label = new TextBlock
            {
                Text = i == 0 ? $"{(int)max}" : i == 1 ? $"{(int)Math.Ceiling(max / 2)}" : "0",
                FontSize = 10,
                Foreground = Palette.Muted
            };
            Canvas.SetLeft(label, 2);
            Canvas.SetTop(label, y - 9);
            canvas.Children.Add(label);
        }

        var points = new PointCollection();
        for (int i = 0; i < _week.Count; i++)
        {
            double x = left + plotW * i / Math.Max(1, _week.Count - 1);
            double y = top + plotH * (1 - _week[i].Count / max);
            points.Add(new Point(x, y));
        }

        var polyline = new Polyline
        {
            Points = points,
            Stroke = Palette.Coral,
            StrokeThickness = 3,
            StrokeLineJoin = PenLineJoin.Round
        };
        canvas.Children.Add(polyline);

        for (int i = 0; i < _week.Count; i++)
        {
            WeekBarItem item = _week[i];
            double x = left + plotW * i / Math.Max(1, _week.Count - 1);
            double y = top + plotH * (1 - item.Count / max);

            var dot = new Ellipse
            {
                Width = 9, Height = 9,
                Fill = Palette.Card,
                Stroke = item.Count == 0 ? Palette.Muted : Palette.Coral,
                StrokeThickness = 2.4
            };
            Canvas.SetLeft(dot, x - 4.5);
            Canvas.SetTop(dot, y - 4.5);
            canvas.Children.Add(dot);

            var count = new TextBlock
            {
                Text = item.Count.ToString(),
                FontSize = 11.5,
                FontWeight = FontWeights.Bold,
                Foreground = item.Count == 0 ? Palette.Muted : Palette.Ink
            };
            count.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(count, x - count.DesiredSize.Width / 2);
            Canvas.SetTop(count, y - 23);
            canvas.Children.Add(count);

            var day = new TextBlock
            {
                Text = item.DayLabel,
                FontSize = 11.5,
                Foreground = item.DayBrush
            };
            day.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(day, x - day.DesiredSize.Width / 2);
            Canvas.SetTop(day, height - 18);
            canvas.Children.Add(day);
        }
    }

    /// <summary>环形饼图：按天统计占比，旁边保留一行图例，零数据也能看出是个空环。</summary>
    private void PaintWeekPie()
    {
        Canvas canvas = WeekPiePanel;
        canvas.Children.Clear();
        if (_week.Count == 0) return;
        double width = canvas.ActualWidth;
        double height = canvas.ActualHeight;
        if (width < 70 || height < 60) return;

        double radius = Math.Min(height / 2 - 10, 78);
        double centerX = Math.Max(radius + 26, 108);
        double centerY = height / 2;
        Point center = new(centerX, centerY);
        int total = _week.Sum(item => item.Count);

        Brush[] colors =
        {
            Palette.Coral, Palette.Lime, Palette.Sky, Palette.Yellow,
            Palette.Purple, Palette.Success, Palette.Coral
        };

        if (total == 0)
        {
            var ring = new Ellipse
            {
                Width = radius * 2, Height = radius * 2,
                Stroke = Palette.Soft,
                StrokeThickness = 24
            };
            Canvas.SetLeft(ring, centerX - radius);
            Canvas.SetTop(ring, centerY - radius);
            canvas.Children.Add(ring);
        }
        else
        {
            double angle = -90;
            for (int i = 0; i < _week.Count; i++)
            {
                int count = _week[i].Count;
                if (count == 0) continue;
                double sweep = 360.0 * count / total;
                if (sweep >= 359.5)
                {
                    var full = new Ellipse
                    {
                        Width = radius * 2, Height = radius * 2,
                        Fill = colors[i % colors.Length]
                    };
                    Canvas.SetLeft(full, centerX - radius);
                    Canvas.SetTop(full, centerY - radius);
                    canvas.Children.Add(full);
                }
                else
                {
                    var slice = new Path
                    {
                        Data = PieSlice(center, radius, angle, sweep),
                        Fill = colors[i % colors.Length],
                        Stroke = Palette.Card,
                        StrokeThickness = 1.4
                    };
                    canvas.Children.Add(slice);
                }
                angle += sweep;
            }
        }

        // 中间挖空成环形，避免一块大饼把整张卡压住
        double holeRadius = radius * 0.58;
        var hole = new Ellipse
        {
            Width = holeRadius * 2, Height = holeRadius * 2,
            Fill = (Brush)FindResource("PaperBrush")
        };
        Canvas.SetLeft(hole, centerX - holeRadius);
        Canvas.SetTop(hole, centerY - holeRadius);
        canvas.Children.Add(hole);

        var totalText = new TextBlock
        {
            Text = total.ToString(),
            FontFamily = new FontFamily("Bahnschrift, Microsoft YaHei UI"),
            FontSize = 25,
            FontWeight = FontWeights.Bold,
            Foreground = Palette.Ink
        };
        totalText.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(totalText, centerX - totalText.DesiredSize.Width / 2);
        Canvas.SetTop(totalText, centerY - totalText.DesiredSize.Height / 2 - 4);
        canvas.Children.Add(totalText);

        var totalLabel = new TextBlock { Text = "句", FontSize = 10, Foreground = Palette.Muted };
        totalLabel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(totalLabel, centerX - totalLabel.DesiredSize.Width / 2);
        Canvas.SetTop(totalLabel, centerY + 14);
        canvas.Children.Add(totalLabel);

        double legendX = centerX + radius + 32;
        double row = Math.Min(19, Math.Max(15, (height - 10) / 7));
        for (int i = 0; i < _week.Count; i++)
        {
            double y = 8 + i * row;
            var swatch = new Rectangle { Width = 10, Height = 10, RadiusX = 3, RadiusY = 3, Fill = colors[i % colors.Length] };
            Canvas.SetLeft(swatch, legendX);
            Canvas.SetTop(swatch, y + 2);
            canvas.Children.Add(swatch);

            var label = new TextBlock
            {
                Text = $"{_week[i].DayLabel} · {_week[i].Count} 句 · {(total == 0 ? 0 : _week[i].Count * 100.0 / total):0}%",
                FontSize = 11.5,
                Foreground = Palette.Ink,
                Width = Math.Max(120, width - legendX - 14)
            };
            Canvas.SetLeft(label, legendX + 16);
            Canvas.SetTop(label, y);
            canvas.Children.Add(label);
        }
    }

    private static PathGeometry PieSlice(Point center, double radius, double startAngle, double sweepAngle)
    {
        Point start = OnCircle(center, radius, startAngle);
        Point end = OnCircle(center, radius, startAngle + sweepAngle);
        var figure = new PathFigure { StartPoint = center, IsClosed = true };
        figure.Segments.Add(new LineSegment(start, true));
        figure.Segments.Add(new ArcSegment(end, new Size(radius, radius), 0,
            sweepAngle > 180, SweepDirection.Clockwise, true));
        figure.Segments.Add(new LineSegment(center, true));
        return new PathGeometry(new[] { figure });
    }

    private static Point OnCircle(Point center, double radius, double angleDegrees)
    {
        double rad = angleDegrees * Math.PI / 180;
        return new Point(center.X + radius * Math.Cos(rad), center.Y + radius * Math.Sin(rad));
    }

    private void MoreStats_Click(object sender, RoutedEventArgs e)
    {
        bool open = MoreStatsPanel.Visibility != Visibility.Visible;
        MoreStatsPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        MoreStatsToggle.Content = open ? "收起" : "展开";
    }

    private void DeckProgressToggle_Click(object sender, RoutedEventArgs e)    {
        bool open = DeckProgressPanel.Visibility != Visibility.Visible;
        DeckProgressPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        DeckProgressToggle.Content = open ? "收起" : "展开";
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        MessageBoxResult result = MessageBox.Show(
            "确定要清空所有学习数据吗？此操作不可撤销。",
            "重置学习数据", MessageBoxButton.OKCancel, MessageBoxImage.Warning);
        if (result != MessageBoxResult.OK) return;

        DataStore.ResetAll();
        _shell.RefreshChrome();
        _shell.NavigateTo("home");
    }

    /// <summary>
    /// 裸说这一周：柱状只给七个点，句子只给一句对比——多一个数都不加。
    /// </summary>
    private static (List<BareDayBar> Bars, int ThisWeek, string Sentence) BuildBareWeek(AppData data)
    {
        DateTime today = DateTime.Today;
        DateTime weekStart = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));   // 周一算起点
        string[] labels = { "一", "二", "三", "四", "五", "六", "日" };

        int[] counts = new int[7];
        int max = 1;
        for (int i = 0; i < 7; i++)
        {
            string key = weekStart.AddDays(i).ToString("yyyy-MM-dd");
            counts[i] = data.BareHistory.TryGetValue(key, out int value) ? value : 0;
            // 老账本没有按天记录时，至少别把今天的数丢了
            if (weekStart.AddDays(i).Date == today && data.TodayBareSentences > counts[i])
                counts[i] = data.TodayBareSentences;
            if (counts[i] > max) max = counts[i];
        }

        int thisWeek = counts.Sum();
        int lastWeek = 0;
        for (int i = 0; i < 7; i++)
        {
            string key = weekStart.AddDays(-7 + i).ToString("yyyy-MM-dd");
            lastWeek += data.BareHistory.TryGetValue(key, out int value) ? value : 0;
        }

        var bars = new List<BareDayBar>();
        for (int i = 0; i < 7; i++)
        {
            DateTime day = weekStart.AddDays(i);
            bool isToday = day.Date == today;
            bool future = day.Date > today;
            bars.Add(new BareDayBar
            {
                Count = future ? 0 : counts[i],
                BarHeight = future || counts[i] == 0 ? 3 : 4 + 42.0 * counts[i] / max,
                DayLabel = isToday ? "今天" : labels[i],
                BarBrush = isToday ? Palette.Coral : Palette.Lime,
                CountBrush = future ? Palette.Muted : Palette.Ink,
                DayBrush = isToday ? Palette.Ink : Palette.Muted
            });
        }

        string sentence;
        if (thisWeek == 0)
        {
            sentence = "这周还没裸说过 · 今天说一句，这根柱就起来";
        }
        else if (lastWeek == 0)
        {
            sentence = $"这周裸说 {thisWeek} 句 · 上周没记，先跟自己比";
        }
        else
        {
            int diff = thisWeek - lastWeek;
            sentence = diff switch
            {
                > 0 => $"这周裸说 {thisWeek} 句 · 比上周多 {diff} 句",
                < 0 => $"这周裸说 {thisWeek} 句 · 比上周少 {-diff} 句，正常，明天补一句就回来",
                _ => $"这周裸说 {thisWeek} 句 · 和上周持平"
            };
        }
        return (bars, thisWeek, sentence);
    }
}

public sealed class BareDayBar
{
    public required int Count { get; init; }
    public required double BarHeight { get; init; }
    public required string DayLabel { get; init; }
    public required Brush BarBrush { get; init; }
    public required Brush CountBrush { get; init; }
    public required Brush DayBrush { get; init; }
}
