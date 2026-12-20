using System;
using System.Collections.Generic;
using System.Linq;

namespace SentenceGym;

/// <summary>
/// 句子、单词、语法三个来源共用的错题账。
/// 写账不单独 Save，跟随调用方已有的 Save，避免一次答题写两遍磁盘。
/// </summary>
public static class MistakeBook
{
    public const string Sentence = "sentence";
    public const string Word = "word";
    public const string Grammar = "grammar";

    public const string ReasonLookAnswer = "看答案";
    public const string ReasonSpelling = "拼错";
    public const string ReasonOrder = "词序";
    public const string ReasonListening = "没听清";
    public const string ReasonGrammar = "语法";
    public const string ReasonUnfamiliar = "不认识";
    public const string ReasonLegacy = "历史错题";
    public const string ReasonCheck = "段末检查";
    public const string ReasonRetry = "重练";

    public static string Key(string kind, string itemId) => $"{kind}:{itemId}";

    public static IReadOnlyList<MistakeRecord> Entries()
    {
        return DataStore.Data.Mistakes?.Values
            .OrderByDescending(mistake => mistake.LastWrongAt ?? DateTime.MinValue)
            .ToList() ?? new List<MistakeRecord>();
    }

    /// <summary>今天该回炉的未掌握错题。</summary>
    public static IReadOnlyList<MistakeRecord> DueEntries()
    {
        DateTime now = DateTime.Now;
        return Entries()
            .Where(mistake => mistake.IsOpen
                && mistake.DueAt != null
                && mistake.DueAt <= now)
            .OrderBy(mistake => mistake.DueAt)
            .ThenByDescending(mistake => mistake.LastWrongAt ?? DateTime.MinValue)
            .ToList();
    }

    public static int DueCount() => DueEntries().Count;

    /// <summary>已经清账、但到了 30 天回访时间的记录。</summary>
    public static IReadOnlyList<MistakeRecord> MaintenanceEntries()
    {
        DateTime now = DateTime.Now;
        return Entries()
            .Where(mistake => mistake.Resolved
                && mistake.DueAt != null
                && mistake.DueAt <= now)
            .OrderBy(mistake => mistake.DueAt)
            .ThenByDescending(mistake => mistake.LastSeenAt ?? DateTime.MinValue)
            .ToList();
    }

    public static int MaintenanceCount() => MaintenanceEntries().Count;

    /// <summary>旧统一账或早先写入的记录可能没有 DueAt，首次加载时补上排期。</summary>
    public static void EnsureScheduled()
    {
        if (DataStore.Data.Mistakes == null) return;
        bool changed = false;
        DateTime now = DateTime.Now;
        foreach (MistakeRecord record in DataStore.Data.Mistakes.Values)
        {
            if (!record.IsOpen)
            {
                // 已清账记录不再参与“错题回炉”，但要在 30 天后回来做一次维持检查。
                if (record.DueAt == null)
                {
                    DateTime anchor = record.LastSeenAt ?? record.LastWrongAt ?? now;
                    record.DueAt = anchor.Date.AddDays(30);
                    changed = true;
                }
                continue;
            }
            if (record.DueAt == null)
            {
                DateTime anchor = record.LastWrongAt ?? record.FirstWrongAt ?? now;
                record.DueAt = anchor.Date.AddDays(1);
                changed = true;
            }
        }
        if (changed) DataStore.Save();
    }

    public static int OpenCount() => Entries().Count(mistake => mistake.IsOpen);

    public static void RecordWrong(
        string kind, string itemId, string courseId, string courseTitle,
        string prompt, string answer, string reason)
    {
        if (string.IsNullOrWhiteSpace(kind) || string.IsNullOrWhiteSpace(itemId)) return;
        DataStore.Data.Mistakes ??= new Dictionary<string, MistakeRecord>();
        string key = Key(kind, itemId);
        DateTime now = DateTime.Now;
        MistakeRecord record = DataStore.Data.Mistakes.TryGetValue(key, out MistakeRecord? existing)
            ? existing
            : new MistakeRecord
            {
                Kind = kind,
                ItemId = itemId,
                FirstWrongAt = now
            };
        record.Kind = kind;
        record.ItemId = itemId;
        record.CourseId = courseId;
        record.CourseTitle = courseTitle;
        if (!string.IsNullOrWhiteSpace(prompt)) record.Prompt = prompt;
        if (!string.IsNullOrWhiteSpace(answer)) record.Answer = answer;
        record.Reason = reason;
        record.WrongCount++;
        record.CorrectStreak = 0;
        record.Resolved = false;
        record.IsLegacy = false;
        record.LastWrongAt = now;
        record.LastSeenAt = now;
        record.DueAt = now.Date;
        record.FirstWrongAt ??= now;
        DataStore.Data.Mistakes[key] = record;
    }

    public static void MarkCorrect(string kind, string itemId)
    {
        if (DataStore.Data.Mistakes == null) return;
        if (!DataStore.Data.Mistakes.TryGetValue(Key(kind, itemId), out MistakeRecord? record)) return;
        record.CorrectStreak++;
        record.LastSeenAt = DateTime.Now;
        if (record.CorrectStreak >= 2)
        {
            // 不把“清账”当成永久移除：先排 30 天后的维持回访。
            record.Resolved = true;
            record.DueAt = DateTime.Now.Date.AddDays(30);
        }
        else
        {
            record.DueAt = DateTime.Now.Date.AddDays(1);
        }
    }

