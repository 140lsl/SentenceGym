using System;
using System.Collections.Generic;
using System.Linq;
using SentenceGym.Services;

namespace SentenceGym;

/// <summary>首页“今日计划”的四个桶。数字全部从真实账本算，不按预设目标凑数。</summary>
public sealed class TodayPlanSnapshot
{
    public required int NewCount { get; init; }
    public required int DueCount { get; init; }
    public required int MistakeCount { get; init; }
    public required int KeepCount { get; init; }
    public required int DailyGoal { get; init; }
    public required int TodayDone { get; init; }
    public required bool NewBlockedByCheck { get; init; }

    public int Total => NewCount + DueCount + MistakeCount + KeepCount;
    public bool AllDone => Total == 0;
    public string Summary => AllDone
        ? "四桶都空了 · 今天可以轻复习或休息"
        : $"新学 {NewCount} · 到期 {DueCount} · 错题 {MistakeCount} · 巩固 {KeepCount}";
}

/// <summary>复习证据：保持率、反应时间中位数、近 7 天错题趋势与主要错因。</summary>
public sealed class ReviewEvidenceSnapshot
{
    public required double RetentionPercent { get; init; }
    public required int RetentionSamples { get; init; }
    public required double MedianResponseSeconds { get; init; }
    public required int ResponseSamples { get; init; }
    public required int RecentErrorCount { get; init; }
    public required string TopReasons { get; init; }
    public required List<EvidenceDayItem> ErrorDays { get; init; }

    public string RetentionText => RetentionSamples == 0 ? "—" : $"{RetentionPercent:F0}%";
    public string RetentionHint => RetentionSamples == 0
        ? "还没有重复句样本"
        : $"{RetentionSamples} 句至少复习过一次";
    public string ResponseText => ResponseSamples == 0 ? "—" : $"{MedianResponseSeconds:F1} 秒";
    public string ResponseHint => ResponseSamples == 0
        ? "还没有有效反应时间"
        : $"最近答题中位 · {ResponseSamples} 条样本";
    public string ErrorText => RecentErrorCount.ToString();
    public string ErrorHint => RecentErrorCount == 0
        ? "近 7 天没有错题"
        : "近 7 天错题次数";
}

/// <summary>证据卡里的 7 天错题柱：Count 是错误次数，BarHeight 已按最大值压到 0–58。</summary>
public sealed class EvidenceDayItem
{
    public required string DayLabel { get; init; }
    public required int Count { get; init; }
    public required double BarHeight { get; init; }
}

public static class TodayPlanService
{
    /// <summary>
    /// 新学桶按“每天最多 8 句”和当前主线/推荐卡组剩余量取较小值。
    /// 今日已经练满目标，或当前站要做段末检查时，新学桶归零，避免计划和实际入口打架。
    /// </summary>
    public static TodayPlanSnapshot Build()
    {
        DataStore.NormalizeToday();
        AppData data = DataStore.Data;
        int newCount = NewCount(data);
        bool newBlockedByCheck = MainlineService.CurrentStation()?.NeedsCheck == true;

        HashSet<string> openSentenceMistakes = PendingMistakeSentenceIds();

        int dueCount = DataStore.GetDueItems(int.MaxValue)
            .Count(pair => !openSentenceMistakes.Contains(pair.Sentence.Id));
        int mistakeCount = MistakeBook.DueCount() + MistakeBook.MaintenanceCount();
        int keepCount = DataStore.ConsolidationCount();

        return new TodayPlanSnapshot
        {
            NewCount = newCount,
            DueCount = dueCount,
            MistakeCount = mistakeCount,
            KeepCount = keepCount,
            DailyGoal = data.DailyGoal,
            TodayDone = data.TodaySentences,
            NewBlockedByCheck = newBlockedByCheck
        };
    }

    public static int NewCount(AppData data)
    {
        int goalLeft = Math.Max(0, data.DailyGoal - data.TodaySentences);
        if (goalLeft == 0) return 0;

        MainlineStation? station = MainlineService.CurrentStation();
        int available;
        if (station != null)
        {
            if (station.NeedsCheck) return 0;
            available = Math.Max(0, station.Total - station.Seen);
        }
        else
        {
            Deck? deck = DataStore.GetRecommendedDeck();
            if (deck == null) return 0;
            (int learned, _, int total) = DataStore.GetDeckProgress(deck);
            available = Math.Max(0, total - learned);
        }

        return Math.Min(8, Math.Min(goalLeft, available));
    }

