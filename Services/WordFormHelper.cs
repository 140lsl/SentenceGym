using System;
using System.Collections.Generic;
using System.Linq;

namespace SentenceGym;

/// <summary>
/// 词形展示的统一入口：学习页、词表详情都从这里取复数、三单、过去式、
/// 现在分词、比较级等，保证同一个词在不同页面看到的形态一致。
/// </summary>
public static class WordFormHelper
{
    private static readonly Dictionary<string, string> IrregularPlurals = new(StringComparer.OrdinalIgnoreCase)
    {
        ["child"] = "children",
        ["person"] = "people",
        ["man"] = "men",
        ["woman"] = "women",
        ["foot"] = "feet",
        ["tooth"] = "teeth",
        ["mouse"] = "mice",
        ["goose"] = "geese",
        ["sheep"] = "sheep",
        ["deer"] = "deer",
        ["fish"] = "fish"
    };

    private static readonly Dictionary<string, (string Comparative, string Superlative)> IrregularComparatives =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["good"] = ("better", "best"),
            ["bad"] = ("worse", "worst"),
            ["far"] = ("farther", "farthest"),
            ["many"] = ("more", "most"),
            ["much"] = ("more", "most"),
            ["little"] = ("less", "least")
        };

    private static readonly HashSet<string> PastParticiples = new(StringComparer.OrdinalIgnoreCase)
    {
        "been", "done", "gone", "seen", "eaten", "taken", "given", "written", "spoken",
        "broken", "chosen", "forgotten", "driven", "worn", "thrown", "drawn", "flown",
        "known", "grown", "shown", "ridden", "risen", "shaken", "stolen", "woken",
        "beaten", "bitten", "hidden", "begun", "sung", "swum"
    };

    public static List<(string Label, string Form)> Collect(string raw, string pos)
    {
        string word = (raw ?? "").Trim().ToLowerInvariant();
        var result = new List<(string Label, string Form)>();
        if (word.Length < 2 || word.Contains(' ') || word.Contains('-')) return result;

        // 一个已经变形的词（was / went / been）：先给原形，再把同族变形摊开。
        foreach ((string lemma, WordForms.Inflection[] set) in WordForms.Irregular)
        {
            if (!set.Any(f => string.Equals(f.Form, word, StringComparison.Ordinal))) continue;
            result.Add(("原形", lemma));
            foreach (WordForms.Inflection item in set)
                if (!string.Equals(item.Form, word, StringComparison.Ordinal))
                    result.Add((LabelFor(item, lemma), item.Form));
            return Distinct(result);
        }

        // 不规则动词原形：整族列出来。
        if (WordForms.Irregular.TryGetValue(word, out WordForms.Inflection[]? irregular))
        {
            foreach (WordForms.Inflection item in irregular)
                result.Add((LabelFor(item, word), item.Form));
            return Distinct(result);
        }

        bool noun = HasPart(pos, "名词", "noun", "n.");
        bool verb = HasPart(pos, "动词", "verb", "v.", "aux");
        bool adjective = HasPart(pos, "形容词", "adj");

        if (noun)
            result.Add(("复数", Plural(word)));

        if (verb)
        {
            result.Add(("三单", ThirdPerson(word)));
            result.Add(("过去式", Past(word)));
            result.Add(("现在分词", Ing(word)));
        }

        if (adjective)
            result.AddRange(Comparatives(word));

        return Distinct(result);
    }

    /// <summary>
    /// 词形区为空时给一句人话解释，避免看起来像数据漏了。
    /// 词表里绝大多数空词形不是缺数据，而是副词/介词/代词/连词这类词本来就不变位。
    /// </summary>
    public static string NoFormReason(string pos)
    {
        string text = (pos ?? "").Trim();
        if (text.Length == 0) return "词典没有标注词性，暂不推断词形；可先按例句记用法。";
        if (text.Contains("副词") || text.Contains("adv", StringComparison.OrdinalIgnoreCase))
            return $"词典标为副词（{text}）；副词通常没有复数、时态或比较级变化。";
        if (text.Contains("介词") || text.Contains("prep", StringComparison.OrdinalIgnoreCase))
            return $"词典标为介词（{text}）；介词没有复数或时态变化。";
        if (text.Contains("代词") || text.Contains("pron", StringComparison.OrdinalIgnoreCase))
            return $"词典标为代词（{text}）；代词按格变化（I / me / my），不套动词词形。";
        if (text.Contains("连词") || text.Contains("conj", StringComparison.OrdinalIgnoreCase))
            return $"词典标为连词（{text}）；连词没有屈折变化。";
        if (text.Contains("冠词") || text.Contains("art", StringComparison.OrdinalIgnoreCase))
            return $"词典标为冠词（{text}）；冠词没有屈折变化。";
        if (text.Contains("数词") || text.Contains("num", StringComparison.OrdinalIgnoreCase))
            return $"词典标为数词（{text}）；数词没有复数或时态变化。";
        if (text.Contains("限定词") || text.Contains("det", StringComparison.OrdinalIgnoreCase))
            return $"词典标为限定词（{text}）；限定词没有屈折变化。";
        if (text.Contains("情态", StringComparison.Ordinal) || text.Contains("modal", StringComparison.OrdinalIgnoreCase))
            return $"词典标为情态动词（{text}）；情态动词不按人称变位（can → could 属特殊过去式）。";
        return $"词典只标了「{text}」，没有可展开的规则词形；先按例句记搭配。";
    }

    private static bool HasPart(string pos, params string[] keys)
    {
        string text = (pos ?? "").Trim().ToLowerInvariant();
        if (text.Length == 0) return false;
        return keys.Any(key => text.Contains(key, StringComparison.Ordinal)
                               || (key.EndsWith('.') && text.StartsWith(key, StringComparison.Ordinal)));
    }

    private static List<(string Label, string Form)> Distinct(List<(string Label, string Form)> items)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<(string Label, string Form)>();
        foreach ((string label, string form) in items)
        {
            if (string.IsNullOrWhiteSpace(form)) continue;
            if (!seen.Add(label + "\u0000" + form)) continue;
            result.Add((label, form));
        }
        return result;
    }

    private static string FormLabel(string type) => type switch
    {
        "s" => "三单",
        "ed" => "过去式/过去分词",
        "ing" => "现在分词",
        _ => type
    };

    private static string LabelFor(WordForms.Inflection item, string lemma)
    {
        if (lemma.Equals("be", StringComparison.OrdinalIgnoreCase))
        {
            return item.Form switch
            {
                "am" => "第一人称单数",
                "is" => "第三人称单数",
                "are" => "第二人称/复数",
                "was" => "过去式（单数）",
                "were" => "过去式（复数）",
                "been" => "过去分词",
                "being" => "现在分词",
                _ => FormLabel(item.Type)
            };
        }
        if (item.Type == "ed" && (PastParticiples.Contains(item.Form) || item.Form.EndsWith("en")))
            return "过去分词";
        return FormLabel(item.Type);
    }

    private static string ThirdPerson(string word)
    {
        char last = word[^1];
        if (word.EndsWith('y') && "aeiou".IndexOf(word[^2]) < 0)
            return word[..^1] + "ies";
        if (last is 's' or 'x' or 'z' or 'o' || word.EndsWith("ch") || word.EndsWith("sh"))
            return word + "es";
        return word + "s";
    }

    private static string Past(string word)
    {
        if (word.EndsWith('y') && "aeiou".IndexOf(word[^2]) < 0)
            return word[..^1] + "ied";
        if (word.EndsWith('e'))
            return word + "d";
        if (ShouldDoubleFinal(word))
            return word + word[^1] + "ed";
        return word + "ed";
    }

    private static string Ing(string word)
    {
        if (word.EndsWith("ie"))
            return word[..^2] + "ying";
        if (word.EndsWith('e') && word.Length > 2 && !word.EndsWith("ee"))
            return word[..^1] + "ing";
        if (ShouldDoubleFinal(word))
            return word + word[^1] + "ing";
        return word + "ing";
    }

    private static readonly HashSet<string> StressFinal = new(StringComparer.OrdinalIgnoreCase)
    {
        "admit", "commit", "prefer", "refer", "occur", "permit", "regret", "control",
        "begin", "forget", "upset", "equip", "omit", "patrol", "compel", "expel",
        "rebel", "transfer", "submit", "confer", "infer", "deter", "abet", "allot"
    };

    private static bool ShouldDoubleFinal(string word)
    {
        if (word.Length < 3) return false;
        char last = word[^1];
        if ("aeiouwy".IndexOf(last) >= 0) return false;
        if ("aeiou".IndexOf(word[^2]) < 0) return false;
        if ("aeiou".IndexOf(word[^3]) >= 0) return false;

        // 单音节 CVC 才双写（stop / plan）；多音节词只认重音落在末音节的常见词。
        int groups = 0;
        bool inVowel = false;
        foreach (char c in word)
        {
            bool vowel = "aeiou".IndexOf(c) >= 0;
            if (vowel && !inVowel) groups++;
            inVowel = vowel;
        }
        return groups == 1 || StressFinal.Contains(word);
    }

    private static string Plural(string word)
    {
        if (IrregularPlurals.TryGetValue(word, out string? irregular)) return irregular;
        if (word.EndsWith('y') && "aeiou".IndexOf(word[^2]) < 0) return word[..^1] + "ies";
        if (word.EndsWith('s') || word.EndsWith('x') || word.EndsWith('z')
            || word.EndsWith("ch") || word.EndsWith("sh")) return word + "es";
        return word + "s";
    }

    private static List<(string Label, string Form)> Comparatives(string word)
    {
        var list = new List<(string, string)>();
        if (IrregularComparatives.TryGetValue(word, out var irregular))
        {
            list.Add(("比较级", irregular.Comparative));
            list.Add(("最高级", irregular.Superlative));
            return list;
        }

        string[] bad = { "ful", "ous", "ive", "ant", "ent", "ing", "ed", "al", "able", "en", "ish", "less", "like" };
        if (bad.Any(word.EndsWith))
        {
            list.Add(("比较级", "more " + word));
            list.Add(("最高级", "most " + word));
            return list;
        }

        bool consonantY = word.EndsWith('y') && "aeiou".IndexOf(word[^2]) < 0;
        bool cvc = word.Length >= 3
                   && "aeiou".IndexOf(word[^1]) < 0
                   && "aeiou".IndexOf(word[^2]) >= 0
                   && "aeiou".IndexOf(word[^3]) < 0
                   && word[^1] is not ('w' or 'y');

        if (consonantY)
        {
            list.Add(("比较级", word[..^1] + "ier"));
            list.Add(("最高级", word[..^1] + "iest"));
        }
        else if (word.EndsWith('e'))
        {
            list.Add(("比较级", word + "r"));
            list.Add(("最高级", word + "st"));
        }
        else if (cvc)
        {
            list.Add(("比较级", word + word[^1] + "er"));
            list.Add(("最高级", word + word[^1] + "est"));
        }
        else
        {
            list.Add(("比较级", word + "er"));
            list.Add(("最高级", word + "est"));
        }
        return list;
    }
}
