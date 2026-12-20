using System;
using System.Collections.Generic;
using System.Linq;
using SentenceGym.Services;

namespace SentenceGym;

public enum QuickKind
{
    /// <summary>看中文，选英文词。</summary>
    ZhPick,
    /// <summary>看英文，选中文意思。</summary>
    EnPick,
    /// <summary>看中文，把这个词拼出来。</summary>
    Spell,
    /// <summary>听发音，选中文意思。</summary>
    Listen,
    /// <summary>整句自由翻译（意思到就算过）。</summary>
    SentenceWrite
}

/// <summary>快练里的一道题：一屏只放这一道，答完立刻换下一道。</summary>
public sealed class QuickQuestion
{
    public required QuickKind Kind { get; init; }
    public required string Prompt { get; init; }
    public required string SubPrompt { get; init; }
    public required string Answer { get; init; }
    public required List<string> Options { get; init; }
    public required int AnswerIndex { get; init; }
    public CoreWord? Word { get; init; }
    public SentenceItem? Sentence { get; init; }

    public bool IsTyped => Kind is QuickKind.Spell or QuickKind.SentenceWrite;
    public bool IsListening => Kind == QuickKind.Listen;

    public string KindLabel => Kind switch
    {
        QuickKind.ZhPick => "看中文 · 选英文",
        QuickKind.EnPick => "看英文 · 选意思",
        QuickKind.Spell => "看中文 · 拼出来",
        QuickKind.Listen => "听发音 · 选意思",
        _ => "整句翻译 · 意思到就算过"
    };

    /// <summary>拼写题的首字母 + 长度提示，别让人从零猜。</summary>
    public string Pattern
    {
        get
        {
            string word = Answer;
            if (word.Length <= 1) return word;
            char first = char.ToUpperInvariant(word[0]);
            return $"{first} {string.Join("·", Enumerable.Repeat("_", word.Length - 1))}（{word.Length} 个字母）";
        }
    }

    /// <summary>答完给的一句话补充：词题给例句，句题给原句。</summary>
    public string Reveal => Kind == QuickKind.SentenceWrite
        ? Sentence?.English ?? Answer
        : Word == null
            ? Answer
            : string.IsNullOrWhiteSpace(Word.Example)
                ? Answer
                : $"{Word.Example}　{Word.ExampleZh}";
}

public enum QuickDrillMode
{
    /// <summary>按今天的账配题：到期 → 错题 → 巩固 → 新词。</summary>
    Today,
    /// <summary>混合巩固：已掌握到期的词 + 已掌握到期的句子，句词各来一点。</summary>
    Consolidation
}

public static class QuickDrillService
{
    public const int RoundSize = 5;
    public const int MaxMisses = 3;

    public static QuickRound Build(QuickDrillMode mode = QuickDrillMode.Today)
    {
        List<CoreWord> words = mode == QuickDrillMode.Consolidation
            ? BuildConsolidationWords()
            : BuildTodayWords();

        QuickQuestion? sentenceQuestion = mode == QuickDrillMode.Consolidation
            ? BuildConsolidationSentence()
            : null;

        // 一局 5 题：句题只占第 3 题，其余全是 3 秒能答完的词题。
        var kinds = new List<QuickKind>
        {
            QuickKind.ZhPick, QuickKind.EnPick, QuickKind.Spell, QuickKind.Listen, QuickKind.ZhPick
        };

        var questions = new List<QuickQuestion>();
        for (int i = 0; i < RoundSize; i++)
        {
            if (i == 2 && sentenceQuestion != null)
            {
                questions.Add(sentenceQuestion);
                continue;
            }
            CoreWord? word = words.Count == 0 ? null : words[questions.Count % words.Count];
            if (word == null) break;
            QuickKind kind = kinds[i % kinds.Count];
            // 没词可拼就退化成选意思，不让一局里出现空题。
            if (kind == QuickKind.Spell && word.Word.Length < 3) kind = QuickKind.EnPick;
            questions.Add(BuildWordQuestion(word, kind));
        }

        if (questions.Count == 0)
            questions.Add(BuildFallbackQuestion());

        return new QuickRound
        {
            Mode = mode,
            Questions = questions,
            SourceLabel = mode == QuickDrillMode.Consolidation ? "混合巩固" : "今日快练"
        };
    }

    // ==================== 配题 ====================

    /// <summary>
    /// 今日配题顺序就是账本的优先级：到期该复习的先来，再是错题，再是巩固，最后才补新词。
    /// 每个池子都限量，避免一局快练把整个复习队列拖进来。
    /// </summary>
    private static List<CoreWord> BuildTodayWords()
    {
        var picked = new List<CoreWord>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Take(IEnumerable<CoreWord> source, int limit)
        {
            int added = 0;
            foreach (CoreWord word in source)
            {
                if (added >= limit) break;
                if (!seen.Add(word.Id)) continue;
                picked.Add(word);
                added++;
            }
        }

        Take(VocabStore.GetDueWords(30), 3);
        Take(MistakeWords(), 2);
        Take(ConsolidationWords(), 2);
        Take(NewWords(), 2);
        Take(RandomWords(2), 2);

        // 一局 5 题尽量用 5 个不同的词；不够就从实词池补足。
        if (picked.Count < RoundSize) Take(RandomWords(RoundSize - picked.Count), RoundSize - picked.Count);
        return picked;
    }

