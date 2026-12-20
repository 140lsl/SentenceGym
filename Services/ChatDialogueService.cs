using System;
using System.Collections.Generic;
using System.Linq;
using SentenceGym.Services;

namespace SentenceGym;

/// <summary>一轮对话：对方先说一句，你接一句。</summary>
public sealed class ChatRound
{
    public required SentenceItem Partner { get; init; }
    public required SentenceItem Mine { get; init; }
}

/// <summary>固定三轮对话：一个场景、三问三答，走完就算一段完整对话。</summary>
public sealed class ChatDialogue
{
    public required string DeckId { get; init; }
    public required string Title { get; init; }
    public required string Scene { get; init; }
    public required List<ChatRound> Rounds { get; init; }
    public required string CourseTitle { get; init; }
}

/// <summary>
/// 从现成的聊天课里拼一段真正能走完的对话。
/// 聊天课本身是单句队列，这里不改内容，只挑“问句 + 紧接着的回答”做三轮，
/// 保证三句问话在同一段场景里，不是把五个场景各抽一句硬凑。
/// </summary>
public static class ChatDialogueService
{
    private static readonly string[] ChatDeckIds =
    {
        "chat-01-hello", "chat-02-needs", "chat-03-smalltalk", "chat-04-repair", "chat-05-life"
    };

    public static ChatDialogue? Build(int rounds = 3)
    {
        List<Deck> decks = DataStore.AllDecks
            .Where(deck => ChatDeckIds.Contains(deck.Id, StringComparer.OrdinalIgnoreCase))
            .ToList();
        if (decks.Count == 0) return null;

        // 随机挑场景，但必须真的能凑够三轮，凑不够就换下一个。
        foreach (Deck deck in decks.OrderBy(_ => Random.Shared.Next()))
        {
            ChatDialogue? dialogue = TryBuildFrom(deck, rounds);
            if (dialogue != null) return dialogue;
        }
        return null;
    }

    private static ChatDialogue? TryBuildFrom(Deck deck, int rounds)
    {
        List<SentenceItem> sentences = deck.Sentences;

        // 先把所有「问句 + 真回答」的配对找出来。
        // 只按“下一句”硬配会撞上连续两个问句（聊天课里有这种近似句），
        // 于是出现“你吃过牛肉吗 → 你吃过鱼吗”这种假对话。
        var pairs = new List<(int Index, ChatRound Round)>();
        for (int i = 0; i < sentences.Count - 1; i++)
        {
            if (!IsQuestion(sentences[i])) continue;
            int replyIndex = -1;
            for (int step = 1; step <= 2 && i + step < sentences.Count; step++)
            {
                if (IsReplyTo(sentences[i], sentences[i + step]))
                {
                    replyIndex = i + step;
                    break;
                }
            }
            if (replyIndex < 0) continue;
            pairs.Add((i, new ChatRound { Partner = sentences[i], Mine = sentences[replyIndex] }));
        }
        if (pairs.Count < rounds) return null;

        // 从随机一对起，往后连取三轮，跨度不超过 16 句，保证还在同一话题里。
        int startAt = Random.Shared.Next(0, Math.Max(1, pairs.Count - rounds + 1));
        for (int attempt = 0; attempt < 6; attempt++)
        {
            var picks = new List<ChatRound>();
            int firstIndex = pairs[(startAt + attempt) % pairs.Count].Index;
            foreach ((int Index, ChatRound Round) pair in pairs)
            {
                if (pair.Index < firstIndex) continue;
                if (picks.Count == 0) { picks.Add(pair.Round); continue; }
                if (pair.Index - firstIndex > 16) break;
                picks.Add(pair.Round);
                if (picks.Count == rounds) break;
            }
            if (picks.Count < rounds) continue;

            return new ChatDialogue
            {
                DeckId = deck.Id,
                Title = deck.Title,
                Scene = string.IsNullOrWhiteSpace(deck.Subtitle) ? deck.Title : deck.Subtitle,
                Rounds = picks,
                CourseTitle = $"{deck.Title} · 三轮对话"
            };
        }
        return null;
    }

    private static bool IsQuestion(SentenceItem sentence) =>
        sentence.English.TrimEnd().EndsWith("?", StringComparison.Ordinal);

    /// <summary>回答得像是真的在接这句话：不是问句，且要么复用了问句里的实词，要么是个短回应。</summary>
    private static bool IsReplyTo(SentenceItem question, SentenceItem candidate)
    {
        if (IsQuestion(candidate)) return false;
        string reply = candidate.English.Trim();
        if (reply.Length == 0) return false;

        int words = reply.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        if (words <= 6) return true;

        List<string> questionWords = FreeTranslation.Tokens(question.English)
            .Where(token => token.Length > 2)
            .ToList();
        HashSet<string> replyWords = FreeTranslation.Tokens(reply).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return questionWords.Any(replyWords.Contains);
    }
}
