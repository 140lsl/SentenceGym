using System.Text.RegularExpressions;
using SentenceGym.Services;

namespace SentenceGym;

/// <summary>
/// 语法刷题题库：从 12 节微课里把同一句拆成多个“只判断一件事”的小题。
/// 不另写长解释，目标是让主语 / 谓语 / 宾语 / 状语变成条件反射。
/// </summary>
public static class GrammarDrillBank
{
    private static readonly Lazy<List<GrammarDrillItem>> _lazy = new(Build);

    public static IReadOnlyList<GrammarDrillItem> Items => _lazy.Value;
    public static int Count => Items.Count;
    public static int GentleCount => Items.Count(item => item.Difficulty == 1);

    private static List<GrammarDrillItem> Build()
    {
        var items = new List<GrammarDrillItem>();
        var rng = new Random(20261122);
        foreach (GrammarLesson lesson in GrammarStore.Lessons)
        {
            int seq = 0;
            List<GrammarExample> examples = lesson.Examples;
            List<string> chinesePool = examples
                .Select(example => example.Chinese)
                .Where(text => !string.IsNullOrWhiteSpace(text))
                .Distinct()
                .ToList();

            foreach (GrammarExample example in examples)
            {
                GrammarPart? subject = Find(example, "主语");
                GrammarPart? predicate = FindPredicate(example);
                GrammarPart? obj = Find(example, "宾语（");
                obj ??= example.Parts.FirstOrDefault(part => part.Role == "宾语");
                GrammarPart? predicative = Find(example, "表语");
                GrammarPart? adverb = Find(example, "状语");
                GrammarPart? mainClause = example.Parts.FirstOrDefault(part => part.Role == "主句");
                GrammarPart? clause = example.Parts.FirstOrDefault(part => part.Role.Contains("宾语从句"));

                string sentence = example.English;
                string chinese = example.Chinese;

                if (subject != null)
                {
                    Add(items, lesson, ref seq, "subject", 1, sentence, chinese,
                        "这句话的主语是哪一个？",
                        subject.Text,
                        new[] { predicate?.Text, obj?.Text, predicative?.Text, adverb?.Text },
                        $"主语是这句话描述或动作的发出者：{subject.Text}。",
                        rng);
                }

                if (predicate != null)
                {
                    Add(items, lesson, ref seq, "predicate", 1, sentence, chinese,
                        "这句话的谓语（或系动词）是哪一个？",
                        predicate.Text,
                        new[] { subject?.Text, obj?.Text, predicative?.Text, adverb?.Text },
                        $"谓语是句子的核心动作或状态：{predicate.Text}。",
                        rng);
                }

                if (obj != null)
                {
                    Add(items, lesson, ref seq, "object", 2, sentence, chinese,
                        "这句话的宾语是哪一个？",
                        obj.Text,
                        new[] { subject?.Text, predicate?.Text, adverb?.Text },
                        $"宾语接受动作：{obj.Text}。",
                        rng);
                }

                if (predicative != null)
                {
                    Add(items, lesson, ref seq, "predicative", 2, sentence, chinese,
                        "这句话的表语是哪一个？",
                        predicative.Text,
                        new[] { subject?.Text, predicate?.Text, adverb?.Text },
                        $"系动词后面说明主语“是什么 / 怎么样”的部分是表语：{predicative.Text}。",
                        rng);
                }

                if (adverb != null)
                {
                    Add(items, lesson, ref seq, "adverbial", 2, sentence, chinese,
                        "哪个部分说明时间、地点或方式？",
                        adverb.Text,
                        new[] { subject?.Text, predicate?.Text, obj?.Text ?? predicative?.Text },
                        $"状语说明动作的时间、地点或方式：{adverb.Text}。",
                        rng);
                }

                if (subject != null && predicate != null)
                {
                    string third = obj?.Text is { Length: > 0 } ? "宾语"
                        : predicative?.Text is { Length: > 0 } ? "表语"
                        : "";
                    string predLabel = predicate.Role.Contains("系动词") ? "系动词" : "谓语";
                    string correct = third.Length == 0
                        ? $"主语 + {predLabel}"
                        : $"主语 + {predLabel} + {third}";
                    Add(items, lesson, ref seq, "stem", 2, sentence, chinese,
                        "这句话的主干顺序是？",
                        correct,
                        new[] { $"{predLabel} + 主语 + {third}".Trim(), $"状语 + 主语 + {predLabel}" },
                        "主干只保留“谁 + 做什么 / 是什么”，修饰语不抢主干。",
                        rng);
                }

                if (chinesePool.Count >= 2)
                {
                    Add(items, lesson, ref seq, "meaning", 1, sentence, chinese,
                        "这句英文最准确的中文意思是？",
                        chinese,
                        chinesePool.Where(text => !string.Equals(text, chinese, StringComparison.Ordinal)).Take(2),
                        "先抓主干，再看时间、地点等修饰语。",
                        rng);
                }

                string scrambled = Scramble(sentence, subject, predicate);
                if (scrambled.Length > 0)
                {
                    Add(items, lesson, ref seq, "english", 1, "", chinese,
                        $"哪句英文对应「{chinese}」？",
                        sentence,
                        new[] { scrambled, examples.FirstOrDefault(other => other != example)?.English },
                        "先按“主语 + 谓语”的顺序把句子立起来，再放修饰语。",
                        rng);
                }

                if (adverb != null)
                {
                    string bare = RemoveSpan(sentence, adverb.Text);
                    if (bare.Length > 0)
                    {
                        Add(items, lesson, ref seq, "remove-adverb", 2, "", chinese,
                            "去掉时间 / 地点 / 方式状语后，哪一句仍然是完整主干？",
                            bare,
                            new[] { sentence, examples.FirstOrDefault(other => other != example)?.English },
                            "状语可以拿走，主语和谓语不能丢。",
                            rng);
                    }

                    Add(items, lesson, ref seq, "move-adverb", 3, sentence, chinese,
                        "哪个成分可以移到句首，主干仍然完整？",
                        adverb.Text,
                        new[] { subject?.Text, predicate?.Text },
                        $"状语位置最灵活，可放句末或句首；{adverb.Text} 就是状语。",
                        rng);
                }

                if (subject != null && subject.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length > 1
                    && !subject.Role.Contains("从句") && !subject.Role.Contains("后置定语"))
                {
                    string head = subject.Text
                        .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                        .Last()
                        .Trim('.', ',', '!', '?', ';', ':');
                    string first = subject.Text
                        .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                        .First()
                        .Trim('.', ',', '!', '?', ';', ':');
                    if (!string.Equals(head, first, StringComparison.OrdinalIgnoreCase))
                    {
                        Add(items, lesson, ref seq, "subject-head", 3, sentence, chinese,
                            "主语部分的中心词是哪一个？",
                            head,
                            new[] { first, predicate?.Text },
                            $"主语的中心词决定“谁 / 什么”：{head}。",
                            rng);
                    }
                }

                if (mainClause != null)
                {
                    Add(items, lesson, ref seq, "main-clause", 2, sentence, chinese,
                        "哪一部分是主句？",
                        mainClause.Text,
                        new[] { clause?.Text, example.Parts.FirstOrDefault(part => part != mainClause)?.Text },
                        "主句能独立站住，宾语从句只是主句动词后面的内容。",
                        rng);
                }

                if (clause != null)
                {
                    Add(items, lesson, ref seq, "object-clause", 2, sentence, chinese,
                        "哪一部分是宾语从句？",
                        clause.Text,
                        new[] { mainClause?.Text, example.Parts.FirstOrDefault(part => part != clause)?.Text },
                        "宾语从句整体充当主句动词的宾语，语序要用陈述语序。",
                        rng);
                }

                if (subject == null || predicate == null)
                {
                    foreach (GrammarPart special in SpecialParts(example))
                    {
                        string label = RoleLabel(special.Role);
                        if (label.Length == 0) continue;
                        Add(items, lesson, ref seq, "special", 2, sentence, chinese,
                            $"哪个部分对应「{label}」？",
                            special.Text,
                            example.Parts
                                .Where(part => part != special)
                                .Select(part => part.Text)
                                .Concat(new[] { subject?.Text, predicate?.Text, adverb?.Text }),
                            $"{label} 在这一句里是：{special.Text}。",
                            rng);
                    }
                }
            }

            if (lesson.Contrast != null)
            {
                Add(items, lesson, ref seq, "contrast", 3, "", "",
                    "读下面两句，哪一句更自然？",
                    "B. " + lesson.Contrast.Right,
                    new[] { "A. " + lesson.Contrast.Wrong, "C. 两句都自然" },
                    lesson.Contrast.Why,
                    rng);
                Add(items, lesson, ref seq, "contrast-why", 3,
                    "A. " + lesson.Contrast.Wrong, "",
                    "A 句为什么不自然？",
                    lesson.Contrast.Why,
                    new[] { "因为单词拼写错了", "因为句子必须用过去时" },
                    lesson.Contrast.Why,
                    rng);
            }

            foreach (GrammarCheck check in lesson.Checks)
            {
                Add(items, lesson, ref seq, "check", 2, "", "",
                    check.Prompt,
                    check.Options[check.AnswerIndex],
                    check.Options.Where((_, index) => index != check.AnswerIndex),
                    check.Explain,
                    rng);
            }
        }
        return items;
    }