    /// <summary>从实词池里随机取几个，避免兜底题永远是 abandon / ability 这几个。</summary>
    private static IEnumerable<CoreWord> RandomWords(int count)
    {
        List<CoreWord> pool = DistractorPool();
        if (pool.Count == 0) yield break;
        int start = Random.Shared.Next(pool.Count);
        for (int i = 0; i < count && i < pool.Count; i++)
            yield return pool[(start + i) % pool.Count];
    }

    private static List<CoreWord> BuildConsolidationWords()
    {
        var picked = new List<CoreWord>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (CoreWord word in ConsolidationWords().Concat(MistakeWords()).Concat(VocabStore.GetDueWords(20)))
        {
            if (picked.Count >= 4) break;
            if (!seen.Add(word.Id)) continue;
            picked.Add(word);
        }
        if (picked.Count == 0)
            picked.AddRange(VocabStore.PickWords(1, 4));
        return picked;
    }

    /// <summary>错题账里未掌握的词，先练错得最多的。</summary>
    private static IEnumerable<CoreWord> MistakeWords()
    {
        var ids = new HashSet<string>(
            MistakeBook.Entries()
                .Where(record => record.Kind == MistakeBook.Word && record.IsOpen)
                .OrderByDescending(record => record.WrongCount)
                .Select(record => record.ItemId),
            StringComparer.OrdinalIgnoreCase);
        if (ids.Count == 0) yield break;
        foreach (CoreWord word in VocabStore.AllWords)
        {
            if (ids.Contains(word.Id)) yield return word;
        }
    }

    /// <summary>巩固池的词：已经到 Level 3 以上、还没到 Level 5，且今天不到期的。</summary>
    private static IEnumerable<CoreWord> ConsolidationWords()
    {
        DateTime now = DateTime.Now;
        var ids = new HashSet<string>(
            DataStore.Data.Words
                .Where(pair => pair.Value.Seen > 0 && pair.Value.Level >= 3 && pair.Value.Level < 5)
                .Where(pair => pair.Value.DueDate is not DateTime due || due > now)
                .OrderByDescending(pair => pair.Value.LastSeen ?? DateTime.MinValue)
                .Take(40)
                .Select(pair => pair.Key),
            StringComparer.OrdinalIgnoreCase);
        if (ids.Count == 0) yield break;
        foreach (CoreWord word in VocabStore.AllWords)
        {
            if (ids.Contains(word.Id)) yield return word;
        }
    }

    private static IEnumerable<CoreWord> NewWords()
    {
        return VocabStore.PickWords(1, 8).Where(word => VocabStore.GetLevel(word.Id) == 0);
    }

    private static QuickQuestion? BuildConsolidationSentence()
    {
        var items = DataStore.GetConsolidationItems(4);
        if (items.Count == 0) return null;
        SentenceItem sentence = items[Random.Shared.Next(items.Count)].Sentence;
        return new QuickQuestion
        {
            Kind = QuickKind.SentenceWrite,
            Prompt = sentence.Chinese,
            SubPrompt = "整句写出来 · 关键词到位就算过",
            Answer = sentence.English,
            Options = new List<string>(),
            AnswerIndex = -1,
            Sentence = sentence
        };
    }

    private static QuickQuestion BuildFallbackQuestion() => new()
    {
        Kind = QuickKind.ZhPick,
        Prompt = "你好",
        SubPrompt = "热身题",
        Answer = "hello",
        Options = new List<string> { "hello", "sorry", "water", "early" },
        AnswerIndex = 0
    };

    // ==================== 出题 ====================

    private static QuickQuestion BuildWordQuestion(CoreWord word, QuickKind kind)
    {
        switch (kind)
        {
            case QuickKind.EnPick:
            {
                List<string> meanings = Distract(word, useMeaning: true);
                return new QuickQuestion
                {
                    Kind = QuickKind.EnPick,
                    Prompt = word.Word,
                    SubPrompt = string.Join("  ", new[] { word.Phonetic, word.PartOfSpeech }
                        .Where(part => !string.IsNullOrWhiteSpace(part))),
                    Answer = word.Meaning,
                    Options = meanings,
                    AnswerIndex = meanings.IndexOf(word.Meaning),
                    Word = word
                };
            }
            case QuickKind.Spell:
                return new QuickQuestion
                {
                    Kind = QuickKind.Spell,
                    Prompt = word.Meaning,
                    SubPrompt = $"{word.PartOfSpeech} · 拼出这个单词",
                    Answer = word.Word,
                    Options = new List<string>(),
                    AnswerIndex = -1,
                    Word = word
                };
            case QuickKind.Listen:
            {
                List<string> meanings = Distract(word, useMeaning: true);
                return new QuickQuestion
                {
                    Kind = QuickKind.Listen,
                    Prompt = "🔊",
                    SubPrompt = "听发音，选它是什么意思",
                    Answer = word.Meaning,
                    Options = meanings,
                    AnswerIndex = meanings.IndexOf(word.Meaning),
                    Word = word
                };
            }
            default:
            {
                List<string> words = Distract(word, useMeaning: false);
                return new QuickQuestion
                {
                    Kind = QuickKind.ZhPick,
                    Prompt = word.Meaning,
                    SubPrompt = $"{word.PartOfSpeech} · 选对应的英文",
                    Answer = word.Word,
                    Options = words,
                    AnswerIndex = words.IndexOf(word.Word),
                    Word = word
                };
            }
        }
    }

