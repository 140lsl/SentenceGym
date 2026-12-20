using System.Text.Json.Serialization;

namespace SentenceGym;

// ============================================================ 规则文件（JSON）

/// <summary>一份完整的语法规则集，对应 Resources/grammar/rules.json 或用户导入的文件。</summary>
public sealed class GrammarRules
{
    [JsonPropertyName("version")] public int Version { get; set; } = 1;
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("note")] public string Note { get; set; } = "";
    [JsonPropertyName("functionWords")] public List<FunctionWord> FunctionWords { get; set; } = new();
    [JsonPropertyName("tagging")] public List<TaggingRule> Tagging { get; set; } = new();
    [JsonPropertyName("patterns")] public List<PatternRule> Patterns { get; set; } = new();
}

/// <summary>功能词条：冠词、代词、介词这些必须硬编码的词。</summary>
public sealed class FunctionWord
{
    [JsonPropertyName("w")] public string Word { get; set; } = "";
    /// <summary>词性候选，第一个是默认首选。</summary>
    [JsonPropertyName("p")] public List<string> Pos { get; set; } = new();
    [JsonPropertyName("z")] public string Meaning { get; set; } = "";
}

/// <summary>词性消歧规则：前一个词是 prev 里的词性时，当前词优先解释成 prefer 里的词性。</summary>
public sealed class TaggingRule
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("prev")] public List<string> Prev { get; set; } = new();
    [JsonPropertyName("prefer")] public List<string> Prefer { get; set; } = new();
    [JsonPropertyName("weight")] public int Weight { get; set; } = 2;
}

/// <summary>结构模式：槽位序列命中就给出句型结论，并把 roles 里的角色分配到对应槽位。</summary>
public sealed class PatternRule
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("seq")] public List<string> Seq { get; set; } = new();
    [JsonPropertyName("structure")] public string Structure { get; set; } = "";
    [JsonPropertyName("note")] public string Note { get; set; } = "";
    [JsonPropertyName("roles")] public Dictionary<string, string> Roles { get; set; } = new();
}

// ============================================================ 分析结果

public enum TokenStatus
{
    /// <summary>词典命中，词性与角色都确定。</summary>
    Matched,
    /// <summary>词典里没有这个词，只能靠位置推断。</summary>
    Unmatched,
    /// <summary>有多个词性候选且规则打分相同，标注需要人工确认。</summary>
    Ambiguous,
    /// <summary>词典命中但句法角色无法判定。</summary>
    UnknownRole
}

/// <summary>一个词的分析结果：分词 → 词典匹配 → 词性 → 句法角色。</summary>
public sealed class SyntaxToken
{
    public required int Index { get; init; }
    /// <summary>句中原文（保留大小写与缩写形式）。</summary>
    public required string Text { get; init; }
    /// <summary>参与匹配的小写形式。</summary>
    public required string Lower { get; init; }

    public string Lemma { get; set; } = "";
    public string Pos { get; set; } = "";
    public List<string> Candidates { get; set; } = new();
    public string Phonetic { get; set; } = "";
    public string Meaning { get; set; } = "";
    /// <summary>功能词表 / 核心词表 / 用户词典。</summary>
    public string Source { get; set; } = "";
    public string Role { get; set; } = "";
    /// <summary>所属槽位：SUBJ / V / OBJ / PRED / ADV …，用于结构匹配与配色。</summary>
    public string Slot { get; set; } = "";
    /// <summary>所属分句编号（0 为主句，1..n 为从句/并列分句）。</summary>
    public int Clause { get; set; }
    public TokenStatus Status { get; set; } = TokenStatus.Matched;
    public string StatusText => Status switch
    {
        TokenStatus.Matched => "已匹配",
        TokenStatus.Unmatched => "词典未收录",
        TokenStatus.Ambiguous => "词性歧义",
        _ => "角色未定"
    };