    /// <summary>
    /// 一次性把旧句子 Lapses、词 Lapses、语法 Mistake、段末检查 WrongIds
    /// 并进统一账。旧账没有错因，统一标成“历史错题”，不伪造原因。
    /// </summary>
    public static void ImportLegacy()
    {
        if (DataStore.Data.MistakesImported) return;
        DataStore.Data.Mistakes ??= new Dictionary<string, MistakeRecord>();

        Dictionary<string, List<(Deck Deck, SentenceItem Sentence)>> sentences = new();
        foreach (Deck deck in DataStore.AllDecks)
        {
            foreach (SentenceItem sentence in deck.Sentences)
            {
                if (!sentences.TryGetValue(sentence.Id, out List<(Deck Deck, SentenceItem Sentence)>? bucket))
                {
                    bucket = new List<(Deck Deck, SentenceItem Sentence)>();
                    sentences[sentence.Id] = bucket;
                }
                bucket.Add((deck, sentence));
            }
        }

        foreach ((string id, SentenceMemory memory) in DataStore.Data.Memory)
        {
            if (memory.Lapses <= 0 || !sentences.TryGetValue(id, out List<(Deck Deck, SentenceItem Sentence)>? found))
                continue;
            Deck deck = found[0].Deck;
            bool multiple = found.Select(pair => pair.Deck.Id).Distinct(StringComparer.Ordinal).Count() > 1;
            UpsertLegacy(Sentence, id,
                multiple ? "multi" : deck.Id,
                multiple ? "多门课程" : deck.Title,
                found[0].Sentence.Chinese, found[0].Sentence.English, memory.Lapses,
                memory.LastSeen ?? memory.DueDate, ReasonLegacy);
        }

        Dictionary<string, CoreWord> words = VocabStore.AllWords
            .GroupBy(word => word.Id)
            .ToDictionary(group => group.Key, group => group.First());
        foreach ((string id, WordMemory memory) in DataStore.Data.Words)
        {
            if (memory.Lapses <= 0 || !words.TryGetValue(id, out CoreWord? word)) continue;
            UpsertLegacy(Word, id, "vocab", "背单词", word.Meaning, word.Word,
                memory.Lapses, memory.LastSeen, ReasonLegacy);
        }

        Dictionary<string, GrammarDrillItem> drills = GrammarDrillBank.Items
            .GroupBy(item => item.Id)
            .ToDictionary(group => group.Key, group => group.First());
        foreach ((string id, GrammarDrillMistake mistake) in DataStore.Data.GrammarDrill.Mistakes)
        {
            if (!drills.TryGetValue(id, out GrammarDrillItem? item)) continue;
            string answer = item.AnswerIndex >= 0 && item.AnswerIndex < item.Options.Count
                ? item.Options[item.AnswerIndex]
                : "";
            UpsertLegacy(Grammar, id, item.LessonId, item.LessonTitle,
                item.Prompt.Length > 0 ? item.Prompt : item.Sentence, answer,
                Math.Max(1, mistake.Misses), mistake.LastWrongAt, ReasonGrammar);
        }

        foreach ((string key, StationCheckResult check) in DataStore.Data.StationChecks)
        {
            int split = key.LastIndexOf(':');
            if (split <= 0) continue;
            string deckId = key[..split];
            Deck? deck = DataStore.AllDecks.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, deckId, StringComparison.Ordinal));
            if (deck == null) continue;
            foreach (string sentenceId in check.WrongIds.Distinct(StringComparer.Ordinal))
            {
                if (!sentences.TryGetValue(sentenceId, out List<(Deck Deck, SentenceItem Sentence)>? found)) continue;
                UpsertLegacy(Sentence, sentenceId, deck.Id, deck.Title,
                    found[0].Sentence.Chinese, found[0].Sentence.English, 1,
                    check.LastAt, ReasonCheck);
            }
        }

        DataStore.Data.MistakesImported = true;
        DataStore.Save();
    }

    private static void UpsertLegacy(
        string kind, string itemId, string courseId, string courseTitle,
        string prompt, string answer, int wrongCount, DateTime? wrongAt, string reason)
    {
        string key = Key(kind, itemId);
        bool created = !DataStore.Data.Mistakes.TryGetValue(key, out MistakeRecord? record);
        if (created)
        {
            record = new MistakeRecord
            {
                Kind = kind,
                ItemId = itemId,
                CourseId = courseId,
                CourseTitle = courseTitle,
                FirstWrongAt = wrongAt,
                IsLegacy = true
            };
            DataStore.Data.Mistakes[key] = record;
        }
        if (string.IsNullOrWhiteSpace(record!.CourseTitle))
        {
            record.CourseId = courseId;
            record.CourseTitle = courseTitle;
        }
        if (!string.IsNullOrWhiteSpace(prompt)) record.Prompt = prompt;
        if (!string.IsNullOrWhiteSpace(answer)) record.Answer = answer;
        record.Reason = string.IsNullOrWhiteSpace(record.Reason) ? reason : record.Reason;
        // 旧版没有逐次事件，只保留各来源的累计次数；统一标为“历史约”，不冒充精确统计。
        record.WrongCount += Math.Max(1, wrongCount);
        record.FirstWrongAt ??= wrongAt;
        record.LastWrongAt = Later(record.LastWrongAt, wrongAt);
        record.LastSeenAt = Later(record.LastSeenAt, wrongAt);
        record.DueAt ??= wrongAt?.Date.AddDays(1) ?? DateTime.Today;
        record.IsLegacy = true;
    }

    private static DateTime? Later(DateTime? left, DateTime? right) =>
        left == null ? right : right == null ? left : (left > right ? left : right);
}