    /// <summary>3 个干扰项 + 正解，打乱后返回；先同词性、再同 band，最后才放宽到全库。</summary>
    private static List<string> Distract(CoreWord answer, bool useMeaning)
    {
        string Correct(CoreWord word) => useMeaning ? word.Meaning : word.Word;

        var options = new List<string> { Correct(answer) };
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Correct(answer) };

        List<CoreWord> pool = DistractorPool();
        if (pool.Count == 0) return options;

        // 随机起点：同一个词每次的干扰项不该一模一样。
        int start = Random.Shared.Next(pool.Count);
        IEnumerable<CoreWord> Rotated()
        {
            for (int i = 0; i < pool.Count; i++) yield return pool[(start + i) % pool.Count];
        }

        IEnumerable<CoreWord> candidates = Rotated()
            .Where(word => word.PartOfSpeech == answer.PartOfSpeech && word.Band == answer.Band)
            .Concat(Rotated().Where(word => word.Band == answer.Band))
            .Concat(Rotated());

        int guard = 0;
        foreach (CoreWord candidate in candidates)
        {
            if (options.Count >= 4 || guard++ > 400) break;
            if (candidate.Id == answer.Id) continue;
            string text = Correct(candidate);
            if (string.IsNullOrWhiteSpace(text) || !used.Add(text)) continue;
            options.Add(text);
        }

        // 打乱：正解不能总在第一项
        for (int i = options.Count - 1; i > 0; i--)
        {
            int j = Random.Shared.Next(i + 1);
            (options[i], options[j]) = (options[j], options[i]);
        }
        return options;
    }

    /// <summary>
    /// 干扰项池：只要实词。之前直接拿全库前几条，会出现 the / a / be 这种选项，
    /// 一眼就能排除，题目等于白送。
    /// </summary>
    private static List<CoreWord> DistractorPool()
    {
        if (_distractorPool.Count > 0) return _distractorPool;
        _distractorPool = VocabStore.AllWords
            .Where(word => word.FormType == "base")
            .Where(word => word.Word.Length >= 2 && !string.IsNullOrWhiteSpace(word.Meaning))
            .Where(word => !FunctionWords.Contains(word.Word))
            .ToList();
        if (_distractorPool.Count == 0) _distractorPool = VocabStore.AllWords.ToList();
        return _distractorPool;
    }

    private static List<CoreWord> _distractorPool = new();

    /// <summary>功能词不进干扰项：它们没有实义，放进来只会让题变简单。</summary>
    private static readonly HashSet<string> FunctionWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "a", "an", "be", "am", "is", "are", "was", "were", "do", "does", "did",
        "i", "you", "he", "she", "it", "we", "they", "me", "him", "her", "us", "them",
        "my", "your", "his", "its", "our", "their", "this", "that", "these", "those",
        "to", "of", "in", "on", "at", "for", "with", "and", "or", "but", "so", "if",
        "not", "no", "yes", "there", "here", "as", "by", "from", "up", "down", "out"
    };

    // ==================== 记账 ====================

    /// <summary>
    /// 快练的每一题都走正式账本：词题进词记忆 + 错题本，句题进句记忆。
    /// “随手玩两分钟”也必须留下痕迹，否则快练就成了不产生复习计划的假练习。
    /// </summary>
    public static int Commit(QuickQuestion question, bool correct, int combo, double responseSeconds)
    {
        if (question.Word != null)
        {
            return VocabStore.RecordAnswer(question.Word.Id, correct, markMastered: false,
                responseSeconds: responseSeconds,
                reason: correct ? "" : $"快练{(question.Kind == QuickKind.Listen ? "听音" : "选义")}错",
                courseId: "quick-drill", courseTitle: "60 秒快练");
        }

        if (question.Sentence != null)
        {
            return DataStore.RecordAnswer(question.Sentence, correct, combo, responseSeconds,
                correct ? "" : "快练整句翻译未达", "quick-drill", "60 秒快练",
                bareSay: correct && question.Kind == QuickKind.SentenceWrite);
        }
        return 0;
    }
}

/// <summary>一局快练。</summary>
public sealed class QuickRound
{
    public required QuickDrillMode Mode { get; init; }
    public required List<QuickQuestion> Questions { get; init; }
    public required string SourceLabel { get; init; }

    public int Total => Questions.Count;
}