    /// <summary>拼音标注（用于界面上每个词下面那行小字）。</summary>
    public string DetailLine => string.Join(" · ", new[] { Pos, Meaning }.Where(s => !string.IsNullOrWhiteSpace(s)));

    public bool IsProblem => Status != TokenStatus.Matched;
}

/// <summary>一条被触发的规则记录。</summary>
public sealed class RuleHit
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    /// <summary>词性标注 / 结构匹配。</summary>
    public required string Kind { get; init; }
    /// <summary>规则作用的范围，如「第 1–2 词」。空表示整句。</summary>
    public string Span { get; init; } = "";
    public string Detail { get; init; } = "";
}

/// <summary>需要人工处理的问题：未匹配词、歧义词、缺失成分。</summary>
public sealed class SyntaxIssue
{
    public required string Kind { get; init; }
    public required string Text { get; init; }
    public required string Advice { get; init; }
}

/// <summary>一个分句（主句 / 从句 / 并列分句）的分析结果。</summary>
public sealed class SyntaxClause
{
    /// <summary>0 = 主句；>0 = 从句或并列分句。</summary>
    public required int Index { get; init; }
    /// <summary>主句 / 宾语从句 / 定语从句 / 状语从句 / 并列分句 / 口语碎片。</summary>
    public required string Kind { get; init; }
    /// <summary>引导词，如 that / which / because / and；无则为「—」。</summary>
    public string Introducer { get; set; } = "—";
    /// <summary>该分句在整句中的原文。</summary>
    public string Text { get; set; } = "";
    /// <summary>该分句自己的句型判定（主谓宾 / 主系表 …）。</summary>
    public string StructureType { get; set; } = "未能判断";
    public string StructureNote { get; set; } = "";
    /// <summary>槽位序列，如 SUBJ+V+OBJ。</summary>
    public string Slots { get; set; } = "";
    /// <summary>该分句涉及的词在 Tokens 里的索引。</summary>
    public List<int> TokenIndices { get; init; } = new();
    public bool IsSubordinate => Kind.Contains("从句");
}

/// <summary>一次句法分析的完整结果。</summary>
public sealed class SyntaxReport
{
    public required string Sentence { get; init; }
    public List<SyntaxToken> Tokens { get; set; } = new();
    /// <summary>分句列表。简单句只有一条 Index=0 的主句。</summary>
    public List<SyntaxClause> Clauses { get; init; } = new();
    public List<RuleHit> RuleHits { get; init; } = new();
    public List<SyntaxIssue> Issues { get; init; } = new();
    public string StructureType { get; set; } = "未能判断";
    public string StructureNote { get; set; } = "";
    public string PatternId { get; set; } = "";
    /// <summary>0–100 的粗粒度置信度，用于界面提示，不是概率模型。</summary>
    public int Confidence { get; set; }

    public int ProblemCount => Tokens.Count(t => t.IsProblem);
    public int ClauseCount => Math.Max(1, Clauses.Count);
    public string SummaryLine =>
        $"{Tokens.Count} 个词 · {ClauseCount} 个分句 · 命中 {RuleHits.Count} 条规则 · {ProblemCount} 处待确认";
}

/// <summary>四级词性表：只有「词 → 词性」，供成分分析在核心词表未命中时兜底。</summary>
public sealed class SyntaxLexiconFile
{
    [JsonPropertyName("note")] public string Note { get; set; } = "";
    [JsonPropertyName("words")] public Dictionary<string, List<string>> Words { get; set; } = new();
}

/// <summary>用户导入的补充词典（只描述词条，不含规则）。</summary>
public sealed class UserLexiconFile
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("words")] public List<UserLexiconEntry> Words { get; set; } = new();
}

public sealed class UserLexiconEntry
{
    [JsonPropertyName("w")] public string Word { get; set; } = "";
    [JsonPropertyName("p")] public List<string> Pos { get; set; } = new();
    [JsonPropertyName("i")] public string Phonetic { get; set; } = "";
    [JsonPropertyName("z")] public string Meaning { get; set; } = "";
}
