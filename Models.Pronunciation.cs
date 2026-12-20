namespace SentenceGym;

/// <summary>发音专项的一节课：一组对比音、口型提示和节奏句。</summary>
public sealed class PronunciationLesson
{
    public string Id { get; set; } = "";
    public int Number { get; set; }
    public string Title { get; set; } = "";
    public string Focus { get; set; } = "";
    public string Group { get; set; } = "元音";
    public string Tip { get; set; } = "";
    /// <summary>为 false 时跳过听辨题，直接进跟读（用于重音、连读、语调课）。</summary>
    public bool DoQuiz { get; set; } = true;
    public List<PronunciationPair> Pairs { get; set; } = new();
    public List<PronunciationSentence> Sentences { get; set; } = new();
}

/// <summary>一组最小对立词或同一词的重音变体。</summary>
public sealed class PronunciationPair
{
    public string A { get; set; } = "";
    public string B { get; set; } = "";
    public string IpaA { get; set; } = "";
    public string IpaB { get; set; } = "";
    public string MeaningA { get; set; } = "";
    public string MeaningB { get; set; } = "";
    public string Note { get; set; } = "";
}

/// <summary>跟读句：StressWords 里的词在界面上加粗，提示句子重音。</summary>
public sealed class PronunciationSentence
{
    public string English { get; set; } = "";
    public string Chinese { get; set; } = "";
    public string Tip { get; set; } = "";
    public List<string> StressWords { get; set; } = new();
}

/// <summary>发音专项进度：按课记录，不混进句子记忆。</summary>
public sealed class PronunciationProgress
{
    public bool Completed { get; set; }
    public int Attempts { get; set; }
    public int Correct { get; set; }
    public int QuizTotal { get; set; }
    public DateTime? LastAt { get; set; }
}
