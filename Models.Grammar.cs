namespace SentenceGym;

/// <summary>语法微课：一节课只讲一个规则，配场景钩子、三步拆解、三个例句、正误对比和即时检查。</summary>
public sealed class GrammarLesson
{
    public string Id { get; set; } = "";
    public int Number { get; set; }
    public string Title { get; set; } = "";
    public string Focus { get; set; } = "";
    public string Group { get; set; } = "句子骨架";
    public string Intro { get; set; } = "";
    public string Hook { get; set; } = "";
    public string Outcome { get; set; } = "";
    public string Rule { get; set; } = "";
    public string Tip { get; set; } = "";
    public string Mnemonic { get; set; } = "";
    public List<GrammarStep> Steps { get; set; } = new();
    public GrammarContrast? Contrast { get; set; }
    public List<GrammarExample> Examples { get; set; } = new();
    public List<GrammarCheck> Checks { get; set; } = new();
    public string DrillPrompt { get; set; } = "";
    public string DrillModel { get; set; } = "";
}

public sealed class GrammarStep
{
    public string Label { get; set; } = "";
    public string Text { get; set; } = "";
}

public sealed class GrammarContrast
{
    public string Wrong { get; set; } = "";
    public string Right { get; set; } = "";
    public string Why { get; set; } = "";
}

/// <summary>微课例句：按成分切好，界面用彩色小卡标出主谓宾 / 修饰语。</summary>
public sealed class GrammarExample
{
    public string English { get; set; } = "";
    public string Chinese { get; set; } = "";
    public string Note { get; set; } = "";
    public List<GrammarPart> Parts { get; set; } = new();
}

public sealed class GrammarPart
{
    public string Text { get; set; } = "";
    public string Role { get; set; } = "";
}

/// <summary>学完规则后的即时检查，不混进句子记忆。</summary>
public sealed class GrammarCheck
{
    public string Prompt { get; set; } = "";
    public List<string> Options { get; set; } = new();
    public int AnswerIndex { get; set; }
    public string Explain { get; set; } = "";
}

/// <summary>语法微课进度：按课记录完成与检查正确数。</summary>
public sealed class GrammarProgress
{
    public bool Completed { get; set; }
    public int Correct { get; set; }
    public int Total { get; set; }
    public DateTime? LastAt { get; set; }
}

/// <summary>语法刷题：只记刷题次数、连对、今日量和错题回炉队列，不占句子复习记忆。</summary>
public sealed class GrammarDrillProgress
{
    /// <summary>每日目标：30 题。只作为目标提示，不做强制中断。</summary>
    public const int DailyGoal = 30;

    public int Total { get; set; }
    public int Correct { get; set; }
    public int CurrentStreak { get; set; }
    public int BestStreak { get; set; }
    public int TodayCount { get; set; }
    public DateTime? Today { get; set; }
    public DateTime? LastAt { get; set; }
    /// <summary>错题队列：题 ID -> 错了几次、回炉清了几次。</summary>
    public Dictionary<string, GrammarDrillMistake> Mistakes { get; set; } = new();
    /// <summary>按课记录刷题正确率，用于弱点地图和智能抽题。</summary>
    public Dictionary<string, GrammarLessonStat> LessonStats { get; set; } = new();

    public double Accuracy => Total == 0 ? 0 : Correct * 100.0 / Total;
}

/// <summary>一节课的刷题统计：只记练了多少、对多少，不参与课程完成。</summary>
public sealed class GrammarLessonStat
{
    public int Attempts { get; set; }
    public int Correct { get; set; }
    public DateTime? LastAt { get; set; }
    public string LastSentence { get; set; } = "";
    public DateTime? LastSentenceAt { get; set; }

    public double Accuracy => Attempts == 0 ? 0 : Correct * 100.0 / Attempts;
}

/// <summary>一道错题的少量状态：连续回炉答对两次才移出队列。</summary>
public sealed class GrammarDrillMistake
{
    public int Misses { get; set; }
    public int Clears { get; set; }
    public DateTime? LastWrongAt { get; set; }
    public DateTime? LastClearAt { get; set; }
    public DateTime? DueAt { get; set; }
}

/// <summary>开口练：自己先说，再看原句。只记完成和“说顺了”，不做语音识别。</summary>
public sealed class GrammarSpeakProgress
{
    public int Total { get; set; }
    public int Smooth { get; set; }
    public int TodayCount { get; set; }
    public DateTime? Today { get; set; }
    public DateTime? LastAt { get; set; }

    public double SmoothRate => Total == 0 ? 0 : Smooth * 100.0 / Total;
}

/// <summary>一道语法刷题：一句话 + 一个问题 + 三个选项，答完只解释这一点。</summary>
public sealed class GrammarDrillItem
{
    public string Id { get; init; } = "";
    public string LessonId { get; init; } = "";
    public int LessonNumber { get; init; }
    public string LessonTitle { get; init; } = "";
    public string Kind { get; init; } = "";
    public int Difficulty { get; init; } = 1;
    public string Sentence { get; init; } = "";
    public string Chinese { get; init; } = "";
    public string Prompt { get; init; } = "";
    public List<string> Options { get; init; } = new();
    public int AnswerIndex { get; init; }
    public string Explain { get; init; } = "";
}
