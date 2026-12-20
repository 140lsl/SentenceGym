using System.IO;
using System.Text.Json;

namespace SentenceGym.Services;

/// <summary>
/// 发音专项内容库。课卡是静态资源，完成状态单独记在 AppData.Pronunciation，
/// 不往句子记忆里塞条目，避免影响复习计划。
/// </summary>
public static class PronunciationStore
{
    private static readonly Lazy<List<PronunciationLesson>> LessonsLazy = new(LoadLessons);

    public static IReadOnlyList<PronunciationLesson> Lessons => LessonsLazy.Value;

    public static int TotalLessons => Lessons.Count;

    public static int CompletedLessons =>
        Lessons.Count(lesson => ProgressOf(lesson.Id).Completed);

    public static PronunciationProgress ProgressOf(string lessonId)
    {
        PronunciationProgress? progress = DataStore.Data.Pronunciation.TryGetValue(lessonId, out var found)
            ? found
            : null;
        return progress ?? new PronunciationProgress();
    }

    public static void MarkCompleted(PronunciationLesson lesson, int correct, int quizTotal)
    {
        PronunciationProgress? progress = DataStore.Data.Pronunciation.TryGetValue(lesson.Id, out var found)
            ? found
            : null;
        if (progress == null)
        {
            progress = new PronunciationProgress();
            DataStore.Data.Pronunciation[lesson.Id] = progress;
        }

        progress.Completed = true;
        progress.Attempts++;
        progress.Correct = Math.Max(progress.Correct, correct);
        progress.QuizTotal = Math.Max(progress.QuizTotal, quizTotal);
        progress.LastAt = DateTime.Now;
        DataStore.Save();
    }

    public static string FirstUnfinishedId()
    {
        return Lessons.FirstOrDefault(lesson => !ProgressOf(lesson.Id).Completed)?.Id ?? "";
    }

    private static List<PronunciationLesson> LoadLessons()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Resources", "pronunciation", "lessons.json");
        try
        {
            if (!File.Exists(path)) return new List<PronunciationLesson>();
            PronunciationLibrary? library = JsonSerializer.Deserialize<PronunciationLibrary>(File.ReadAllText(path));
            if (library?.Lessons == null) return new List<PronunciationLesson>();
            return library.Lessons
                .Where(lesson => !string.IsNullOrWhiteSpace(lesson.Id))
                .OrderBy(lesson => lesson.Number)
                .ToList();
        }
        catch
        {
            return new List<PronunciationLesson>();
        }
    }
}

public sealed class PronunciationLibrary
{
    public string Title { get; set; } = "";
    public string Subtitle { get; set; } = "";
    public List<PronunciationLesson> Lessons { get; set; } = new();
}
