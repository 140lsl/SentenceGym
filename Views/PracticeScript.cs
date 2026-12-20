namespace SentenceGym.Views;

/// <summary>
/// 一段式练习脚本：同一局里逐题切换题型，用来做「今天 10 分钟」这种串起来的流程。
/// 到期 → 错题 → 裸说，每段只换题型和提示，不弹选择、不跳页。
/// </summary>
public sealed class PracticeScript
{
    public List<SentenceItem> Sentences { get; } = new();
    public List<PracticeKind> Kinds { get; } = new();
    public List<string> Stages { get; } = new();

    /// <summary>每题来自哪个卡组。10 分钟会把到期、错题、巩固混在一局，记账要按各自卡组走。</summary>
    public List<Deck?> Decks { get; } = new();

    public Deck? Deck { get; set; }

    public int Count => Sentences.Count;

    public void Add(SentenceItem sentence, PracticeKind kind, string stage, Deck? deck = null)
    {
        if (Sentences.Any(s => string.Equals(s.Id, sentence.Id, StringComparison.OrdinalIgnoreCase))) return;
        Sentences.Add(sentence);
        Kinds.Add(kind);
        Stages.Add(stage);
        Decks.Add(deck);
    }
}
