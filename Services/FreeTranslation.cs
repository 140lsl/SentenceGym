using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SentenceGym.Services;

/// <summary>
/// 自由中译英的宽松判分。
/// 严格逐字相等会把「意思全对但换了说法」判错——这不是翻译能力问题，是判分器太笨。
/// 这里只做一件可控的事：比关键词骨架（去掉虚词、抹平词形），骨架到位就算过。
/// 不接模型、不联网，规则透明，答错时能说清差在哪。
/// </summary>
public static class FreeTranslation
{
    /// <summary>虚词表：这些词对“意思对不对”贡献极小，缺一个不该判错。</summary>
    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "an", "the", "to", "of", "in", "on", "at", "for", "with", "and", "or", "but",
        "is", "am", "are", "was", "were", "be", "been", "being", "do", "does", "did",
        "i", "you", "he", "she", "it", "we", "they", "me", "him", "her", "us", "them",
        "my", "your", "his", "its", "our", "their", "this", "that", "these", "those",
        "there", "here", "as", "by", "from", "up", "down", "out", "so", "if", "then",
        "very", "just", "also", "too", "not", "no", "yes", "please", "ok", "okay"
    };

    /// <summary>把句子拆成可比较的词：小写、去标点、抹平常见词形。</summary>
    public static List<string> Tokens(string text)
    {
        var tokens = new List<string>();
        if (string.IsNullOrWhiteSpace(text)) return tokens;

        var buffer = new StringBuilder();
        foreach (char c in text.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c) || c == '\'')
            {
                buffer.Append(c);
            }
            else if (buffer.Length > 0)
            {
                tokens.Add(buffer.ToString());
                buffer.Clear();
            }
        }
        if (buffer.Length > 0) tokens.Add(buffer.ToString());

        return tokens
            .Select(Stem)
            .Where(token => token.Length > 0)
            .ToList();
    }

    /// <summary>极轻的词形归一：只处理规则复数/过去式/进行时，过度裁剪会把不同词并成一个。</summary>
    private static string Stem(string token)
    {
        if (token.Length <= 4) return token;
        if (token.EndsWith("ies", StringComparison.Ordinal)) return token[..^3] + "y";
        if (token.EndsWith("ing", StringComparison.Ordinal) && token.Length > 6) return token[..^3];
        if (token.EndsWith("ed", StringComparison.Ordinal) && token.Length > 5) return token[..^2];
        if (token.EndsWith("es", StringComparison.Ordinal) && token.Length > 5) return token[..^2];
        if (token.EndsWith("s", StringComparison.Ordinal) && !token.EndsWith("ss", StringComparison.Ordinal))
            return token[..^1];
        return token;
    }

    private static List<string> ContentWords(string text)
    {
        List<string> all = Tokens(text);
        List<string> content = all.Where(token => !StopWords.Contains(token)).ToList();
        return content.Count > 0 ? content : all;
    }

    /// <summary>实词覆盖率：原句实词有多少被答出来了（按多重集算，重复词不白送）。</summary>
    public static double Coverage(string expected, string actual) =>
        CoverageOf(ContentWords(expected), ContentWords(actual));

    private static double CoverageOf(List<string> want, List<string> got)
    {
        if (want.Count == 0) return 1;

        var pool = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (string token in got)
            pool[token] = pool.TryGetValue(token, out int n) ? n + 1 : 1;

        int hit = 0;
        foreach (string token in want)
        {
            if (pool.TryGetValue(token, out int n) && n > 0)
            {
                pool[token] = n - 1;
                hit++;
            }
        }
        return hit * 1.0 / want.Count;
    }

    /// <summary>二元组相似度：覆盖率高但语序乱时兜底，避免“词都对、句子没说通”被判过。</summary>
    private static double BigramScore(string expected, string actual)
    {
        List<string> want = Tokens(expected);
        List<string> got = Tokens(actual);
        if (want.Count < 2 || got.Count < 2)
            return string.Equals(string.Concat(want), string.Concat(got), StringComparison.OrdinalIgnoreCase) ? 1 : 0;

        static HashSet<string> Bigrams(List<string> tokens)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < tokens.Count - 1; i++) set.Add(tokens[i] + " " + tokens[i + 1]);
            return set;
        }

        HashSet<string> a = Bigrams(want);
        HashSet<string> b = Bigrams(got);
        int overlap = a.Count(item => b.Contains(item));
        return overlap * 1.0 / Math.Max(a.Count, b.Count);
    }

    /// <summary>
    /// 判定：骨架 70% 到位即过；60% 到位且语序大体对也过。
    /// 短句额外要求全词覆盖——「请进 → come」这种只答一个词不算过。
    /// </summary>
    public static bool IsAcceptable(string expected, string actual, out double coverage, out double bigram)
    {
        List<string> expectedTokens = Tokens(expected);
        List<string> actualTokens = Tokens(actual);
        coverage = CoverageOf(ContentWords(expected), ContentWords(actual));
        bigram = BigramScore(expected, actual);
        if (string.IsNullOrWhiteSpace(actual)) return false;

        if (expectedTokens.Count <= 5 && CoverageOf(expectedTokens, actualTokens) < 0.6) return false;

        if (coverage >= 0.999) return true;
        return coverage >= 0.70 || (coverage >= 0.60 && bigram >= 0.50);
    }

    /// <summary>答错时的一句话诊断，直接告诉人差在哪，而不是只说“不对”。</summary>
    public static string Diagnose(string expected, string actual, double coverage)
    {
        List<string> want = ContentWords(expected);
        List<string> got = ContentWords(actual);
        var missing = want.Where(token => !got.Contains(token, StringComparer.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(3)
            .ToList();

        if (coverage >= 0.60) return "意思差不多，但关键词没对齐，先照原句改一遍";
        if (missing.Count > 0) return $"还差关键意思：{string.Join(" / ", missing)}";
        return "骨架还不对，看一眼原句再重写";
    }

    /// <summary>给 UI 用的短标签：让“差一点”和“完全跑偏”看起来不一样。</summary>
    public static string ScoreLabel(double coverage) => coverage >= 0.85 ? "很接近"
        : coverage >= 0.6 ? "差一点"
        : coverage >= 0.3 ? "抓住一半"
        : "还没对上";
}