    private static GrammarPart? Find(GrammarExample example, string fragment) =>
        example.Parts.FirstOrDefault(part => part.Role.Contains(fragment));

    private static GrammarPart? FindPredicate(GrammarExample example) =>
        example.Parts.FirstOrDefault(part =>
            part.Role == "系动词" || part.Role == "谓语" || part.Role.StartsWith("谓语（"));

    private static IEnumerable<GrammarPart> SpecialParts(GrammarExample example)
    {
        foreach (GrammarPart part in example.Parts)
        {
            string role = part.Role;
            if (role.Contains("主语") || role == "系动词" || role == "谓语" || role.StartsWith("谓语（")
                || role == "宾语" || role.StartsWith("宾语（") || role.Contains("表语")
                || role.Contains("状语") || role == "主句" || role.Contains("宾语从句"))
                continue;
            yield return part;
        }
    }

    private static string RoleLabel(string role)
    {
        string label = role;
        int cut = label.IndexOfAny(new[] { '（', '(' });
        if (cut > 0) label = label[..cut];
        return label.Trim();
    }

    private static void Add(List<GrammarDrillItem> items, GrammarLesson lesson, ref int seq,
        string kind, int difficulty, string sentence, string chinese, string prompt,
        string answer, IEnumerable<string?> distractors, string explain, Random rng)
    {
        answer = (answer ?? "").Trim();
        if (answer.Length == 0) return;

        var choices = new List<string> { answer };
        foreach (string? candidate in distractors)
        {
            string text = (candidate ?? "").Trim();
            if (text.Length == 0) continue;
            if (choices.Any(item => string.Equals(item, text, StringComparison.OrdinalIgnoreCase))) continue;
            choices.Add(text);
            if (choices.Count == 3) break;
        }
        while (choices.Count < 3)
        {
            string filler = choices.Count == 2 ? "以上都不正确" : "以上都不是";
            if (choices.Any(item => string.Equals(item, filler, StringComparison.OrdinalIgnoreCase)))
                filler += "项";
            choices.Add(filler);
        }

        for (int i = choices.Count - 1; i > 0; i--)
        {
            int swap = rng.Next(i + 1);
            (choices[i], choices[swap]) = (choices[swap], choices[i]);
        }

        int answerIndex = choices.FindIndex(item => string.Equals(item, answer, StringComparison.Ordinal));
        if (answerIndex < 0) return;

        seq++;
        items.Add(new GrammarDrillItem
        {
            Id = $"gym-{lesson.Id}-{seq:000}",
            LessonId = lesson.Id,
            LessonNumber = lesson.Number,
            LessonTitle = lesson.Title,
            Kind = kind,
            Difficulty = difficulty,
            Sentence = sentence.Trim(),
            Chinese = chinese.Trim(),
            Prompt = prompt.Trim(),
            Options = choices,
            AnswerIndex = answerIndex,
            Explain = explain.Trim()
        });
    }

