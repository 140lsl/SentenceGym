using System.Text.Json.Serialization;

namespace SentenceGym;

/// <summary>核心词条：一条 = 一个可练的高频词。</summary>
public sealed class CoreWord
{
    [JsonPropertyName("w")] public string Word { get; set; } = "";
    [JsonPropertyName("i")] public string Phonetic { get; set; } = "";
    [JsonPropertyName("p")] public string PartOfSpeech { get; set; } = "";
    [JsonPropertyName("z")] public string Meaning { get; set; } = "";
    [JsonPropertyName("e")] public string Example { get; set; } = "";
    [JsonPropertyName("ez")] public string ExampleZh { get; set; } = "";
    [JsonPropertyName("b")] public int Band { get; set; } = 1;

    /// <summary>
    /// 四级词表里的序号（1..3739），0 表示不属于四级。
    /// 四级全量词表里有一部分词已经收在高频词档里，为避免同一个词有两个记忆键，
    /// 加载时会把序号回填到最早那一档的原词条上，而不是重复收录。
    /// </summary>
    [JsonPropertyName("r")] public int Cet4Rank { get; set; }

    /// <summary>跨卡组唯一的记忆键，避免与句子 ID 冲突。</summary>
    [JsonIgnore] public string Id => $"w{Band}:{Word.ToLowerInvariant()}";

    /// <summary>该词在例句里的实际形态（可能是 works / happened / studying）；出题答案用它，语法才对得上。</summary>
    [JsonIgnore] public string AnswerForm { get; set; } = "";

    /// <summary>形态类型：base / s / ed / ing。干扰项要挑同形态类型的词，否则一眼就能排除。</summary>
    [JsonIgnore] public string FormType { get; set; } = "base";

    [JsonIgnore] public string PhoneticLine => string.Join("  ", new[] { Phonetic, PartOfSpeech }.Where(s => !string.IsNullOrWhiteSpace(s)));
}

/// <summary>一个频率梯队（300 / 700 / 2000 词的梯队口径）。</summary>
public sealed class WordBandFile
{
    [JsonPropertyName("band")] public int Band { get; set; }
    [JsonPropertyName("label")] public string Label { get; set; } = "";
    [JsonPropertyName("note")] public string Note { get; set; } = "";
    [JsonPropertyName("words")] public List<CoreWord> Words { get; set; } = new();
}

public sealed class ConfusableItem
{
    [JsonPropertyName("w")] public string Word { get; set; } = "";
    [JsonPropertyName("z")] public string Difference { get; set; } = "";
    [JsonPropertyName("pat")] public string Pattern { get; set; } = "";
    [JsonPropertyName("e")] public string Example { get; set; } = "";
    [JsonPropertyName("ez")] public string ExampleZh { get; set; } = "";
}

public sealed class ConfusableQuiz
{
    [JsonPropertyName("stem")] public string Stem { get; set; } = "";
    [JsonPropertyName("zh")] public string Chinese { get; set; } = "";
    [JsonPropertyName("answer")] public string Answer { get; set; } = "";
    [JsonPropertyName("options")] public List<string> Options { get; set; } = new();
}

public sealed class ConfusableGroup
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("tip")] public string Tip { get; set; } = "";
    [JsonPropertyName("items")] public List<ConfusableItem> Items { get; set; } = new();
    [JsonPropertyName("quiz")] public ConfusableQuiz Quiz { get; set; } = new();

    /// <summary>按组内词的四级序号取最小值排序；越小越常见。</summary>
    public int Rank { get; set; } = 99999;
}

public sealed class ConfusableFile
{
    [JsonPropertyName("note")] public string Note { get; set; } = "";
    [JsonPropertyName("groups")] public List<ConfusableGroup> Groups { get; set; } = new();
}

/// <summary>词记忆状态：只记最少的信息，够用来排序和算掌握。</summary>
public sealed class WordMemory
{
    public int Seen { get; set; }
    public int Correct { get; set; }
    public int Level { get; set; }
    public int Lapses { get; set; }
    public double IntervalDays { get; set; }
    public double LastResponseSeconds { get; set; }
    public DateTime? LastSeen { get; set; }

