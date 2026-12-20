using System.Text.RegularExpressions;

namespace SentenceGym;

/// <summary>
/// 英文词的屈折形态生成与还原。
/// VocabStore（挖空出题）和 SyntaxAnalyzer（句法分析）共用同一套规则，
/// 否则「出题认得的形态」和「分析认得的形态」会打架。
/// </summary>
public static class WordForms
{
    /// <summary>形态类型：base / s / ed / ing。</summary>
    public readonly record struct Inflection(string Form, string Type);

    /// <summary>常见不规则动词，只覆盖高频词表里会出现的那些。</summary>
    public static readonly Dictionary<string, Inflection[]> Irregular = new()
    {
        ["be"] = new[] { new Inflection("is", "s"), new Inflection("are", "s"), new Inflection("am", "s"), new Inflection("was", "ed"), new Inflection("were", "ed"), new Inflection("been", "ed"), new Inflection("being", "ing") },
        ["have"] = new[] { new Inflection("has", "s"), new Inflection("had", "ed"), new Inflection("having", "ing") },
        ["do"] = new[] { new Inflection("does", "s"), new Inflection("did", "ed"), new Inflection("done", "ed"), new Inflection("doing", "ing") },
        ["go"] = new[] { new Inflection("goes", "s"), new Inflection("went", "ed"), new Inflection("gone", "ed"), new Inflection("going", "ing") },
        ["say"] = new[] { new Inflection("says", "s"), new Inflection("said", "ed"), new Inflection("saying", "ing") },
        ["make"] = new[] { new Inflection("makes", "s"), new Inflection("made", "ed"), new Inflection("making", "ing") },
        ["get"] = new[] { new Inflection("gets", "s"), new Inflection("got", "ed"), new Inflection("gotten", "ed"), new Inflection("getting", "ing") },
        ["take"] = new[] { new Inflection("takes", "s"), new Inflection("took", "ed"), new Inflection("taken", "ed"), new Inflection("taking", "ing") },
        ["come"] = new[] { new Inflection("comes", "s"), new Inflection("came", "ed"), new Inflection("coming", "ing") },
        ["see"] = new[] { new Inflection("sees", "s"), new Inflection("saw", "ed"), new Inflection("seen", "ed"), new Inflection("seeing", "ing") },
        ["know"] = new[] { new Inflection("knows", "s"), new Inflection("knew", "ed"), new Inflection("known", "ed"), new Inflection("knowing", "ing") },
        ["give"] = new[] { new Inflection("gives", "s"), new Inflection("gave", "ed"), new Inflection("given", "ed"), new Inflection("giving", "ing") },
        ["find"] = new[] { new Inflection("finds", "s"), new Inflection("found", "ed"), new Inflection("finding", "ing") },
        ["think"] = new[] { new Inflection("thinks", "s"), new Inflection("thought", "ed"), new Inflection("thinking", "ing") },
        ["tell"] = new[] { new Inflection("tells", "s"), new Inflection("told", "ed"), new Inflection("telling", "ing") },
        ["feel"] = new[] { new Inflection("feels", "s"), new Inflection("felt", "ed"), new Inflection("feeling", "ing") },
        ["leave"] = new[] { new Inflection("leaves", "s"), new Inflection("left", "ed"), new Inflection("leaving", "ing") },
        ["bring"] = new[] { new Inflection("brings", "s"), new Inflection("brought", "ed"), new Inflection("bringing", "ing") },
        ["keep"] = new[] { new Inflection("keeps", "s"), new Inflection("kept", "ed"), new Inflection("keeping", "ing") },
        ["write"] = new[] { new Inflection("writes", "s"), new Inflection("wrote", "ed"), new Inflection("written", "ed"), new Inflection("writing", "ing") },
        ["speak"] = new[] { new Inflection("speaks", "s"), new Inflection("spoke", "ed"), new Inflection("spoken", "ed"), new Inflection("speaking", "ing") },
        ["run"] = new[] { new Inflection("runs", "s"), new Inflection("ran", "ed"), new Inflection("running", "ing") },
        ["pay"] = new[] { new Inflection("pays", "s"), new Inflection("paid", "ed"), new Inflection("paying", "ing") },
        ["meet"] = new[] { new Inflection("meets", "s"), new Inflection("met", "ed"), new Inflection("meeting", "ing") },
        ["buy"] = new[] { new Inflection("buys", "s"), new Inflection("bought", "ed"), new Inflection("buying", "ing") },
        ["sell"] = new[] { new Inflection("sells", "s"), new Inflection("sold", "ed"), new Inflection("selling", "ing") },
        ["send"] = new[] { new Inflection("sends", "s"), new Inflection("sent", "ed"), new Inflection("sending", "ing") },
        ["build"] = new[] { new Inflection("builds", "s"), new Inflection("built", "ed"), new Inflection("building", "ing") },
        ["lose"] = new[] { new Inflection("loses", "s"), new Inflection("lost", "ed"), new Inflection("losing", "ing") },
        ["eat"] = new[] { new Inflection("eats", "s"), new Inflection("ate", "ed"), new Inflection("eaten", "ed"), new Inflection("eating", "ing") },
        ["drink"] = new[] { new Inflection("drinks", "s"), new Inflection("drank", "ed"), new Inflection("drunk", "ed"), new Inflection("drinking", "ing") },
        ["sit"] = new[] { new Inflection("sits", "s"), new Inflection("sat", "ed"), new Inflection("sitting", "ing") },
        ["stand"] = new[] { new Inflection("stands", "s"), new Inflection("stood", "ed"), new Inflection("standing", "ing") },
        ["understand"] = new[] { new Inflection("understands", "s"), new Inflection("understood", "ed"), new Inflection("understanding", "ing") },
        ["begin"] = new[] { new Inflection("begins", "s"), new Inflection("began", "ed"), new Inflection("begun", "ed"), new Inflection("beginning", "ing") },
        ["break"] = new[] { new Inflection("breaks", "s"), new Inflection("broke", "ed"), new Inflection("broken", "ed"), new Inflection("breaking", "ing") },
        ["choose"] = new[] { new Inflection("chooses", "s"), new Inflection("chose", "ed"), new Inflection("chosen", "ed"), new Inflection("choosing", "ing") },
        ["forget"] = new[] { new Inflection("forgets", "s"), new Inflection("forgot", "ed"), new Inflection("forgotten", "ed"), new Inflection("forgetting", "ing") },
        ["teach"] = new[] { new Inflection("teaches", "s"), new Inflection("taught", "ed"), new Inflection("teaching", "ing") },
        ["catch"] = new[] { new Inflection("catches", "s"), new Inflection("caught", "ed"), new Inflection("catching", "ing") },
        ["spend"] = new[] { new Inflection("spends", "s"), new Inflection("spent", "ed"), new Inflection("spending", "ing") },
        ["grow"] = new[] { new Inflection("grows", "s"), new Inflection("grew", "ed"), new Inflection("grown", "ed"), new Inflection("growing", "ing") },
        ["drive"] = new[] { new Inflection("drives", "s"), new Inflection("drove", "ed"), new Inflection("driven", "ed"), new Inflection("driving", "ing") },
        ["wear"] = new[] { new Inflection("wears", "s"), new Inflection("wore", "ed"), new Inflection("worn", "ed"), new Inflection("wearing", "ing") },
        ["win"] = new[] { new Inflection("wins", "s"), new Inflection("won", "ed"), new Inflection("winning", "ing") },
        ["fall"] = new[] { new Inflection("falls", "s"), new Inflection("fell", "ed"), new Inflection("fallen", "ed"), new Inflection("falling", "ing") },
        ["hold"] = new[] { new Inflection("holds", "s"), new Inflection("held", "ed"), new Inflection("holding", "ing") },
        ["hear"] = new[] { new Inflection("hears", "s"), new Inflection("heard", "ed"), new Inflection("hearing", "ing") },
        ["mean"] = new[] { new Inflection("means", "s"), new Inflection("meant", "ed"), new Inflection("meaning", "ing") },
        ["become"] = new[] { new Inflection("becomes", "s"), new Inflection("became", "ed"), new Inflection("becoming", "ing") },
        ["shut"] = new[] { new Inflection("shuts", "s"), new Inflection("shutting", "ing") },
        ["throw"] = new[] { new Inflection("throws", "s"), new Inflection("threw", "ed"), new Inflection("thrown", "ed"), new Inflection("throwing", "ing") },
        ["draw"] = new[] { new Inflection("draws", "s"), new Inflection("drew", "ed"), new Inflection("drawn", "ed"), new Inflection("drawing", "ing") },
        ["fly"] = new[] { new Inflection("flies", "s"), new Inflection("flew", "ed"), new Inflection("flown", "ed"), new Inflection("flying", "ing") },
        ["lie"] = new[] { new Inflection("lies", "s"), new Inflection("lay", "ed"), new Inflection("lain", "ed"), new Inflection("lying", "ing") },
        ["ride"] = new[] { new Inflection("rides", "s"), new Inflection("rode", "ed"), new Inflection("ridden", "ed"), new Inflection("riding", "ing") },
        ["rise"] = new[] { new Inflection("rises", "s"), new Inflection("rose", "ed"), new Inflection("risen", "ed"), new Inflection("rising", "ing") },
        ["shake"] = new[] { new Inflection("shakes", "s"), new Inflection("shook", "ed"), new Inflection("shaken", "ed"), new Inflection("shaking", "ing") },
        ["steal"] = new[] { new Inflection("steals", "s"), new Inflection("stole", "ed"), new Inflection("stolen", "ed"), new Inflection("stealing", "ing") },
        ["strike"] = new[] { new Inflection("strikes", "s"), new Inflection("struck", "ed"), new Inflection("striking", "ing") },
        ["swim"] = new[] { new Inflection("swims", "s"), new Inflection("swam", "ed"), new Inflection("swum", "ed"), new Inflection("swimming", "ing") },
        ["wake"] = new[] { new Inflection("wakes", "s"), new Inflection("woke", "ed"), new Inflection("woken", "ed"), new Inflection("waking", "ing") },
        ["blow"] = new[] { new Inflection("blows", "s"), new Inflection("blew", "ed"), new Inflection("blown", "ed"), new Inflection("blowing", "ing") },
        ["shoot"] = new[] { new Inflection("shoots", "s"), new Inflection("shot", "ed"), new Inflection("shooting", "ing") },
        ["swing"] = new[] { new Inflection("swings", "s"), new Inflection("swung", "ed"), new Inflection("swinging", "ing") },
        ["fight"] = new[] { new Inflection("fights", "s"), new Inflection("fought", "ed"), new Inflection("fighting", "ing") },
        ["hide"] = new[] { new Inflection("hides", "s"), new Inflection("hid", "ed"), new Inflection("hidden", "ed"), new Inflection("hiding", "ing") },
        ["ring"] = new[] { new Inflection("rings", "s"), new Inflection("rang", "ed"), new Inflection("rung", "ed"), new Inflection("ringing", "ing") },
        ["dig"] = new[] { new Inflection("digs", "s"), new Inflection("dug", "ed"), new Inflection("digging", "ing") }
    };

