using System.IO;
using System.Text.Json;

namespace SentenceGym.Services;

/// <summary>语法微课内容库；完成状态单独记在 AppData.GrammarLessons。</summary>
public static class GrammarStore
{
    private static readonly Lazy<List<GrammarLesson>> LessonsLazy = new(LoadLessons);

    public static IReadOnlyList<GrammarLesson> Lessons => LessonsLazy.Value;

    public static int TotalLessons => Lessons.Count;

    public static int CompletedLessons =>
        Lessons.Count(lesson => ProgressOf(lesson.Id).Completed);

    public static GrammarProgress ProgressOf(string lessonId)
    {
        GrammarProgress? progress = DataStore.Data.GrammarLessons.TryGetValue(lessonId, out var found)
            ? found
            : null;
        return progress ?? new GrammarProgress();
    }

    public static void MarkCompleted(GrammarLesson lesson, int correct, int total)
    {
        GrammarProgress? progress = DataStore.Data.GrammarLessons.TryGetValue(lesson.Id, out var found)
            ? found
            : null;
        if (progress == null)
        {
            progress = new GrammarProgress();
            DataStore.Data.GrammarLessons[lesson.Id] = progress;
        }

        progress.Completed = true;
        progress.Correct = Math.Max(progress.Correct, correct);
        progress.Total = Math.Max(progress.Total, total);
        progress.LastAt = DateTime.Now;
        DataStore.Save();
    }

    public static string FirstUnfinishedId()
    {
        return Lessons.FirstOrDefault(lesson => !ProgressOf(lesson.Id).Completed)?.Id ?? "";
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static List<GrammarLesson> LoadLessons()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Resources", "grammar", "lessons.json");
        try
        {
            if (!File.Exists(path)) return new List<GrammarLesson>();
            GrammarLibrary? library = JsonSerializer.Deserialize<GrammarLibrary>(File.ReadAllText(path), JsonOptions);
            if (library?.Lessons == null) return new List<GrammarLesson>();
            return library.Lessons
                .Where(lesson => !string.IsNullOrWhiteSpace(lesson.Id))
                .OrderBy(lesson => lesson.Number)
                .ToList();
        }
        catch
        {
            return new List<GrammarLesson>();
        }
    }
}

public sealed class GrammarLibrary
{
    public string Title { get; set; } = "";
    public string Subtitle { get; set; } = "";
    public List<GrammarLesson> Lessons { get; set; } = new();
}