    /// <summary>第一次在词卡学习页过过这个字（认识/不认识都算见过一次）。为空表示还没学过。</summary>
    public DateTime? IntroducedAt { get; set; }

    /// <summary>下次该复习的日期。按 Level 逐级拉长（1/2/4/7/15/30 天），和句子复习同一张表。</summary>
    public DateTime? DueDate { get; set; }
}

/// <summary>
/// 一张学习词卡：学习页只负责「看一遍」，不判对错，
/// 所以这里不带答案、不带挖空，只带讲解需要的字段。
/// </summary>
public sealed class LearnCard
{
    public required string Key { get; init; }
    public required string Word { get; init; }
    public required string Phonetic { get; init; }
    public required string PartOfSpeech { get; init; }
    public required string Meaning { get; init; }
    public required string Example { get; init; }
    public required string ExampleZh { get; init; }
    public required string Tag { get; init; }

    /// <summary>构词拆解，如 `un- 不 + happy 快乐`；拆不出来时为空字符串。</summary>
    public string Morphology { get; init; } = "";

    public bool Introduced { get; init; }
    public bool HasExample => !string.IsNullOrWhiteSpace(Example);
    public bool HasMorphology => !string.IsNullOrWhiteSpace(Morphology);
}

/// <summary>
/// 一道「词题」：交给句子练习引擎按「一词一句」流程练——
/// 看中文释义拼出单词，答案页显示大字词卡（音标 + 彩色词性下划线 + 中文）。
/// Key 就是词账键，课程与高频词共用同一份记忆数据。
/// </summary>
public sealed class WordPracticeItem
{
    public required string Key { get; init; }
    public required string Word { get; init; }
    public required string Chinese { get; init; }
    public string Phonetic { get; init; } = "";
    public string PartOfSpeech { get; init; } = "";
    public string Example { get; init; } = "";
    public string ExampleZh { get; init; } = "";
    public string Grammar { get; init; } = "";
    public string Tag { get; init; } = "高频词";

    // ---- 句子语境（句学词的显示层：题干是整句，考点只挖一个词）----

    /// <summary>题干整句：目标词位置已挖空的英文句子。</summary>
    public string SentenceBlank { get; init; } = "";

    /// <summary>整句原貌（答案页展示 + 朗读用）。</summary>
    public string SentenceFull { get; init; } = "";

    /// <summary>整句中文。空则退回单词释义。</summary>
    public string SentenceZh { get; init; } = "";

    /// <summary>同一句里能顺带收下的其他词，形如「bus 公共汽车　late 晚的」。</summary>
    public string PeersLine { get; init; } = "";

    /// <summary>这个句子能抓到几个词库词条（含目标词）。</summary>
    public int PeerCount { get; init; }

    /// <summary>同一个词在别处还能出现的句子（最多 2 条），答案页用来「再见一次」。</summary>
    public List<SentenceRef> MoreSentences { get; init; } = new();

    /// <summary>这个词在索引里能复现的句子总数。</summary>
    public int SentencePool { get; init; }

    public bool HasSentence => !string.IsNullOrWhiteSpace(SentenceBlank) && !string.IsNullOrWhiteSpace(SentenceFull);
}

/// <summary>一道词题（核心词填空 或 易混词辨析）。</summary>
public sealed class WordQuiz
{
    public required string Key { get; init; }
    public required string Kind { get; init; }
    public required string Tag { get; init; }
    public required string Prompt { get; init; }
    public required string ChineseHint { get; init; }
    public required string Answer { get; init; }
    public required List<string> Options { get; init; }
    public required string Explain { get; init; }
    public required string ExampleLine { get; init; }

    public bool IsPair => Kind == "pair";
}

/// <summary>梯队进度，供界面绑定。</summary>
public sealed class BandProgressItem
{
    public required int Band { get; init; }
    public required string Label { get; init; }
    public required string Note { get; init; }
    public required string CoverageHint { get; init; }
    public required int Learned { get; init; }
    public required int Total { get; init; }
    public required double Percent { get; init; }
    public string ProgressText => $"已掌握 {Learned} / {Total} 词";
}