    /// <summary>规则屈折形态。真实语料几乎都是 works / happened / studying 这类形态。</summary>
    public static IEnumerable<Inflection> Inflections(string word)
    {
        string w = (word ?? "").ToLowerInvariant();
        if (w.Length < 2) yield break;

        char last = w[^1];
        bool endsWithConsonantY = w.EndsWith('y') && "aeiou".IndexOf(w[^2]) < 0;

        yield return new Inflection(endsWithConsonantY ? w[..^1] + "ies" : w + "s", "s");
        if (last is 's' or 'x' or 'z' or 'o' || w.EndsWith("ch") || w.EndsWith("sh"))
            yield return new Inflection(w + "es", "s");

        yield return new Inflection(w.EndsWith('e') ? w + "d" : w + "ed", "ed");
        if (endsWithConsonantY) yield return new Inflection(w[..^1] + "ied", "ed");
        yield return new Inflection(w + last + "ed", "ed");

        if (w.EndsWith("ie")) yield return new Inflection(w[..^2] + "ying", "ing");
        else if (last == 'e' && w.Length > 2) yield return new Inflection(w[..^1] + "ing", "ing");
        yield return new Inflection(w + "ing", "ing");
        yield return new Inflection(w + last + "ing", "ing");
    }

    /// <summary>某个词条的全部可能形态（原形 + 不规则 + 规则）。</summary>
    public static IEnumerable<string> Candidates(string word)
    {
        string w = (word ?? "").ToLowerInvariant();
        if (w.Length == 0) yield break;
        yield return w;
        if (Irregular.TryGetValue(w, out Inflection[]? irregular))
            foreach (Inflection item in irregular) yield return item.Form;
        foreach (Inflection item in Inflections(w))
            if (!string.Equals(item.Form, w, StringComparison.Ordinal)) yield return item.Form;
    }