    private static string Scramble(string sentence, GrammarPart? subject, GrammarPart? predicate)
    {
        if (subject == null || predicate == null) return "";
        int subjectIndex = sentence.IndexOf(subject.Text, StringComparison.OrdinalIgnoreCase);
        int predicateIndex = sentence.IndexOf(predicate.Text, StringComparison.OrdinalIgnoreCase);
        if (subjectIndex < 0 || predicateIndex < 0 || subjectIndex >= predicateIndex) return "";
        int subjectEnd = subjectIndex + subject.Text.Length;
        int predicateEnd = predicateIndex + predicate.Text.Length;
        if (subjectEnd > predicateIndex || predicateEnd > sentence.Length) return "";

        string before = sentence[..subjectIndex];
        string between = sentence[subjectEnd..predicateIndex];
        string after = sentence[predicateEnd..];
        string swapped = (before + predicate.Text + between + subject.Text + after).Trim();
        if (swapped.Length == 0 || string.Equals(swapped, sentence, StringComparison.OrdinalIgnoreCase))
            return "";
        return char.ToUpperInvariant(swapped[0]) + swapped[1..];
    }

    private static string RemoveSpan(string sentence, string span)
    {
        int index = sentence.IndexOf(span, StringComparison.OrdinalIgnoreCase);
        if (index < 0) return "";
        string result = sentence.Remove(index, span.Length);
        result = Regex.Replace(result, "\\s+", " ").Replace(" ,", ",").Replace(" .", ".").Trim();
        return result;
    }
}
