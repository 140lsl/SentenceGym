namespace SentenceGym;

using System.Windows.Media;

/// <summary>
/// 统一错题本的一条账：句子、单词、语法共用同一张表。
/// 只记复习需要的字段，题面/答案在首次出错时留档，后续答对不清掉历史。
/// </summary>
public sealed class MistakeRecord
{
    /// <summary>sentence / word / grammar。</summary>
    public string Kind { get; set; } = "sentence";
    public string ItemId { get; set; } = "";
    public string CourseId { get; set; } = "";
    public string CourseTitle { get; set; } = "";
    public string Prompt { get; set; } = "";
    public string Answer { get; set; } = "";
    public string Reason { get; set; } = "";

    public int WrongCount { get; set; }
    public int CorrectStreak { get; set; }
    public bool Resolved { get; set; }

    /// <summary>下一次该回来重练/回访的时间；已清账的记录默认为 30 天后回访。</summary>
    public DateTime? DueAt { get; set; }

    /// <summary>从旧版迁移过来的估算记录，展示时标注“历史约”，不冒充精确次数。</summary>
    public bool IsLegacy { get; set; }

    public DateTime? FirstWrongAt { get; set; }
    public DateTime? LastWrongAt { get; set; }
    public DateTime? LastSeenAt { get; set; }

    public bool IsOpen => !Resolved;
}

/// <summary>错题本列表的一行，交给 ItemsControl 绑定；KindBrush 由界面层给。</summary>
public sealed class MistakeRowItem
{
    public required MistakeRecord Record { get; init; }
    public required string KindLabel { get; init; }
    public required Brush KindBrush { get; init; }
    public required string Prompt { get; init; }
    public required string Answer { get; init; }
    public required string Meta { get; init; }
    public required string ReasonLabel { get; init; }
    public required string CountLabel { get; init; }
}

