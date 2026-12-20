using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using SentenceGym.Services;

namespace SentenceGym;

/// <summary>
/// 本地句子成分分析：分词 → 词典匹配 → 词性消歧 → 槽位切分 → 结构匹配 → 角色分配。
/// 完全离线，规则与词典都外置为 JSON，未匹配/歧义/缺成分的部分会单独列出来，
/// 方便按提示补充数据。
/// </summary>
public static class SyntaxAnalyzer
{
    // ------------------------------------------------------------ 状态

    private sealed class GrammarState
    {
        public required GrammarRules Rules { get; init; }
        public required Dictionary<string, FunctionWord> Functions { get; init; }
        public required Dictionary<string, List<UserLexiconEntry>> UserLexicon { get; init; }
        public required Dictionary<string, List<CoreWord>> CoreIndex { get; init; }
        /// <summary>四级词性表：核心词表未命中时的兜底，只有词性没有释义。</summary>
        public required Dictionary<string, List<string>> ExtraPos { get; init; }
        public required Dictionary<string, TaggingRule> TaggingIndex { get; init; }
        public required List<string> Sources { get; init; }
    }

    private static GrammarState _state = BuildState();

    /// <summary>重新加载规则与词典（导入新文件后调用）。</summary>
    public static void Reload() => _state = BuildState();

    public static IReadOnlyList<string> LoadedSources => _state.Sources;
    public static string RuleSetName => _state.Rules.Name;
    public static int FunctionWordCount => _state.Functions.Count;
    public static int UserWordCount => _state.UserLexicon.Count;
    public static int PatternCount => _state.Rules.Patterns.Count;