    /// <summary>到期桶：排除还在开放错题账里的句子，避免同一句既算复习又算错题。</summary>
    public static List<(Deck Deck, SentenceItem Sentence)> GetDueReviewItems(int max = 12)
    {
        if (max <= 0) return new List<(Deck, SentenceItem)>();
        HashSet<string> pendingMistakeIds = PendingMistakeSentenceIds();
        return DataStore.GetDueItems(int.MaxValue)
            .Where(pair => !pendingMistakeIds.Contains(pair.Sentence.Id))
            .Take(max)
            .ToList();
    }

    /// <summary>到期桶和错题桶互斥：开放错题全部排除；已清账但今天该回访的也排除。</summary>
    private static HashSet<string> PendingMistakeSentenceIds()
    {
        DateTime now = DateTime.Now;
        return MistakeBook.Entries()
            .Where(record => record.Kind == MistakeBook.Sentence)
            .Where(record => record.IsOpen || (record.Resolved && record.DueAt <= now))
            .Select(record => record.ItemId)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>错题桶：未掌握到期 + 已清账 30 天回访，先练最早到期的一批。</summary>
    public static IReadOnlyList<MistakeRecord> GetMistakeItems(int max = 12)
    {
        if (max <= 0) return Array.Empty<MistakeRecord>();
        return MistakeBook.DueEntries()
            .Concat(MistakeBook.MaintenanceEntries())
            .Take(max)
            .ToList();
    }

    public static ReviewEvidenceSnapshot BuildEvidence()
    {
        AppData data = DataStore.Data;

        // 保持率用“重复见过的句子”做分母：第一次见不算保持，第二次以后答对才算记住。
        List<SentenceMemory> repeated = data.Memory.Values
            .Where(memory => memory.Seen >= 2)
            .ToList();
        int repeatedSeen = repeated.Sum(memory => memory.Seen);
        int repeatedCorrect = repeated.Sum(memory => memory.Correct);
        double retention = repeatedSeen == 0 ? 0 : repeatedCorrect * 100.0 / repeatedSeen;

        List<double> responses = data.Memory.Values
            .Select(memory => memory.LastResponseSeconds)
            .Concat(data.Words.Values.Select(memory => memory.LastResponseSeconds))
            .Where(seconds => seconds > 0 && seconds < 300)
            .OrderBy(seconds => seconds)
            .ToList();
        double median = responses.Count == 0
            ? 0
            : responses.Count % 2 == 1
                ? responses[responses.Count / 2]
                : (responses[responses.Count / 2 - 1] + responses[responses.Count / 2]) / 2.0;

        DateTime today = DateTime.Today;
        var errors = new List<(DateTime Date, int Count)>();
        for (int offset = 6; offset >= 0; offset--)
        {
            DateTime date = today.AddDays(-offset);
            string key = date.ToString("yyyy-MM-dd");
            DayRecord? record = data.History.FirstOrDefault(item => item.Date == key);
            errors.Add((date, record == null ? 0 : Math.Max(0, record.Total - record.Correct)));
        }
        int maxErrors = Math.Max(1, errors.Max(item => item.Count));
        string[] labels = { "日", "一", "二", "三", "四", "五", "六" };
        List<EvidenceDayItem> errorDays = errors.Select(item => new EvidenceDayItem
        {
            DayLabel = item.Date.Date == today ? "今天" : labels[(int)item.Date.DayOfWeek],
            Count = item.Count,
            BarHeight = item.Count == 0 ? 2 : 6 + 52.0 * item.Count / maxErrors
        }).ToList();

        string topReasons = "暂无错题样本";
        List<IGrouping<string, MistakeRecord>> reasonGroups = MistakeBook.Entries()
            .Where(record => record.IsOpen && !string.IsNullOrWhiteSpace(record.Reason))
            .GroupBy(record => record.Reason)
            .OrderByDescending(group => group.Sum(record => Math.Max(1, record.WrongCount)))
            .Take(3)
            .ToList();
        if (reasonGroups.Count > 0)
        {
            topReasons = "主要错因：" + string.Join(" · ", reasonGroups
                .Select(group => $"{group.Key} {group.Sum(record => Math.Max(1, record.WrongCount))}"));
        }

        return new ReviewEvidenceSnapshot
        {
            RetentionPercent = retention,
            RetentionSamples = repeated.Count,
            MedianResponseSeconds = median,
            ResponseSamples = responses.Count,
            RecentErrorCount = errors.Sum(item => item.Count),
            TopReasons = topReasons,
            ErrorDays = errorDays
        };
    }
}
