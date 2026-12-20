using System.Windows.Media;

namespace SentenceGym;

/// <summary>课程轨道：入门主线 / 日常生活拓展 / 四级全量。</summary>
public enum CourseTrack
{
    Starter = 0,
    Daily = 1,
    Cet4 = 2
}

/// <summary>
/// 三条课程轨道：
/// - 入门：最高频的 1000 个可出题词按梯队顺序切成 100 课，每课 10 词，逐课解锁。
/// - 日常生活：第 2 档生活词按出现频率切成短课，扩展但全部开放。
/// - 四级：四级全量词（当前 4451 词）按四级序号切成每课 10 词，自由进入。
///
/// 课程不维护自己的进度账本——完成与否只看这 10 个词的记忆状态，
/// 所以零散练过的词回到课程里自动算数，不会出现两套进度打架。
/// 四级轨道里有一部分词本来就收在高频档里，记忆键仍是原来那个（VocabStore 加载时已去重）。
/// </summary>
public static class CourseStore
{
    public const int WordsPerLesson = 10;

    private static readonly Lazy<List<List<CoreWord>>> StarterLessonsLazy =
        new(() => Slice(VocabStore.CourseWords, 100));

    private static readonly Lazy<List<List<CoreWord>>> DailyLessonsLazy =
        new(() => Slice(VocabStore.DailyWords, int.MaxValue));

    private static readonly Lazy<List<List<CoreWord>>> Cet4LessonsLazy =
        new(() => Slice(VocabStore.Cet4Words, int.MaxValue));

    private static List<List<CoreWord>> Slice(IReadOnlyList<CoreWord> words, int maxLessons)
    {
        var result = new List<List<CoreWord>>();
        for (int start = 0; start < words.Count; start += WordsPerLesson)
        {
            result.Add(words.Skip(start).Take(WordsPerLesson).ToList());
            if (result.Count >= maxLessons) break;
        }
        // 尾课只剩一两个词时并入上一课——单独开一课「0/1」既难看也没法练
        if (result.Count > 1 && result[^1].Count < 5)
        {
            result[^2].AddRange(result[^1]);
            result.RemoveAt(result.Count - 1);
        }
        return result;
    }

    private static List<List<CoreWord>> Lessons(CourseTrack track) => track switch
    {
        CourseTrack.Daily => DailyLessonsLazy.Value,
        CourseTrack.Cet4 => Cet4LessonsLazy.Value,
        _ => StarterLessonsLazy.Value
    };

    private static readonly Lazy<Dictionary<int, string>> BandLabelsLazy = new(() =>
        VocabStore.AllBands.ToDictionary(b => b.Band, b => b.Label));
    private static Dictionary<int, string> BandLabels => BandLabelsLazy.Value;

    public static int TotalLessons(CourseTrack track = CourseTrack.Starter) => Lessons(track).Count;

    public static int TotalWords(CourseTrack track = CourseTrack.Starter) =>
        Lessons(track).Sum(l => l.Count);

    public static IReadOnlyList<CoreWord> WordsOf(int lesson, CourseTrack track = CourseTrack.Starter)
    {
        List<List<CoreWord>> lessons = Lessons(track);
        return lesson >= 1 && lesson <= lessons.Count ? lessons[lesson - 1] : Array.Empty<CoreWord>();
    }

    /// <summary>一课「完成」= 10 个词全部达到掌握线（和高频词页口径一致）。</summary>
    public static (int Seen, int Mastered, int Total) ProgressOf(int lesson, CourseTrack track = CourseTrack.Starter)
    {
        IReadOnlyList<CoreWord> words = WordsOf(lesson, track);
        int seen = words.Count(w => VocabStore.IsSeen(w.Id));
        int mastered = words.Count(w => VocabStore.IsMastered(w.Id));
        return (seen, mastered, words.Count);
    }

    public static bool IsComplete(int lesson, CourseTrack track = CourseTrack.Starter)
    {
        var (_, mastered, total) = ProgressOf(lesson, track);
        return total > 0 && mastered == total;
    }