    /// <summary>给 baseWord 套上指定形态；不规则词或可疑结果返回 null。</summary>
    public static string? Apply(string baseWord, string formType)
    {
        if (formType == "base") return baseWord;
        if (Irregular.ContainsKey(baseWord.ToLowerInvariant())) return null;
        var matches = Inflections(baseWord).Where(pair => pair.Type == formType).ToList();
        if (matches.Count == 0) return null;
        string form = matches[0].Form;
        if (string.Equals(form, baseWord, StringComparison.OrdinalIgnoreCase)) return null;
        return form;
    }

    /// <summary>在一句话里找出该词（原形或任一形态）第一次出现的位置。</summary>
    public static Match? FindIn(string sentence, string word)
    {
        Match? best = null;
        foreach (string form in Candidates(word))
        {
            if (form.Length < 2) continue;
            Match match = Regex.Match(sentence, $@"\b{Regex.Escape(form)}\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!match.Success) continue;
            if (best != null && match.Index >= best.Index) continue;
            best = match;
        }
        return best;
    }

    /// <summary>把 token 还原成词典里可能存在的原形候选（含自身，按可信度排序）。</summary>
    public static List<string> Lemmas(string token)
    {
        string w = (token ?? "").ToLowerInvariant();
        var result = new List<string> { w };
        if (w.Length < 3) return result;

        // -ies -> y
        if (w.EndsWith("ies")) result.Add(w[..^3] + "y");
        if (w.EndsWith("es")) result.Add(w[..^2]);
        if (w.EndsWith("s") && !w.EndsWith("ss")) result.Add(w[..^1]);
        // -ied -> y
        if (w.EndsWith("ied")) result.Add(w[..^3] + "y");
        if (w.EndsWith("ed"))
        {
            result.Add(w[..^2]);
            result.Add(w[..^1]);          // liked -> like
            if (w.Length > 4 && w[^3] == w[^4]) result.Add(w[..^3]); // stopped -> stop
        }
        if (w.EndsWith("ing"))
        {
            result.Add(w[..^3]);
            result.Add(w[..^3] + "e");    // making -> make
            if (w.Length > 5 && w[^4] == w[^5]) result.Add(w[..^4]); // running -> run
        }
        // 反向表：不规则动词的变形 -> 原形
        foreach ((string lemma, Inflection[] forms) in Irregular)
            if (forms.Any(f => string.Equals(f.Form, w, StringComparison.Ordinal)))
                result.Insert(0, lemma);

        return result.Where(s => s.Length > 0).Distinct().ToList();
    }
}