    /// <summary>新闻阅读页查词卡用：只查本地词典，查不到就如实返回未收录。</summary>
    public static WordLookupResult LookupWord(string raw)
    {
        string word = (raw ?? "").Trim().Trim(' ', '.', ',', '!', '?', ';', ':', '"', '\'', '(', ')', '…', '—', '。', '，', '！', '？');
        if (word.Length == 0)
            return new WordLookupResult { Word = "", Lemma = "", Source = "空词", Found = false };

        LookupResult lookup = Lookup(new Seed { Text = word, Lower = word.ToLowerInvariant().Replace('’', '\'') });
        return new WordLookupResult
        {
            Word = word,
            Lemma = lookup.Lemma,
            Pos = lookup.Pos,
            Phonetic = lookup.Phonetic,
            Meaning = lookup.Meaning,
            Source = lookup.Source,
            Found = lookup.Found
        };
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private static string GrammarDirectory =>
        Path.Combine(AppContext.BaseDirectory, "Resources", "grammar");

    /// <summary>用户导入的词典/规则跟随数据根目录，便携模式下不污染系统目录。</summary>
    public static string UserGrammarDirectory
    {
        get
        {
            string dir = AppPaths.Combine("Grammar");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    private static GrammarState BuildState()
    {
        var rules = new GrammarRules { Name = "内置规则", Note = "" };
        var sources = new List<string>();

        string builtIn = Path.Combine(GrammarDirectory, "rules.json");
        if (File.Exists(builtIn))
        {
            try
            {
                GrammarRules? loaded = JsonSerializer.Deserialize<GrammarRules>(File.ReadAllText(builtIn), JsonOptions);
                if (loaded != null)
                {
                    rules = loaded;
                    sources.Add($"内置规则：{loaded.Name}（{loaded.FunctionWords.Count} 功能词 / {loaded.Tagging.Count} 标注规则 / {loaded.Patterns.Count} 句型）");
                }
            }
            catch (Exception ex)
            {
                sources.Add("内置规则解析失败：" + ex.Message);
            }
        }

        // 用户规则：同 id 覆盖内置，其余追加
        var userRulesPath = Path.Combine(UserGrammarDirectory, "user_rules.json");
        if (File.Exists(userRulesPath))
        {
            try
            {
                GrammarRules? extra = JsonSerializer.Deserialize<GrammarRules>(File.ReadAllText(userRulesPath), JsonOptions);
                if (extra != null)
                {
                    rules.FunctionWords.AddRange(extra.FunctionWords);
                    rules.Tagging.AddRange(extra.Tagging);
                    foreach (PatternRule pattern in extra.Patterns)
                    {
                        int idx = rules.Patterns.FindIndex(p => p.Id == pattern.Id);
                        if (idx >= 0) rules.Patterns[idx] = pattern;
                        else rules.Patterns.Add(pattern);
                    }
                    sources.Add($"用户规则：+{extra.FunctionWords.Count} 词 / +{extra.Tagging.Count} 规则 / +{extra.Patterns.Count} 句型");
                }
            }
            catch (Exception ex)
            {
                sources.Add("用户规则解析失败：" + ex.Message);
            }
        }

        var functions = new Dictionary<string, FunctionWord>(StringComparer.OrdinalIgnoreCase);
        foreach (FunctionWord word in rules.FunctionWords)
            if (!string.IsNullOrWhiteSpace(word.Word)) functions[word.Word.ToLowerInvariant()] = word;

        // 用户词典
        var userLexicon = new Dictionary<string, List<UserLexiconEntry>>(StringComparer.OrdinalIgnoreCase);
        foreach (string file in Directory.GetFiles(UserGrammarDirectory, "user_lexicon*.json"))
        {
            try
            {
                UserLexiconFile? payload = JsonSerializer.Deserialize<UserLexiconFile>(File.ReadAllText(file), JsonOptions);
                if (payload == null) continue;
                foreach (UserLexiconEntry entry in payload.Words)
                {
                    string key = entry.Word.ToLowerInvariant();
                    if (!userLexicon.TryGetValue(key, out List<UserLexiconEntry>? list))
                        userLexicon[key] = list = new List<UserLexiconEntry>();
                    list.Add(entry);
                }
                sources.Add($"用户词典：{Path.GetFileName(file)}（{payload.Words.Count} 词）");
            }
            catch (Exception ex)
            {
                sources.Add($"{Path.GetFileName(file)} 解析失败：{ex.Message}");
            }
        }

        // 核心词表（1047 词条，自带音标与释义）
        var coreIndex = new Dictionary<string, List<CoreWord>>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (WordBandFile band in VocabStore.AllBands)
            {
                foreach (CoreWord word in band.Words)
                {
                    string key = word.Word.ToLowerInvariant();
                    if (!coreIndex.TryGetValue(key, out List<CoreWord>? list))
                        coreIndex[key] = list = new List<CoreWord>();
                    list.Add(word);
                }
            }
            sources.Add($"核心词表：{coreIndex.Count} 词（来自高频词模块）");
        }
        catch
        {
            sources.Add("核心词表加载失败，仅使用功能词表");
        }

        var taggingIndex = new Dictionary<string, TaggingRule>();
        foreach (TaggingRule rule in rules.Tagging) taggingIndex[rule.Id] = rule;

        return new GrammarState
        {
            Rules = rules,
            Functions = functions,
            UserLexicon = userLexicon,
            CoreIndex = coreIndex,
            ExtraPos = LoadSyntaxLexicon(sources),
            TaggingIndex = taggingIndex,
            Sources = sources
        };
    }

    /// <summary>
    /// 四级词性表（Resources/grammar/syntax_lexicon.json）。
    /// 高频词表只有 1052 词，剩下的词进了句子只能按后缀瞎猜——late / broken 这类
    /// 一猜就错，成分跟着错。用 3739 词的词性兜住这一层。
    /// </summary>
    private static Dictionary<string, List<string>> LoadSyntaxLexicon(List<string> sources)
    {
        var index = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        string path = Path.Combine(GrammarDirectory, "syntax_lexicon.json");
        if (!File.Exists(path)) return index;
        try
        {
            SyntaxLexiconFile? payload = JsonSerializer.Deserialize<SyntaxLexiconFile>(File.ReadAllText(path), JsonOptions);
            if (payload == null) return index;
            foreach ((string word, List<string> pos) in payload.Words)
            {
                if (string.IsNullOrWhiteSpace(word) || pos.Count == 0) continue;
                index[word.ToLowerInvariant()] = pos;
            }
            sources.Add($"四级词性表：{index.Count} 词");
        }
        catch (Exception ex)
        {
            sources.Add("四级词性表解析失败：" + ex.Message);
        }
        return index;
    }

    // ------------------------------------------------------------ 分词

    private static readonly Regex TokenRegex = new(
        @"[A-Za-z]+(?:['’][A-Za-z]+)?|\d+(?:[.,]\d+)*|[^\sA-Za-z\d]", RegexOptions.Compiled);

    private sealed class Seed
    {
        public required string Text { get; init; }
        public required string Lower { get; init; }
        /// <summary>缩写拆出来的部分直接给定词性，不再查词典。</summary>
        public string ForcedPos { get; init; } = "";
        public string ForcedMeaning { get; init; } = "";
    }

    private static List<Seed> Tokenize(string sentence)
    {
        var seeds = new List<Seed>();
        foreach (Match match in TokenRegex.Matches(sentence))
        {
            string raw = match.Value;
            string lower = raw.ToLowerInvariant().Replace('’', '\'');

            if (!lower.Contains('\''))
            {
                seeds.Add(new Seed { Text = raw, Lower = lower });
                continue;
            }

            // Let's = let us，不是 let is。拆错的话整句会被当成一个巨大的状语。
            if (lower == "let's")
            {
                seeds.Add(new Seed { Text = "Let", Lower = "let" });
                seeds.Add(new Seed { Text = "us", Lower = "us", ForcedPos = "PRON", ForcedMeaning = "我们（缩写）" });
                continue;
            }

            // 缩写拆分：don't → do + n't，I'm → I + 'm，we're → we + 're
            if (lower.EndsWith("n't"))
            {
                string stem = lower[..^3];
                stem = stem switch
                {
                    "ca" => "can",
                    "wo" => "will",
                    "sha" => "shall",
                    _ => stem
                };
                if (stem.Length > 0) seeds.Add(new Seed { Text = stem, Lower = stem });
                seeds.Add(new Seed { Text = "n't", Lower = "not", ForcedPos = "ADV", ForcedMeaning = "不（缩写）" });
                continue;
            }

            string[] suffixes = { "'s", "'re", "'ve", "'ll", "'d", "'m" };
            string? matched = suffixes.FirstOrDefault(s => lower.EndsWith(s));
            if (matched != null)
            {
                string stem = lower[..^matched.Length];
                if (stem.Length > 0) seeds.Add(new Seed { Text = stem, Lower = stem });
                (string expanded, string pos, string meaning) = matched switch
                {
                    "'s" => ("is", "AUX", "是（缩写）"),
                    "'re" => ("are", "AUX", "是（缩写）"),
                    "'ve" => ("have", "AUX", "已经（缩写）"),
                    "'ll" => ("will", "MODAL", "将要（缩写）"),
                    "'d" => ("would", "MODAL", "会（缩写）"),
                    _ => ("am", "AUX", "是（缩写）")
                };
                seeds.Add(new Seed { Text = matched, Lower = expanded, ForcedPos = pos, ForcedMeaning = meaning });
                continue;
            }

            seeds.Add(new Seed { Text = raw, Lower = lower });
        }
        // 纯标点不参与成分分析（会干扰槽位与规则匹配）
        return seeds.Where(s => s.Lower.Any(char.IsLetterOrDigit)).ToList();
    }

    // ------------------------------------------------------------ 词典查询

    /// <summary>把项目词表里的 "v." / "adj." 之类映射成统一词性标签。</summary>
    private static List<string> MapPos(string raw)
    {
        var result = new List<string>();
        foreach (string part in (raw ?? "").Split('/', '，', ',', ';'))
        {
            string key = part.Trim().TrimEnd('.').ToLowerInvariant();
            string tag = key switch
            {
                "v" or "verb" => "V",
                "n" or "noun" => "N",
                "adj" or "adjective" => "ADJ",
                "adv" or "adverb" => "ADV",
                "prep" or "preposition" => "PREP",
                "conj" or "conjunction" => "CONJ",
                "det" or "determiner" => "DET",
                "pron" or "pronoun" => "PRON",
                "modal" => "MODAL",
                "art" or "article" => "ART",
                "num" or "number" => "NUM",
                "aux" => "AUX",
                _ => ""
            };
            if (tag.Length > 0 && !result.Contains(tag)) result.Add(tag);
        }
        return result;
    }

    private sealed class LookupResult
    {
        public required List<string> Pos { get; init; }
        public required string Lemma { get; init; }
        public required string Source { get; init; }
        /// <summary>是否真的在词典里命中；按后缀推断出来的词一律为 false。</summary>
        public bool Found { get; init; }
        public string Phonetic { get; init; } = "";
        public string Meaning { get; init; } = "";
    }

    /// <summary>功能词表本身没有音标，借核心词表里的同形词条补上；不再回退到原形，避免 is 读成 be。</summary>
    private static string ExactCorePhonetic(string word)
    {
        return _state.CoreIndex.TryGetValue(word, out List<CoreWord>? entries) && entries.Count > 0
            ? entries[0].Phonetic
            : "";
    }

    private static LookupResult Lookup(Seed seed)
    {
        string lower = seed.Lower;

        // 1) 功能词表
        if (_state.Functions.TryGetValue(lower, out FunctionWord? func))
            return new LookupResult
            {
                Pos = func.Pos.ToList(),
                Lemma = lower,
                Source = "功能词表",
                Meaning = func.Meaning,
                Phonetic = ExactCorePhonetic(lower),
                Found = true
            };

        // 2) 用户词典
        if (_state.UserLexicon.TryGetValue(lower, out List<UserLexiconEntry>? userEntries))
        {
            UserLexiconEntry entry = userEntries[0];
            var pos = entry.Pos.SelectMany(MapPos).Distinct().ToList();
            if (pos.Count > 0)
                return new LookupResult
                {
                    Pos = pos, Lemma = lower, Source = "用户词典", Found = true,
                    Phonetic = entry.Phonetic, Meaning = entry.Meaning
                };
        }

        // 3) 核心词表（先精确，再形态还原）
        foreach (string candidate in WordForms.Lemmas(lower))
        {
            if (!_state.CoreIndex.TryGetValue(candidate, out List<CoreWord>? entries)) continue;
            CoreWord word = entries[0];
            var pos = MapPos(word.PartOfSpeech);
            if (pos.Count == 0) pos.Add("N");
            return new LookupResult
            {
                Pos = pos, Lemma = candidate, Source = "核心词表", Found = true,
                Phonetic = word.Phonetic, Meaning = word.Meaning
            };
        }

        // 4) 四级词性表：只有词性，没有释义。有它就不必按后缀瞎猜了
        //    先认这个形态本身（broken 自己有词条就按它来），再回退到原形
        if (_state.ExtraPos.TryGetValue(lower, out List<string>? own))
            return new LookupResult { Pos = PreferForm(lower, own), Lemma = lower, Source = "四级词性表", Found = true };
        foreach (string candidate in WordForms.Lemmas(lower))
        {
            if (!_state.ExtraPos.TryGetValue(candidate, out List<string>? tags)) continue;
            return new LookupResult { Pos = PreferForm(lower, tags), Lemma = candidate, Source = "四级词性表", Found = true };
        }

        // 5) 未收录：按后缀与位置推断，并如实标记
        var guess = new List<string>();
        if (lower.EndsWith("ly")) guess.Add("ADV");
        if (lower.EndsWith("ing") || lower.EndsWith("ed")) guess.Add("V");
        if (lower.EndsWith("tion") || lower.EndsWith("sion") || lower.EndsWith("ment") || lower.EndsWith("ness")
            || lower.EndsWith("ity") || lower.EndsWith("er") || lower.EndsWith("or") || lower.EndsWith("ist"))
            guess.Add("N");
        if (lower.EndsWith("ous") || lower.EndsWith("ful") || lower.EndsWith("ive") || lower.EndsWith("able")
            || lower.EndsWith("ible") || lower.EndsWith("al") || lower.EndsWith("ic") || lower.EndsWith("less"))
            guess.Add("ADJ");
        if (guess.Count == 0) guess.Add("N");
        // 推断出来的词性不算命中：状态会标成「词典未收录」，提醒补词条
        return new LookupResult { Pos = guess, Lemma = lower, Source = "推断（未收录）", Found = false };
    }

    /// <summary>-ing 形态优先按动词理解：studying 在词书里是按 study 收的（N/V 各半），
    /// 但它出现在 was/have been 后面，那就是进行时的谓语动词。</summary>
    private static List<string> PreferForm(string lower, List<string> tags)
    {
        var result = tags.ToList();
        if (lower.EndsWith("ing", StringComparison.Ordinal) && result.Remove("V"))
            result.Insert(0, "V");
        return result;
    }

    // ------------------------------------------------------------ 分句切分

    private sealed class ClauseSpan
    {
        public required int Start { get; init; }
        public required int End { get; init; }
        public required string Kind { get; init; }
        public string Introducer { get; init; } = "—";
        public int IntroIndex { get; init; } = -1;
        /// <summary>该分句范围内需要跳过的 token（被嵌套从句占用）。</summary>
        public HashSet<int> Skip { get; init; } = new();
        public int Length => End - Start;
    }

    /// <summary>从属连词：引导的从句充当宾语、状语或表语。</summary>
    private static readonly HashSet<string> Subordinators = new(StringComparer.OrdinalIgnoreCase)
    {
        "because", "if", "when", "while", "although", "though", "unless", "until",
        "since", "before", "after", "whether", "whereas", "once", "provided"
    };

    /// <summary>关系词：引导定语从句，修饰前面的名词。</summary>
    private static readonly HashSet<string> Relatives = new(StringComparer.OrdinalIgnoreCase)
    {
        "who", "whom", "whose", "which", "that", "where", "why"
    };

    /// <summary>并列连词：连接地位相同的分句。</summary>
    private static readonly HashSet<string> Coordinators = new(StringComparer.OrdinalIgnoreCase)
    {
        "and", "but", "or", "so", "yet", "nor"
    };

    private static bool SpanHasVerb(List<SyntaxToken> tokens, int start, int end)
    {
        for (int i = start; i < end; i++)
        {
            // 助动词/情态动词也算「有谓语」：Do you have time? 里 do 是 AUX，
            // have 暂时也挂着 AUX，若只认 V/BE 就会把整句判成没有谓语的碎片
            if (tokens[i].Pos is "V" or "BE" or "AUX" or "MODAL") return true;
        }
        return false;
    }

    private static bool SpanHasSubject(List<SyntaxToken> tokens, int start, int end)
    {
        for (int i = start; i < end; i++)
            if (tokens[i].Pos is "N" or "PRON") return true;
        return false;
    }

    /// <summary>
    /// 关系从句的结束位置：吃掉从句谓语及其宾语/表语/状语后收尾。
    /// 例：The man [who called you] is my brother → 从句止于 is 之前。
    /// </summary>
    private static int FindRelativeEnd(List<SyntaxToken> tokens, int from, int limit)
    {
        int verb = -1;
        for (int i = from; i < limit; i++)
            if (tokens[i].Pos is "V" or "BE") { verb = i; break; }
        if (verb < 0) return limit;

        int end = verb + 1;
        // was / is 后的过去分词并入谓语（was stolen / is published）
        if (tokens[verb].Pos == "BE")
            while (end < limit && tokens[end].Pos == "V") end++;

        int np = ScanNounPhrase(tokens, end, limit);
        if (np > end) end = np;
        else while (end < limit && tokens[end].Pos == "ADJ") end++;

        while (end < limit)
        {
            if (tokens[end].Pos == "PREP")
            {
                int pp = ScanNounPhrase(tokens, end + 1, limit);
                end = pp > end + 1 ? pp : end + 1;
            }
            else if (tokens[end].Pos == "ADV") end++;
            else break;
        }
        return end;
    }

    /// <summary>从属从句延伸到句末，或到后面能独立成句的并列连词处。</summary>
    private static int FindSubordinatorEnd(List<SyntaxToken> tokens, int from, int limit)
    {
        for (int i = from; i < limit; i++)
        {
            if (!Coordinators.Contains(tokens[i].Lower)) continue;
            if (i <= from) continue;
            if (SpanHasVerb(tokens, i + 1, limit) && SpanHasSubject(tokens, i + 1, limit))
                return i;
        }

        // 从句在前、主句在后（If you work hard, you will succeed）：
        // 从句谓语之后若又出现「主语 + 谓语」，那里就是主句起点。
        int clauseVerb = -1;
        for (int i = from; i < limit; i++)
            if (tokens[i].Pos is "V" or "BE") { clauseVerb = i; break; }
        if (clauseVerb >= 0)
        {
            for (int i = clauseVerb + 1; i + 1 < limit; i++)
            {
                if (tokens[i].Pos is not ("PRON" or "N")) continue;
                for (int j = i + 1; j < limit; j++)
                    if (tokens[j].Pos is "V" or "BE" or "MODAL" or "AUX") return i;
            }
        }
        return limit;
    }

    /// <summary>把一段连续 token 按并列连词切开；前后都成句才切，避免切面包 and 黄油。</summary>
    private static List<ClauseSpan> SplitCoordinate(List<SyntaxToken> tokens, int start, int end)
    {
        var result = new List<ClauseSpan>();
        int segStart = start;
        string pendingIntro = "—";
        int pendingIndex = -1;

        for (int i = start; i < end; i++)
        {
            if (!Coordinators.Contains(tokens[i].Lower)) continue;
            if (i <= segStart || i + 1 >= end) continue;
            if (!SpanHasVerb(tokens, segStart, i) || !SpanHasVerb(tokens, i + 1, end)) continue;

            result.Add(new ClauseSpan
            {
                Start = segStart, End = i,
                Kind = result.Count == 0 ? "主句" : "并列分句",
                Introducer = pendingIntro, IntroIndex = pendingIndex
            });
            segStart = i;
            pendingIntro = tokens[i].Text;
            pendingIndex = i;
        }

        if (segStart < end)
            result.Add(new ClauseSpan
            {
                Start = segStart, End = end,
                Kind = result.Count == 0 ? "主句" : "并列分句",
                Introducer = pendingIntro, IntroIndex = pendingIndex
            });
        return result;
    }

    /// <summary>
    /// 整句切分：先摘出从属从句与关系从句，剩余部分再按并列连词切。
    /// </summary>
    private static List<ClauseSpan> SplitClauses(List<SyntaxToken> tokens, SyntaxReport report)
    {
        int count = tokens.Count;
        var subs = new List<ClauseSpan>();
        var used = new bool[count];

        for (int i = 0; i < count; i++)
        {
            SyntaxToken token = tokens[i];
            string low = token.Lower;
            if (used[i]) continue;

            // 判定用「词典候选」而不是消歧后的 Pos：
            // that 在句中常被消歧成 DET，who 常被消歧成 QW，但这里要认的是它们「能」引导从句。
            bool canConj = token.Candidates.Contains("CONJ");
            bool canRel = token.Candidates.Contains("PRON") || token.Candidates.Contains("QW")
                          || token.Candidates.Contains("DET"); // whose 的候选是 QW/DET，也算关系词
            bool isSub = Subordinators.Contains(low) && canConj;
            bool isRel = Relatives.Contains(low) && canRel;
            if (!isSub && !isRel) continue;

            // 句首疑问词 + 倒装：When did you come? 不是从句
            if (i == 0 && low is "when" or "where" or "why" && i + 1 < count
                && tokens[i + 1].Pos is "MODAL" or "AUX") continue;

            // that book is good：that 是限定词（后接名词短语且该名词就是句子主语），不是连词。
            // 注意：这里只看「紧跟的那个词是不是名词」，不能跳过 ADJ——
            // that new measures would... 里 that 引导从句，new 是修饰 measures 的形容词。
            if (low == "that" && i + 1 < count && tokens[i + 1].Pos == "N"
                && i + 2 < count && tokens[i + 2].Pos is "V" or "BE") continue;

            // 关系词要有先行词（who/which/where/why 前必须是名词或代词）
            if (isRel && low != "that" && i > 0 && tokens[i - 1].Pos is not ("N" or "PRON")) continue;

            int end = isRel
                ? FindRelativeEnd(tokens, i + 1, count)
                : FindSubordinatorEnd(tokens, i + 1, count);
            if (end <= i + 1 || !SpanHasVerb(tokens, i + 1, end)) continue;

            // 宾语从句 / 定语从句 / 状语从句
            string kind;
            // that 既能引导定语从句也能引导宾语从句：
            // 前面是动词（think / said / announced）→ 宾语从句；前面是名词 → 定语从句。
            bool thatObject = low == "that" && i > 0
                              && tokens[i - 1].Pos is "V" or "BE";
            if (thatObject) kind = "宾语从句";
            else if (isRel) kind = "定语从句";
            else if (low is "because" or "if" or "although" or "though" or "when" or "while"
                     or "unless" or "until" or "since" or "before" or "after" or "once")
                kind = "状语从句";
            else kind = "宾语从句";

            subs.Add(new ClauseSpan
            {
                Start = i, End = end, Kind = kind,
                Introducer = token.Text, IntroIndex = i
            });
            for (int j = i; j < end; j++) used[j] = true;
            i = end - 1;

            report.RuleHits.Add(new RuleHit
            {
                Id = "clause-" + low,
                Name = kind + "引导词",
                Kind = "分句切分",
                Span = $"第 {i + 1} 词「{token.Text}」",
                Detail = $"「{token.Text}」引导{kind}，从句范围：第 {subs[^1].Start + 1}–{end} 词"
            });
        }

        var result = new List<ClauseSpan>();
        int cursor = 0;
        foreach (ClauseSpan sub in subs.OrderBy(s => s.Start))
        {
            if (sub.Start > cursor) result.AddRange(SplitCoordinate(tokens, cursor, sub.Start));
            result.Add(sub);
            cursor = sub.End;
        }
        if (cursor < count) result.AddRange(SplitCoordinate(tokens, cursor, count));

        // 关系从句嵌在主句中间时（The man [who called you] is my brother），
        // 从句前后的主句碎片要合并：把从句覆盖的 token 记为 Skip，主句收集 token 时跳过。
        var clauseSpans = result.Where(c => c.Kind.Contains("从句")).ToList();
        var mainFragments = result.Where(c => c.Kind is "主句" or "并列分句").ToList();
        if (clauseSpans.Count > 0 && mainFragments.Count >= 2)
        {
            // 若同一个主句被从句切成多段（存在从句夹在两段主句之间），合并首尾两段
            int firstStart = mainFragments.Min(m => m.Start);
            int lastEnd = mainFragments.Max(m => m.End);
            var skip = new HashSet<int>();
            foreach (ClauseSpan c in clauseSpans)
                for (int i = c.Start; i < c.End; i++) skip.Add(i);

            var combined = new ClauseSpan
            {
                Start = firstStart, End = lastEnd, Kind = "主句"
            };
            foreach (int i in skip) combined.Skip.Add(i);

            result = new List<ClauseSpan> { combined };
            result.AddRange(clauseSpans);
        }

        // 内层从句只在外层区间里找，找不到完整谓语就不切——
        // 宁可只有一层括号，也不要为了「套娃」把括号框到错的词上
        ExpandNested(tokens, result, report);
        return result.OrderBy(s => s.Start).ThenByDescending(s => s.Length).ToList();
    }

    /// <summary>
    /// 从句里还套着从句（the man who said that he was late）：
    /// 内层也切出来，界面上才能靠括号叠出层次。
    /// 只认区间完全落在外层里的引导词，绝不外溢到主句去。
    /// </summary>
    private static void ExpandNested(List<SyntaxToken> tokens, List<ClauseSpan> spans, SyntaxReport report)
    {
        foreach (ClauseSpan parent in spans.Where(s => s.Kind.Contains("从句") && s.End - s.Start >= 4).ToList())
        {
            for (int i = parent.Start + 1; i < parent.End; i++)
            {
                SyntaxToken token = tokens[i];
                string low = token.Lower;

                // 和顶层一样的判定：看「候选词性」，不看消歧结果
                bool canConj = token.Candidates.Contains("CONJ");
                bool canRel = token.Candidates.Contains("PRON") || token.Candidates.Contains("QW")
                              || token.Candidates.Contains("DET");
                bool isSub = Subordinators.Contains(low) && canConj;
                bool isRel = Relatives.Contains(low) && canRel;
                if (!isSub && !isRel) continue;

                if (isRel && low != "that" && (i == 0 || tokens[i - 1].Pos is not ("N" or "PRON"))) continue;

                int end = isRel
                    ? FindRelativeEnd(tokens, i + 1, parent.End)
                    : FindSubordinatorEnd(tokens, i + 1, parent.End);
                end = Math.Min(end, parent.End);
                if (end <= i + 1 || !SpanHasVerb(tokens, i + 1, end)) continue;

                string kind = isRel ? "定语从句" : "状语从句";
                if (low == "that" && i > 0 && tokens[i - 1].Pos is "V" or "BE") kind = "宾语从句";

                spans.Add(new ClauseSpan
                {
                    Start = i,
                    End = end,
                    Kind = kind,
                    Introducer = token.Text,
                    IntroIndex = i
                });
                report.RuleHits.Add(new RuleHit
                {
                    Id = "clause-nested-" + low,
                    Name = "嵌套" + kind,
                    Kind = "分句切分",
                    Detail = $"「{token.Text}」在外层从句里又带出一个{kind}"
                });
                i = end - 1;
            }
        }
    }

    // ------------------------------------------------------------ 主流程

    public static SyntaxReport Analyze(string sentence)
    {
        sentence = (sentence ?? "").Trim();
        var report = new SyntaxReport { Sentence = sentence };
        if (sentence.Length == 0)
        {
            report.StructureType = "空句子";
            report.StructureNote = "请输入一句英文。";
            return report;
        }

        List<Seed> seeds = Tokenize(sentence);
        if (seeds.Count == 0) return report;
        if (seeds.Count > 80) seeds = seeds.GetRange(0, 80);

        // 1) 词典匹配
        var tokens = new List<SyntaxToken>();
        for (int i = 0; i < seeds.Count; i++)
        {
            Seed seed = seeds[i];
            LookupResult lookup = seed.ForcedPos.Length > 0
                ? new LookupResult
                {
                    Pos = new List<string> { seed.ForcedPos }, Lemma = seed.Lower, Found = true,
                    Source = "缩写拆分", Meaning = seed.ForcedMeaning
                }
                : Lookup(seed);

            tokens.Add(new SyntaxToken
            {
                Index = i,
                Text = seed.Text,
                Lower = seed.Lower,
                Lemma = lookup.Lemma,
                Candidates = lookup.Pos.ToList(),
                Pos = lookup.Pos.FirstOrDefault() ?? "N",
                Phonetic = lookup.Phonetic,
                Meaning = lookup.Meaning,
                Source = lookup.Source,
                Status = lookup.Found ? TokenStatus.Matched : TokenStatus.Unmatched
            });
        }

        // 2) 词性消歧（在整句上做，能看到完整上下文）
        TagTokens(tokens, report);
        report.Tokens = tokens;

        // 3) 分句切分
        List<ClauseSpan> spans = SplitClauses(tokens, report);
        if (spans.Count == 0) spans.Add(new ClauseSpan { Start = 0, End = tokens.Count, Kind = "主句" });

        // 4) 每个分句独立走 槽位切分 → 结构匹配 → 角色分配
        bool fragment = !SpanHasVerb(tokens, 0, tokens.Count);
        bool first = true;
        foreach (ClauseSpan span in spans)
        {
            // 引导词与嵌套从句占用的 token 不参与该分句的成分判定
            var subTokens = new List<SyntaxToken>();
            for (int i = span.Start; i < span.End; i++)
                if (i != span.IntroIndex && !span.Skip.Contains(i)) subTokens.Add(tokens[i]);
            if (subTokens.Count == 0) continue;

            var subReport = new SyntaxReport { Sentence = string.Join(" ", subTokens.Select(t => t.Text)) };
            List<SlotSpan> subSlots = BuildSlots(subTokens, subReport);
            MatchPattern(subSlots, subTokens, subReport);
            AssignRoles(subSlots, subTokens, subReport);

            int clauseIndex = report.Clauses.Count;
            foreach (SyntaxToken token in subTokens) token.Clause = clauseIndex;

            // 引导词单独标角色
            if (span.IntroIndex >= 0)
            {
                SyntaxToken intro = tokens[span.IntroIndex];
                intro.Clause = clauseIndex;
                intro.Role = span.Kind.Contains("从句") ? "从句引导词" : "并列连词";
                intro.Slot = "CONJ";
                intro.Status = TokenStatus.Matched;
            }

            var clause = new SyntaxClause
            {
                Index = clauseIndex,
                Kind = fragment ? "口语碎片" : span.Kind,
                Introducer = span.Introducer,
                Text = string.Join(" ", Enumerable.Range(span.Start, span.Length).Select(i => tokens[i].Text)),
                StructureType = fragment ? "口语碎片（无完整谓语）" : subReport.StructureType,
                StructureNote = fragment
                    ? "日常对话里常见的省略句，靠语境补全，不作成分判定。"
                    : subReport.StructureNote,
                Slots = string.Join("+", subSlots.Select(s => s.Type))
            };
            clause.TokenIndices.AddRange(Enumerable.Range(span.Start, span.Length));
            report.Clauses.Add(clause);

            // 吸收子分句里除「未命中句型」以外的规则记录
            foreach (RuleHit hit in subReport.RuleHits.Where(h => h.Id != "no-pattern"))
                report.RuleHits.Add(hit);

            // 主句或唯一分句的结论作为整句结论
            if (first || clauseIndex == 0)
            {
                report.StructureType = clause.StructureType;
                report.StructureNote = clause.StructureNote;
                report.PatternId = subReport.PatternId;
                first = false;
            }
        }

        // 多个分句时，整句结论改为复合句描述
        if (report.Clauses.Count > 1)
        {
            bool hasSub = report.Clauses.Any(c => c.IsSubordinate);
            bool hasCoord = report.Clauses.Any(c => c.Kind == "并列分句");
            report.StructureType = hasSub && hasCoord ? "并列主从复合句"
                : hasSub ? "主从复合句" : "并列句";
            report.StructureNote = string.Join("；",
                report.Clauses.Select(c => $"{c.Kind}：{c.StructureType}"));
        }

        // 5) 置信度与问题清单
        CollectIssues(tokens, report);
        int matched = tokens.Count(t => t.Status == TokenStatus.Matched);
        int roleDone = tokens.Count(t => t.Role.Length > 0);
        int patternBonus = report.Clauses.Count(c =>
            c.StructureType.Length > 0 && !c.StructureType.StartsWith("未命中")
            && c.StructureType != "未能判断") > 0 ? 30 : 5;
        report.Confidence = (int)Math.Round(
            (tokens.Count == 0 ? 0 : matched * 45.0 / tokens.Count)
            + (tokens.Count == 0 ? 0 : roleDone * 25.0 / tokens.Count)
            + patternBonus);
        return report;
    }

    // ------------------------------------------------------------ 词性消歧

    private static void TagTokens(List<SyntaxToken> tokens, SyntaxReport report)
    {
        for (int i = 0; i < tokens.Count; i++)
        {
            SyntaxToken token = tokens[i];

            // be 不管主语在哪都是系动词/助动词：Don't be late 里它被词表标成 AUX，
            // 一旦漏掉，后面 late 就会被当成宾语，整句成分全错。
            // 放在最前面直接短路，避免后面的消歧规则又把它改成 V。
            if (token.Lower == "be")
            {
                token.Pos = "BE";
                continue;
            }

            // 动词/系动词后面的 -ed / -ing / -er 词优先按形容词理解：was excited / is getting colder
            if (i > 0 && tokens[i - 1].Pos is "BE" or "V" && token.Status == TokenStatus.Unmatched)
            {
                string lower = token.Lower;
                if (lower.EndsWith("ed") || lower.EndsWith("ing") || lower.EndsWith("en")
                    || lower.EndsWith("er") || lower.EndsWith("est"))
                    token.Pos = "ADJ";
            }

            string prevPos = i > 0 ? tokens[i - 1].Pos : "";
            string nextPos = i + 1 < tokens.Count ? tokens[i + 1].Candidates.FirstOrDefault() ?? "" : "";

            // 冠词/形容词之后一定是名词性成分——英语硬约束，即使词表只标了动词义。
            // the meeting / new measures：必须在投票前就定下来。
            // 但纯虚词（for / of / and / to）不适用：late 后面接 for 时，
            // for 还是介词，硬掰成名词会让整个介词短语变成宾语。
            if (prevPos is "ART" or "DET" or "ADJ"
                && token.Pos is not ("ADJ" or "N" or "NUM" or "PRON")
                && token.Candidates.Any(c => c is "N" or "V" or "ADJ" or "ADV" or "PRON" or "NUM"))
                token.Pos = "N";

            if (token.Candidates.Count <= 1) continue;

            var scores = new Dictionary<string, int>();
            for (int c = 0; c < token.Candidates.Count; c++)
                scores[token.Candidates[c]] = token.Candidates.Count - c; // 词典里的排序本身带先验

            foreach (TaggingRule rule in _state.Rules.Tagging)
            {
                if (!rule.Prev.Contains(prevPos)) continue;
                foreach (string prefer in rule.Prefer)
                    if (scores.ContainsKey(prefer))
                    {
                        scores[prefer] += rule.Weight;
                        report.RuleHits.Add(new RuleHit
                        {
                            Id = rule.Id,
                            Name = rule.Name,
                            Kind = "词性标注",
                            Span = $"第 {i + 1} 词「{token.Text}」",
                            Detail = $"前一词词性 {prevPos}，优先取 {prefer}"
                        });
                    }
            }

            // 限定词后的多词性词优先取名词：the book / a work 里 book 是名词不是动词
            if (prevPos is "ART" or "DET" or "ADJ" && scores.ContainsKey("N"))
                scores["N"] += 5;

            // to + 动词原形 → 判定为不定式标记而不是介词
            if (token.Lower == "to" && nextPos == "V" && scores.ContainsKey("TO"))
                scores["TO"] += 6;

            // 动词后紧跟介词或已到句末，这个多词性词多半是状语副词而不是宾语（fly south before…）
            if (i > 0 && tokens[i - 1].Pos == "V" && (nextPos.Length == 0 || nextPos == "PREP")
                && scores.ContainsKey("ADV"))
                scores["ADV"] += 4;

            // be / 动词后面的 -ing 形态是进行时（is studying / was running），不是名词也不是表语
            if (prevPos is "BE" or "V" && token.Lower.EndsWith("ing", StringComparison.Ordinal)
                && scores.ContainsKey("V"))
            {
                scores["V"] += 8;
                report.RuleHits.Add(new RuleHit
                {
                    Id = "progressive-ing",
                    Name = "进行时（-ing 作谓语）",
                    Kind = "词性标注",
                    Span = $"第 {i + 1} 词「{token.Text}」",
                    Detail = "be / 动词后的现在分词构成进行时，按谓语动词处理"
                });
            }

            int best = scores.Values.Max();
            List<string> winners = scores.Where(p => p.Value == best).Select(p => p.Key).ToList();
            token.Pos = winners[0];

            // 冠词/限定词之后一定是名词性成分——英语的硬约束，优先于词典投票。
            // the meeting / a work：即使词表只标了动词义，这里也必须按名词理解。
            // 纯虚词除外（late for the meeting 里的 for 不能被掰成名词）。
            if (prevPos is "ART" or "DET" or "ADJ"
                && token.Pos is not ("ADJ" or "N" or "NUM" or "PRON")
                && token.Candidates.Any(c => c is "N" or "V" or "ADJ" or "ADV" or "PRON" or "NUM"))
            {
                token.Pos = "N";
                winners = new List<string> { "N" };
            }

            if (winners.Count > 1)
            {
                token.Status = TokenStatus.Ambiguous;
                report.RuleHits.Add(new RuleHit
                {
                    Id = "ambig",
                    Name = "词性歧义",
                    Kind = "词性标注",
                    Span = $"第 {i + 1} 词「{token.Text}」",
                    Detail = $"候选 {string.Join(" / ", winners)} 同分，暂取 {token.Pos}"
                });
            }
        }

        // 句首若没有代词而候选里有名词类，倾向按主语处理（仅提示，不改标签）
        if (tokens.Count > 0 && tokens[0].Candidates.Contains("PRON") && tokens[0].Pos != "PRON")
            tokens[0].Pos = "PRON";

        // 人称代词是封闭词类，几乎只有代词用法：被投成 V / N 一定是上下文投票投歪了
        // （Do you have time? 里的 you 曾被标成动词，整句就散了）
        foreach (SyntaxToken token in tokens)
            if (Pronouns.Contains(token.Lower) && token.Pos != "PRON" && token.Pos != "AUX")
                token.Pos = "PRON";

        // 祈使句：整句一个动词都没有，而句首那个词词典里没收录、后面紧跟代词/冠词，
        // 那它就是被漏掉的谓语（Thank you for your patience. / Mind your step.）。
        // 必须在 TagTokens 里改，因为「有没有谓语」是在这里之后立刻判定的。
        if (tokens.Count >= 2 && tokens[0].Status == TokenStatus.Unmatched
            && tokens[0].Pos is "N" or "ADJ"
            && tokens[1].Pos is "PRON" or "ART" or "DET"
            && !tokens.Any(t => t.Pos is "V" or "BE" or "AUX" or "MODAL"))
        {
            tokens[0].Pos = "V";
            report.RuleHits.Add(new RuleHit
            {
                Id = "imperative-guess",
                Name = "祈使句（主语省略）",
                Kind = "词性标注",
                Span = $"第 1 词「{tokens[0].Text}」",
                Detail = "句首词未收录且后接代词/冠词，按省略主语的谓语处理"
            });
        }
    }

    /// <summary>封闭的人称代词表：这些词不该被判成动词或名词。</summary>
    private static readonly HashSet<string> Pronouns = new(StringComparer.OrdinalIgnoreCase)
    {
        "i", "you", "he", "she", "it", "we", "they",
        "me", "him", "her", "us", "them"
    };

    // ------------------------------------------------------------ 槽位

    private sealed record SlotSpan(string Type, int Start, int End)
    {
        public int Length => End - Start;
    }

    private static bool IsNounish(string pos) => pos is "N" or "PRON";

    /// <summary>be 的各种形态（含缩写展开后的 am / is / are）。</summary>
    private static bool IsBeForm(string lower) =>
        lower is "be" or "am" or "is" or "are" or "was" or "were" or "been" or "being";

    /// <summary>能带双宾语的授予类动词（give me a book）。不在表里的动词不判双宾。</summary>
    private static readonly HashSet<string> DativeVerbs = new(StringComparer.OrdinalIgnoreCase)
    {
        "give", "send", "show", "tell", "teach", "buy", "pass", "lend", "offer", "bring",
        "hand", "promise", "write", "read", "pay", "sell", "ask", "wish", "get", "leave", "award"
    };

    /// <summary>能带宾语补足语的动词（make him happy）。其余动词后面的形容词算状语或定语。</summary>
    private static readonly HashSet<string> ComplementVerbs = new(StringComparer.OrdinalIgnoreCase)
    {
        "make", "keep", "find", "consider", "call", "name", "leave", "get", "have", "let",
        "help", "want", "ask", "force", "cause", "think", "believe", "elect", "appoint",
        "set", "drive", "paint", "push", "turn", "feel", "see", "hear", "watch"
    };

    /// <summary>从 from 开始扫一个名词短语，返回结束位置（exclusive）。不含中心词则返回 from。</summary>
    private static int ScanNounPhrase(List<SyntaxToken> tokens, int from, int limit)
    {
        int i = from;
        bool hasHead = false;
        while (i < limit)
        {
            string pos = tokens[i].Pos;
            // 中心名词之后再出现形容词，说明开始了另一个短语（a new car | last month）
            if (pos == "ADJ" && hasHead) break;
            if (pos is "ART" or "DET" or "ADJ" or "NUM")
            {
                i++;
                continue;
            }
            if (pos == "PRON")
            {
                i++;
                return i;
            }
            if (pos == "N")
            {
                i++;
                if (hasHead)
                {
                    // 紧邻的名词按复合名词处理（train station），否则收尾
                    if (i < 2 || tokens[i - 2].Pos != "N") break;
                }
                hasHead = true;
                continue;
            }
            break;
        }
        // this / that / these / those 可以单独当名词用（try this / I know that）。
        // 扫到限定词却没等到中心名词时，限定词自己撑起一个名词短语。
        if (!hasHead && i > from && tokens[i - 1].Pos == "DET") return i;
        return hasHead ? i : from;
    }

    /// <summary>扫一个状语类片段：介词短语或连续副词，返回结束位置。</summary>
    private static int ScanAdverbial(List<SyntaxToken> tokens, int from, int limit)
    {
        if (from >= limit) return from;
        if (tokens[from].Pos == "PREP")
        {
            int end = ScanNounPhrase(tokens, from + 1, limit);
            return end > from + 1 ? end : Math.Min(from + 1, limit);
        }
        int i = from;
        while (i < limit && tokens[i].Pos == "ADV") i++;
        return i;
    }

    /// <summary>谓语动词之后的槽位：表语 / 宾语 / 双宾 / 宾补 / 状语。</summary>
    private static void FillAfterVerb(List<SlotSpan> slots, List<SyntaxToken> tokens, int predStart, int mainVerb)
    {
        int count = tokens.Count;
        bool isBe = tokens[mainVerb].Pos == "BE";
        int verbEnd = mainVerb + 1;

        // 系动词后面的动词并入谓语，处理 is getting colder / has been tired 这类结构
        if (isBe)
            while (verbEnd < count && tokens[verbEnd].Pos == "V") verbEnd++;

        slots.Add(new SlotSpan(isBe ? "COP" : "V", predStart, verbEnd));

        int after = verbEnd;

        // 否定缩写的 not 属于谓语本身（aren't ready），不能算成表语
        if (after < count && tokens[after].Lower == "not")
        {
            slots[^1] = slots[^1] with { End = after + 1 };
            after++;
        }

        if (isBe)
        {
            // 表语：先跳过修饰表语的副词（very / quite / really），再找形容词、名词或介词短语
            int scan = after;
            while (scan < count && tokens[scan].Pos == "ADV") scan++;

            int predEnd = -1;
            if (scan < count && tokens[scan].Pos == "ADJ")
            {
                int e = scan;
                while (e < count && tokens[e].Pos is "ADJ" or "ADV") e++;
                predEnd = e;
            }
            else
            {
                int np = ScanNounPhrase(tokens, scan, count);
                if (np > scan) predEnd = np;
                else
                {
                    int pp = ScanAdverbial(tokens, scan, count);
                    if (pp > scan) predEnd = pp;
                }
            }

            if (predEnd > after)
            {
                slots.Add(new SlotSpan("PRED", after, predEnd));
                after = predEnd;
            }
        }
        else
        {
            // 动词后紧跟的副词算状语（speak slowly）
            while (after < count && tokens[after].Pos == "ADV")
            {
                slots.Add(new SlotSpan("ADV", after, after + 1));
                after++;
            }

            int objEnd = ScanNounPhrase(tokens, after, count);
            if (objEnd > after)
            {
                slots.Add(new SlotSpan("OBJ", after, objEnd));
                after = objEnd;

                int second = ScanNounPhrase(tokens, after, count);
                // 只有授予类动词后面才可能出现双宾语（give me a book）；
                // 否则第二个名词短语多半是时间/地点状语（bought a car last month）
                bool dative = DativeVerbs.Contains(tokens[mainVerb].Lemma);
                if (dative && second > after && tokens[after].Pos is "ART" or "DET" or "PRON" or "N" or "NUM")
                {
                    slots.Add(new SlotSpan("OBJ2", after, second));
                    after = second;
                }
                else if (after < count && tokens[after].Pos == "ADJ"
                         && ComplementVerbs.Contains(tokens[mainVerb].Lemma))
                {
                    int e = after;
                    while (e < count && tokens[e].Pos is "ADJ" or "ADV") e++;
                    slots.Add(new SlotSpan("COMP", after, e));
                    after = e;
                }
            }
        }

        while (after < count)
        {
            int end = ScanAdverbial(tokens, after, count);
            if (end <= after) end = after + 1;
            slots.Add(new SlotSpan("ADV", after, end));
            after = end;
        }
    }

    /// <summary>
    /// 主语后面直接跟表语或宾语——系动词已经在句首（Are you still there?）。
    /// 副词先并入表语区间，读起来还是「表语」，不会平白长出一个状语。
    /// </summary>
    private static void FillPhraseTail(List<SlotSpan> slots, List<SyntaxToken> tokens, int from)
    {
        int count = tokens.Count;
        int after = from;
        int scan = from;
        while (scan < count && tokens[scan].Pos == "ADV") scan++;

        int end = -1;
        if (scan < count && tokens[scan].Pos == "ADJ")
        {
            end = scan;
            while (end < count && tokens[end].Pos is "ADJ" or "ADV") end++;
        }
        else
        {
            int np = ScanNounPhrase(tokens, scan, count);
            if (np > scan) end = np;
            else
            {
                int pp = ScanAdverbial(tokens, scan, count);
                if (pp > scan) end = pp;
            }
        }

        // 表语本来就是副词时（Are you still there? / He is here）扫不出名词短语，
        // 那就把这一段副词整体当表语——总比「缺表语」准确
        if (end <= after && scan >= count && count > after) end = count;

        if (end > after)
        {
            slots.Add(new SlotSpan("PRED", after, end));
            after = end;
        }
        while (after < count)
        {
            int adv = ScanAdverbial(tokens, after, count);
            if (adv <= after) adv = after + 1;
            slots.Add(new SlotSpan("ADV", after, adv));
            after = adv;
        }
    }

    private static List<SlotSpan> BuildSlots(List<SyntaxToken> tokens, SyntaxReport report)
    {
        var slots = new List<SlotSpan>();
        int count = tokens.Count;

        // 特殊疑问句：疑问词 + 助动词 + 主语 + 谓语（How do we reach an acceptable level?）
        if (count >= 4 && tokens[0].Pos == "QW" && tokens[1].Pos is "AUX" or "MODAL"
            && tokens[2].Pos == "PRON")
        {
            slots.Add(new SlotSpan("QW", 0, 1));
            slots.Add(new SlotSpan("AUX", 1, 2));
            slots.Add(new SlotSpan("SUBJ", 2, 3));
            // do / have 在这一位是实义动词（do we reach / do you have），不是助动词
            if (tokens[3].Pos == "AUX") tokens[3].Pos = "V";
            if (tokens[3].Pos is "V" or "BE") FillAfterVerb(slots, tokens, 3, 3);
            else FillPhraseTail(slots, tokens, 3);
            report.RuleHits.Add(new RuleHit
            {
                Id = "wh-question",
                Name = "特殊疑问句",
                Kind = "结构匹配",
                Detail = "疑问词 + 助动词 + 主语 + 谓语；回答时按陈述句还原语序"
            });
            return slots;
        }

        // 倒装疑问句：助动词/系动词提到主语前（Can you help me? / Are you still there?）
        if (count >= 3 && tokens[0].Pos is "MODAL" or "AUX" or "BE" && tokens[1].Pos == "PRON")
        {
            slots.Add(new SlotSpan("AUX", 0, 1));
            slots.Add(new SlotSpan("SUBJ", 1, 2));
            // Do you have time? 里的 have 在词表里是 AUX，但这里它是实义动词
            if (tokens[2].Pos == "AUX") tokens[2].Pos = "V";
            if (tokens[2].Pos is "V" or "BE")
                // 谓语槽只覆盖主语之后的主动词，避免和 SUBJ(1..2) 区间重叠
                FillAfterVerb(slots, tokens, 2, 2);
            else
                FillPhraseTail(slots, tokens, 2);
            report.RuleHits.Add(new RuleHit
            {
                Id = "inverted-question",
                Name = "助动词倒装（疑问句）",
                Kind = "结构匹配",
                Detail = "助动词或情态动词提到主语之前，按疑问句处理"
            });
            return slots;
        }

        // There be 句型：there 是引导词，不是地点状语；be 后面的名词才是真正的主语。
        // 这一条在四级里考得极密（there is / there are / there will be），不能判成「缺主语」。
        if (count >= 3 && tokens[0].Lower == "there" && tokens[1].Pos is "V" or "BE")
        {
            slots.Add(new SlotSpan("THERE", 0, 1));
            slots.Add(new SlotSpan("COP", 1, 2));

            int scan = 2;
            while (scan < count && tokens[scan].Pos == "ADV") scan++;
            int head = ScanNounPhrase(tokens, scan, count);
            int after = head > scan ? head : scan;
            if (head > scan) slots.Add(new SlotSpan("SUBJ", scan, head));
            // be 与主语之间的副词（there is always a way）挪到主语之后标状语
            for (int k = 2; k < scan; k++) slots.Add(new SlotSpan("ADV", k, k + 1));

            while (after < count)
            {
                int end = ScanAdverbial(tokens, after, count);
                if (end <= after) end = after + 1;
                slots.Add(new SlotSpan("ADV", after, end));
                after = end;
            }
            report.RuleHits.Add(new RuleHit
            {
                Id = "there-be",
                Name = "There be 句型",
                Kind = "结构匹配",
                Detail = "there 作引导词，be 后面的名词短语是真正的主语"
            });
            return slots;
        }

        // 找谓语：第一个 V / BE；若有 MODAL / AUX 则以它作为谓语起点
        int predStart = -1, mainVerb = -1;
        for (int i = 0; i < count; i++)
        {
            string pos = tokens[i].Pos;
            if (pos is "MODAL" or "AUX")
            {
                predStart = i;
                for (int j = i + 1; j < count; j++)
                {
                    if (tokens[j].Pos is "V" or "BE") { mainVerb = j; break; }

                    // 第二个助动词位置上的 have / do / does / did，多半是实义动词：
                    //   He doesn't have the patience.  /  She doesn't do it.
                    // 词表把 have / do 一律标成 AUX，若不改口，谓语会一路吃掉
                    // the patience to wait，后面每个词都被硬标成「谓语」。
                    if (tokens[j].Pos == "AUX" && IsLexicalAux(tokens[j].Lower))
                    {
                        bool nextIsVerbForm = j + 1 < count && tokens[j + 1].Pos is "V" or "BE";
                        if (!nextIsVerbForm)
                        {
                            tokens[j].Pos = "V";
                            mainVerb = j;
                            break;
                        }
                    }
                }
                break;
            }
            if (pos is "V" or "BE")
            {
                predStart = mainVerb = i;
                break;
            }
        }

        // 助动词后面一个动词都没有：它自己就是实义谓语（He does it. / She has a car.）
        // 但 am / is / are / was / were 本身就是系动词，不能降级成实义动词，
        // 否则 I'm tired 里的 tired 会被当成状语而不是表语。
        if (predStart >= 0 && mainVerb < 0 && tokens[predStart].Pos == "AUX")
        {
            tokens[predStart].Pos = IsBeForm(tokens[predStart].Lower) ? "BE" : "V";
            mainVerb = predStart;
        }

        // 没有谓语：整句当作片段处理
        if (predStart < 0)
        {
            // 先试一次祈使句还原：Thank you for your patience. 里的 thank 词表没收录，
            // 会被当成名词，于是整句「没有谓语」，每个词都挂不上成分。
            // 句首是词典外的词、紧跟代词/冠词，就按「省略主语的谓语」处理。
            if (count >= 2 && tokens[0].Status == TokenStatus.Unmatched
                && tokens[1].Pos is "PRON" or "ART" or "DET")
            {
                tokens[0].Pos = "V";
                FillAfterVerb(slots, tokens, 0, 0);
                report.RuleHits.Add(new RuleHit
                {
                    Id = "imperative-guess",
                    Name = "祈使句（主语省略）",
                    Kind = "结构匹配",
                    Detail = "句首是词典外的词，后面直接跟代词/冠词，按祈使句还原成谓语"
                });
                return slots;
            }

            int i = 0;
            while (i < count)
            {
                int end = ScanNounPhrase(tokens, i, count);
                if (end > i) { slots.Add(new SlotSpan("FRAG", i, end)); i = end; continue; }
                end = ScanAdverbial(tokens, i, count);
                if (end > i) { slots.Add(new SlotSpan("ADV", i, end)); i = end; continue; }
                slots.Add(new SlotSpan("FRAG", i, i + 1));
                i++;
            }
            report.RuleHits.Add(new RuleHit
            {
                Id = "no-predicate",
                Name = "未找到谓语",
                Kind = "结构匹配",
                Detail = "句中没有识别到动词或系动词，无法判定主谓关系"
            });
            return slots;
        }

        // 主语区（谓语之前）
        int cursor = 0;
        while (cursor < predStart && tokens[cursor].Pos == "QW")
        {
            slots.Add(new SlotSpan("QW", cursor, cursor + 1));
            cursor++;
        }
        int subjectEnd = ScanNounPhrase(tokens, cursor, predStart);
        if (subjectEnd > cursor)
        {
            slots.Add(new SlotSpan("SUBJ", cursor, subjectEnd));
            cursor = subjectEnd;
        }
        // 主语与谓语之间剩下的成分按状语处理
        while (cursor < predStart)
        {
            int end = ScanAdverbial(tokens, cursor, predStart);
            if (end <= cursor) end = cursor + 1;
            slots.Add(new SlotSpan("ADV", cursor, end));
            cursor = end;
        }

        FillAfterVerb(slots, tokens, predStart, mainVerb);
        return slots;
    }

    // ------------------------------------------------------------ 结构匹配

    private static bool MatchSequence(List<string> slots, List<string> pattern, out string mode)
    {
        mode = "";
        if (slots.Count == pattern.Count && slots.SequenceEqual(pattern)) { mode = "完全匹配"; return true; }

        // 模式之后只多出状语，仍然算命中
        if (slots.Count > pattern.Count && slots.Take(pattern.Count).SequenceEqual(pattern)
            && slots.Skip(pattern.Count).All(s => s == "ADV"))
        {
            mode = "前缀匹配（多余状语已并入）";
            return true;
        }

        // 状语夹在中间：去掉状语后相等
        List<string> core = slots.Where(s => s != "ADV").ToList();
        if (core.SequenceEqual(pattern)) { mode = "忽略状语后匹配"; return true; }
        return false;
    }

    /// <summary>这些词在词表里挂着 AUX，但也常做实义动词（have 有 / do 做）。</summary>
    private static bool IsLexicalAux(string lower) =>
        lower is "have" or "has" or "had" or "do" or "does" or "did";

    /// <summary>过去分词：-ed 结尾，或者不规则动词表里的 ed 形态（broken / written / taken）。</summary>
    private static bool IsPastParticiple(string word)
    {
        if (word.Length < 3) return false;
        if (word.EndsWith("ed", StringComparison.Ordinal)) return true;
        foreach ((_, WordForms.Inflection[] forms) in WordForms.Irregular)
            foreach (WordForms.Inflection form in forms)
                if (form.Type == "ed" && string.Equals(form.Form, word, StringComparison.Ordinal))
                    return true;
        return false;
    }

    /// <summary>被动语态的旁证：谓语后面还有 by 引导的介词短语。</summary>
    private static bool HasByPhrase(List<SlotSpan> slots, List<SyntaxToken> tokens, int from)
    {
        for (int i = from; i < slots.Count; i++)
        {
            if (slots[i].Type != "ADV") continue;
            if (string.Equals(tokens[slots[i].Start].Lower, "by", StringComparison.Ordinal)) return true;
        }
        return false;
    }

    private static void MatchPattern(List<SlotSpan> slots, List<SyntaxToken> tokens, SyntaxReport report)
    {
        if (slots.Count == 0) return;

        // 系动词槽的三类误判，都要在匹配句型之前纠正：
        //   1) be + 过去分词（was broken by…）→ 被动，不是主系表
        //   2) have been doing / is doing → 进行时，doing 是谓语动词，不是表语
        //   3) 纠正后原来的表语槽要跟着改身份（表语 → 宾语）
        for (int i = 0; i < slots.Count; i++)
        {
            if (slots[i].Type != "COP") continue;

            bool progressive = false;
            bool participleInSlot = false;
            for (int j = slots[i].Start; j < slots[i].End; j++)
            {
                if (tokens[j].Pos != "V") continue;
                if (tokens[j].Lower.EndsWith("ing", StringComparison.Ordinal)) progressive = true;
                if (IsPastParticiple(tokens[j].Lower)) participleInSlot = true;
            }

            bool nextIsPred = i + 1 < slots.Count && slots[i + 1].Type == "PRED";
            bool passive = participleInSlot
                           || (nextIsPred
                               && IsPastParticiple(tokens[slots[i + 1].Start].Lower)
                               && HasByPhrase(slots, tokens, i + 2));

            if (!progressive && !passive) continue;

            if (passive)
            {
                // was broken by the boy：表语其实是介词引导的状语，身份要改回去
                slots[i] = slots[i] with { Type = "V" };
                if (nextIsPred && tokens[slots[i + 1].Start].Pos == "PREP")
                    slots[i + 1] = slots[i + 1] with { Type = "ADV" };
            }
            else
            {
                slots[i] = slots[i] with { Type = "V" };
                // 进行时的动词后面接的是宾语（is reading a book），不是表语
                if (i + 1 < slots.Count && slots[i + 1].Type == "PRED")
                    slots[i + 1] = slots[i + 1] with { Type = "OBJ" };
            }

            report.RuleHits.Add(new RuleHit
            {
                Id = passive ? "passive-voice" : "progressive-voice",
                Name = passive ? "被动语态" : "进行时",
                Kind = "词性标注",
                Detail = passive
                    ? "be + 过去分词 + by 短语构成被动谓语，按「主语 + 谓语」处理，不是主系表"
                    : "be + 现在分词构成进行时，分词是谓语动词，不是表语"
            });
        }

        List<string> sequence = slots.Select(s => s.Type).ToList();

        // 长模式优先，避免 SV 抢了 SVO 的命中
        foreach (PatternRule pattern in _state.Rules.Patterns.OrderByDescending(p => p.Seq.Count))
        {
            if (!MatchSequence(sequence, pattern.Seq, out string mode)) continue;
            report.StructureType = pattern.Structure;
            report.StructureNote = pattern.Note;
            report.PatternId = pattern.Id;
            report.RuleHits.Insert(0, new RuleHit
            {
                Id = pattern.Id,
                Name = pattern.Name,
                Kind = "结构匹配",
                Detail = $"槽位序列 [{(sequence.Count == 0 ? "空" : string.Join(" + ", sequence))}] → {pattern.Structure}（{mode}）"
            });
            return;
        }

        report.StructureType = "未命中句型规则";
        report.StructureNote = "槽位序列不在规则库里。" +
            $"当前序列：{string.Join(" + ", sequence)}。可以到 Resources/grammar/rules.json 里补一条 patterns。";
        report.RuleHits.Insert(0, new RuleHit
        {
            Id = "no-pattern",
            Name = "句型未命中",
            Kind = "结构匹配",
            Detail = $"槽位序列 [{string.Join(" + ", sequence)}] 没有对应规则"
        });
    }

    // ------------------------------------------------------------ 角色分配

    private static void AssignRoles(List<SlotSpan> slots, List<SyntaxToken> tokens, SyntaxReport report)
    {
        List<PatternRule> patterns = _state.Rules.Patterns;
        PatternRule? pattern = patterns.FirstOrDefault(p => p.Id == report.PatternId);

        foreach (SlotSpan slot in slots)
        {
            string role = pattern != null && pattern.Roles.TryGetValue(slot.Type, out string? mapped)
                ? mapped
                : DefaultRole(slot.Type);

            for (int i = slot.Start; i < slot.End && i < tokens.Count; i++)
            {
                tokens[i].Slot = slot.Type;
                tokens[i].Role = role;
            }

            // 名词短语内部：中心词保留角色，修饰成分标定语
            if (slot.Type is "SUBJ" or "OBJ" or "OBJ2" or "PRED" or "COMP")
            {
                int headIndex = FindHead(tokens, slot);
                if (headIndex < 0) continue;
                for (int i = slot.Start; i < slot.End; i++)
                {
                    if (i == headIndex) continue;
                    if (tokens[i].Pos is "ART" or "DET" or "ADJ" or "NUM")
                        tokens[i].Role = $"定语（修饰{role}）";
                    else if (tokens[i].Pos is "PRON" or "N")
                        tokens[i].Role = $"{role}（并列成分）";
                }
            }

            // 状语内部：介词与其中的名词分别说明
            if (slot.Type == "ADV")
            {
                for (int i = slot.Start; i < slot.End; i++)
                {
                    if (tokens[i].Pos == "PREP")
                        tokens[i].Role = "介词（构成状语）";
                    else if (tokens[i].Pos == "ADV")
                        tokens[i].Role = "状语";
                    else if (tokens[i].Pos is "ART" or "DET" or "ADJ")
                        tokens[i].Role = "定语（状语内部）";
                    else
                        tokens[i].Role = "状语中的名词";
                }
            }

            // 谓语内部：助动词标注为谓语的一部分
            if (slot.Type is "V" or "COP")
            {
                int mainVerbIndex = -1;
                for (int i = slot.End - 1; i >= slot.Start; i--)
                    if (tokens[i].Pos is "V" or "BE") { mainVerbIndex = i; break; }
                for (int i = slot.Start; i < slot.End; i++)
                {
                    if (i == mainVerbIndex) continue;
                    // 系动词本身保留「系动词（谓语）」的角色，不要被改成助动词
                    if (tokens[i].Pos is "BE") continue;
                    tokens[i].Role = "助动词 / 谓语的一部分";
                }
            }
        }

        // 兜底：没有任何角色的词，如实标记而不是硬猜
        foreach (SyntaxToken token in tokens.Where(t => t.Role.Length == 0))
        {
            token.Role = token.Pos switch
            {
                "QW" => "疑问词",
                "ADV" => "状语",
                "CONJ" => "连词",
                _ => "成分待判定"
            };
            if (token.Role == "成分待判定" && token.Status == TokenStatus.Matched)
                token.Status = TokenStatus.UnknownRole;
        }
    }

    private static int FindHead(List<SyntaxToken> tokens, SlotSpan slot)
    {
        for (int i = slot.End - 1; i >= slot.Start; i--)
            if (IsNounish(tokens[i].Pos)) return i;
        return slot.End - 1;
    }

    private static string DefaultRole(string slot) => slot switch
    {
        "SUBJ" => "主语",
        "V" => "谓语",
        "COP" => "系动词（谓语）",
        "OBJ" => "宾语",
        "OBJ2" => "直接宾语",
        "PRED" => "表语",
        "COMP" => "宾语补足语",
        "ADV" => "状语",
        "QW" => "疑问词",
        "THERE" => "引导词（there be）",
        "FRAG" => "片段（无谓语）",
        _ => "成分待判定"
    };

    // ------------------------------------------------------------ 问题清单

    private static void CollectIssues(List<SyntaxToken> tokens, SyntaxReport report)
    {
        foreach (SyntaxToken token in tokens)
        {
            if (token.Status == TokenStatus.Unmatched)
            {
                report.Issues.Add(new SyntaxIssue
                {
                    Kind = "未匹配",
                    Text = token.Text,
                    Advice = "词典里没有这个词，当前词性是按后缀推断的。"
                             + "确认后可把它加进用户词典（见下方模板），下次就会精确匹配。"
                });
            }
            else if (token.Status == TokenStatus.Ambiguous)
            {
                report.Issues.Add(new SyntaxIssue
                {
                    Kind = "歧义",
                    Text = token.Text,
                    Advice = $"候选词性 {string.Join(" / ", token.Candidates)} 打分相同，暂取 {token.Pos}。"
                             + "可以补一条 tagging 规则来定这个上下文该取哪个。"
                });
            }
            else if (token.Status == TokenStatus.UnknownRole)
            {
                report.Issues.Add(new SyntaxIssue
                {
                    Kind = "角色未定",
                    Text = token.Text,
                    Advice = $"词典能识别（{token.Pos}），但句型规则没能给它分配成分。"
                             + "通常是句型规则缺了这种槽位组合。"
                });
            }
        }

        // 口语碎片是正常对话的一部分，不要报「缺谓语 / 缺主语 / 句型未命中」
        bool fragment = report.Clauses.Count > 0 && report.Clauses.All(c => c.Kind == "口语碎片");

        bool hasSubject = tokens.Any(t => t.Slot == "SUBJ");
        bool hasPredicate = tokens.Any(t => t.Slot is "V" or "COP");
        bool imperative = report.PatternId.StartsWith("p-imperative");

        if (!fragment && !hasPredicate)
            report.Issues.Add(new SyntaxIssue
            {
                Kind = "缺谓语",
                Text = report.Sentence,
                Advice = "没找到动词或系动词。可能是纯名词短语、碎片句，或者谓语词不在词典里。"
            });
        else if (!fragment && !hasSubject && !imperative)
            report.Issues.Add(new SyntaxIssue
            {
                Kind = "缺主语",
                Text = report.Sentence,
                Advice = "找到谓语但主语区为空。若是祈使句属正常；否则检查主语是否被误判成了状语。"
            });

        if (!fragment && (report.PatternId.Length == 0 || report.PatternId is "no-pattern" or "no-predicate"))
            report.Issues.Add(new SyntaxIssue
            {
                Kind = "句型未命中",
                Text = string.Join(" + ", tokens.Select(t => t.Slot).Where(s => s.Length > 0).Distinct()),
                Advice = "这组槽位没有对应句型规则，句型结论不可信。可以按当前槽位序列补一条 patterns。"
            });
    }

    // ------------------------------------------------------------ 导出

    /// <summary>把未匹配的词导出成可以直接粘进 user_lexicon.json 的模板。</summary>
    public static string BuildLexiconTemplate(IEnumerable<SyntaxToken> tokens)
    {
        var entries = tokens
            .Where(t => t.Status == TokenStatus.Unmatched)
            .GroupBy(t => t.Lower)
            .Select(g => new
            {
                w = g.Key,
                p = new List<string> { g.First().Pos },
                i = "",
                z = "（待补释义）"
            })
            .ToList();

        var payload = new
        {
            name = "用户补充词典",
            words = entries
        };
        return JsonSerializer.Serialize(payload, new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
    }

    /// <summary>导入用户词典文件：复制到用户目录，然后重载。</summary>
    public static void ImportLexicon(string sourcePath)
    {
        string target = Path.Combine(UserGrammarDirectory, "user_lexicon_imported.json");
        File.Copy(sourcePath, target, overwrite: true);
        Reload();
    }

    /// <summary>导入用户规则文件。</summary>
    public static void ImportRules(string sourcePath)
    {
        string target = Path.Combine(UserGrammarDirectory, "user_rules.json");
        File.Copy(sourcePath, target, overwrite: true);
        Reload();
    }
}

public sealed class WordLookupResult
{
    public string Word { get; init; } = "";
    public string Lemma { get; init; } = "";
    public IReadOnlyList<string> Pos { get; init; } = Array.Empty<string>();
    public string Phonetic { get; init; } = "";
    public string Meaning { get; init; } = "";
    public string Source { get; init; } = "";
    public bool Found { get; init; }
}