    /// <summary>
    /// 解锁规则随轨道不同：
    /// - 入门：第 1 课默认开；上一课学完、或本课已有掌握词才开放（零散练过的不挡门）。
    /// - 日常生活 / 四级：全部开放，扩展线用来补缺口，锁住反而挡路。
    /// </summary>
    public static bool IsUnlocked(int lesson, CourseTrack track = CourseTrack.Starter)
    {
        if (lesson < 1 || lesson > TotalLessons(track)) return false;
        if (track != CourseTrack.Starter) return true;
        if (lesson == 1) return true;
        if (IsComplete(lesson - 1, track)) return true;
        var (_, mastered, _) = ProgressOf(lesson, track);
        return mastered > 0;
    }

    /// <summary>当前该学的课：第一个已解锁但没学完的课。</summary>
    public static int CurrentLesson(CourseTrack track = CourseTrack.Starter)
    {
        for (int i = 1; i <= TotalLessons(track); i++)
            if (IsUnlocked(i, track) && !IsComplete(i, track)) return i;
        return TotalLessons(track);   // 全学完了，停在最后一课供重练
    }

    public static int CompletedLessons(CourseTrack track = CourseTrack.Starter)
    {
        int total = TotalLessons(track);
        int done = 0;
        for (int i = 1; i <= total; i++)
            if (IsComplete(i, track)) done++;
        return done;
    }

    /// <summary>生成一课的词题，保持课程词序；走句子练习引擎的词卡流程。</summary>
    public static List<WordPracticeItem> BuildLessonSession(int lesson, CourseTrack track = CourseTrack.Starter) =>
        VocabStore.BuildPracticeForWords(WordsOf(lesson, track));

    /// <summary>轨道里已经达到掌握线的词数（用于进度卡，不必逐课累加）。</summary>
    public static int MasteredWords(CourseTrack track)
    {
        IReadOnlyList<CoreWord> all = track switch
        {
            CourseTrack.Daily => VocabStore.DailyWords,
            CourseTrack.Cet4 => VocabStore.Cet4Words,
            _ => VocabStore.CourseWords
        };
        return all.Count(w => VocabStore.IsMastered(w.Id));
    }

    public static string TrackTitle(CourseTrack track) => track switch
    {
        CourseTrack.Daily => "日常生活",
        CourseTrack.Cet4 => "四级词汇",
        _ => "入门课程"
    };

    public static List<LessonCardItem> Cards(CourseTrack track = CourseTrack.Starter, int from = 1, int to = 0)
    {
        int total = TotalLessons(track);
        int last = to > 0 ? Math.Min(to, total) : total;
        int first = Math.Max(1, from);
        int current = CurrentLesson(track);

        var result = new List<LessonCardItem>();
        for (int i = first; i <= last; i++)
        {
            IReadOnlyList<CoreWord> words = WordsOf(i, track);
            var (seen, mastered, count) = ProgressOf(i, track);
            bool complete = count > 0 && mastered == count;
            bool unlocked = IsUnlocked(i, track);
            string band = track switch
            {
                CourseTrack.Cet4 => "四级",
                CourseTrack.Daily => "生活",
                _ => words.Count > 0 && BandLabels.TryGetValue(words[0].Band, out string? label) ? label : "高频词"
            };

            result.Add(new LessonCardItem
            {
                Number = i,
                BandLabel = band,
                Seen = seen,
                Mastered = mastered,
                Total = count,
                Percent = count == 0 ? 0 : mastered * 100.0 / count,
                Complete = complete,
                Unlocked = unlocked,
                IsCurrent = i == current && !complete,
                StatusText = complete ? "已掌握" : !unlocked ? "未解锁" : seen > 0 ? "进行中" : "开始",
                AccentBrush = complete ? (Brush)Palette.Success.Clone()
                    : i == current ? Palette.Coral
                    : track != CourseTrack.Starter
                        ? (seen > 0 ? Palette.Lime : Palette.Theme("SoftBrush", Palette.Soft))
                        : unlocked ? Palette.Lime : Palette.Theme("SoftBrush", Palette.Soft),
                ForegroundBrush = complete ? Palette.White
                    : i == current || (track != CourseTrack.Starter ? seen > 0 : unlocked)
                        ? Palette.Ink
                        : Palette.Theme("InkBrush", Palette.Ink)
            });
        }
        return result;
    }
}
