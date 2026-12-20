using System;
using System.Collections.Generic;
using System.Linq;

namespace SentenceGym.Services;

/// <summary>主线的一段：一段只指向一门课，取这门课最前面的 2 个 50 句站。</summary>
public sealed record MainlineStage(string Key, string Title, string Hint, string DeckId);

/// <summary>段末检查：从一站 50 句里抽 10 句，答对 8 句过站。</summary>
public sealed record StationCheckContext(Deck SourceDeck, int StageIndex, int StationIndex, int ScoreToPass);

/// <summary>一次段末检查的临时卡组与来源信息。</summary>
public sealed record StationCheckSession(Deck CheckDeck, StationCheckContext Context);

/// <summary>当前该练的一站。Seen 是本课曝光数，Check 是段末检查结果。</summary>
public sealed record MainlineStation(
    Deck Deck,
    int StageIndex,
    int StageCount,
    int StationIndex,
    int Seen,
    int Correct,
    StationCheckResult? Check,
    int Total)
{
    public bool CheckPassed => Check?.Passed == true;
    public bool NeedsCheck => Seen >= MainlineService.PassSeen && !CheckPassed;

    /// <summary>旧版 40/50 口径留下“见过 50、答对不足 40”的站，直接给补考入口。</summary>
    public bool LegacyMakeup => NeedsCheck && CheckAttempts == 0
                                && Correct < MainlineService.LegacyCorrectFloor;

    public int LastCheckScore => Check?.LastScore ?? 0;
    public int CheckAttempts => Check?.Attempts ?? 0;
}

/// <summary>
/// 一条能走完的主线：7 段 × 2 站 × 50 句，共 700 句。
/// 一站先见完 50 句，再做 10 题段末检查；答对 8 题才算过站。
/// 课程库里的完整 300 句仍然随时可练。
/// </summary>
public static class MainlineService
{
    public const int StationSize = 50;
    public const int StationCount = 2;
    public const int PassSeen = StationSize;
    public const int CheckSize = 10;
    public const int PassCheckScore = 8;

    /// <summary>旧版“答对覆盖 40/50”的门槛，只用于识别旧进度并给补考标签，不参与判定。</summary>
    public const int LegacyCorrectFloor = 40;
    public const int TotalSentences = 700; // 7 段 × 2 站 × 50 句

    public static readonly IReadOnlyList<MainlineStage> Stages = new[]
    {
        new MainlineStage("open", "先开口", "2–3 词短句，把最熟的词先说顺", "easy-01"),
        new MainlineStage("around", "身边事物", "this/that、颜色、数字和 on/in/under", "basics-01-things"),
        new MainlineStage("ask", "学会提问", "用 do/does/be 开头，主动问一句", "starter-03-questions"),
        new MainlineStage("food", "点餐与结账", "点单、口味、结账，一次走完", "scene-food"),
        new MainlineStage("needs", "日常需求", "请人帮忙、提出需求、礼貌收尾", "chat-02-needs"),
        new MainlineStage("longer", "把话接长", "七词生活句，从短句走到完整描述", "extra-05-seven-say"),
        new MainlineStage("exam", "考试收口", "四六级高频句，收口到长句", "exam-cet")
    };

    public static bool IsMainline(Deck? deck) =>
        deck != null && Stages.Any(stage => string.Equals(stage.DeckId, deck.Id, StringComparison.Ordinal));

    public static MainlineStage? StageOf(Deck? deck)
    {
        if (deck == null) return null;
        return Stages.FirstOrDefault(stage => string.Equals(stage.DeckId, deck.Id, StringComparison.Ordinal));
    }

    /// <summary>全部段的两站都见完 50 句并通过段末检查。</summary>
    public static bool IsComplete => Stages.All(stage =>
    {
        Deck? deck = DeckFor(stage);
        return deck != null && Enumerable.Range(0, StationCount)
            .All(stationIndex => SeenIn(deck, stationIndex) >= PassSeen
                              && CheckPassed(deck, stationIndex));
    });

    public static MainlineStation? CurrentStation()
    {
        for (int stageIndex = 0; stageIndex < Stages.Count; stageIndex++)
        {
            Deck? deck = DeckFor(Stages[stageIndex]);
            if (deck == null) continue;
            for (int station = 0; station < StationCount; station++)
            {
                int seen = SeenIn(deck, station);
                bool passed = CheckPassed(deck, station);
                if (seen < PassSeen || !passed)
                    return new MainlineStation(deck, stageIndex, Stages.Count, station, seen, CorrectIn(deck, station),
                        DataStore.GetStationCheck(deck.Id, station), StationSize);
            }
        }
        return null;
    }

    /// <summary>这门课目前该练哪一站；不是主线课或两站都过了返回 null。</summary>
    public static int? CurrentStationIndex(Deck? deck)
    {
        if (deck == null || !IsMainline(deck)) return null;
        for (int station = 0; station < StationCount; station++)
        {
            if (SeenIn(deck, station) < PassSeen || !CheckPassed(deck, station))
                return station;
        }
        return null;
    }

    /// <summary>这门课当前站是否已经见完 50 句、等着做段末检查。</summary>
    public static bool NeedsCheck(Deck? deck)
    {
        int? station = CurrentStationIndex(deck);
        return station != null && deck != null
            && SeenIn(deck, station.Value) >= PassSeen
            && !CheckPassed(deck, station.Value);
    }

    /// <summary>按指定站取这门课的进度，不要求它是全主线当前站。</summary>
    public static MainlineStation? StationFor(Deck? deck, int stationIndex)
    {
        MainlineStage? stage = StageOf(deck);
        if (deck == null || stage == null || stationIndex < 0 || stationIndex >= StationCount) return null;
        int stageIndex = Stages.ToList().IndexOf(stage);
        return new MainlineStation(deck, stageIndex, Stages.Count, stationIndex,
            SeenIn(deck, stationIndex), CorrectIn(deck, stationIndex),
            DataStore.GetStationCheck(deck.Id, stationIndex), StationSize);
    }

    /// <summary>生成一次段末检查：当前站随机 10 句，答对 8 句过站。</summary>
    public static StationCheckSession? BuildCheckSession(Deck? deck)
    {
        int? station = CurrentStationIndex(deck);
        if (deck == null || station == null || SeenIn(deck, station.Value) < PassSeen) return null;
        if (CheckPassed(deck, station.Value)) return null;

        List<SentenceItem> selected = deck.Sentences
            .Skip(station.Value * StationSize)
            .Take(StationSize)
            .OrderBy(_ => Random.Shared.Next())
            .Take(CheckSize)
            .ToList();
        if (selected.Count < CheckSize) return null;

        MainlineStage? stage = StageOf(deck);
        Deck checkDeck = new()
        {
            Id = $"check-{deck.Id}-{station.Value}",
            Title = $"段末检查 · {stage?.Title ?? deck.Title} · 第 {station.Value + 1} 站",
            Subtitle = $"{CheckSize} 题随机抽测，答对 {PassCheckScore} 题过站",
            Level = deck.Level,
            AccentKey = deck.AccentKey,
            IsCustom = true,
            Sentences = selected
        };
        return new StationCheckSession(checkDeck,
            new StationCheckContext(deck, stage == null ? 0 : Stages.ToList().IndexOf(stage), station.Value, PassCheckScore));
    }

    /// <summary>
    /// 主线课的一组 8 句只从“当前这一站”里取，优先取还没答对过、且上次检查错的句子。
    /// 这样 50 句见完但还没过站时，继续练的是这一站里真正不熟的句子。
    /// </summary>
    public static List<SentenceItem> BuildStationSession(Deck deck, int count = 8)
    {
        int? station = CurrentStationIndex(deck);
        if (station == null) return DataStore.BuildDeckSession(deck, count);

        List<SentenceItem> pool = deck.Sentences
            .Skip(station.Value * StationSize)
            .Take(StationSize)
            .ToList();
        StationCheckResult? check = DataStore.GetStationCheck(deck.Id, station.Value);
        var wrongIds = check?.WrongIds ?? new List<string>();

        var weak = pool
            .Where(sentence => wrongIds.Contains(sentence.Id)
                               || !DataStore.Data.Memory.TryGetValue(sentence.Id, out SentenceMemory? memory)
                               || memory.Correct == 0)
            .ToList();
        if (weak.Count >= count) return weak.Take(count).ToList();

        var rest = pool.Where(sentence => !weak.Contains(sentence)).ToList();
        return weak.Concat(rest).Take(count).ToList();
    }

    /// <summary>这一组练完，下一组该开哪门课；本段两站都过检查就切下一段，否则仍在本段。</summary>
    public static Deck? NextDeckFor(Deck? deck)
    {
        MainlineStage? stage = StageOf(deck);
        if (stage == null || deck == null) return deck;

        int stageIndex = Stages.ToList().IndexOf(stage);
        bool stageComplete = Enumerable.Range(0, StationCount)
            .All(station => SeenIn(deck, station) >= PassSeen
                         && CheckPassed(deck, station));
        if (!stageComplete) return deck;

        for (int i = stageIndex + 1; i < Stages.Count; i++)
        {
            Deck? next = DeckFor(Stages[i]);
            if (next != null) return next;
        }
        return null;
    }

    private static Deck? DeckFor(MainlineStage stage) =>
        DataStore.AllDecks.FirstOrDefault(deck => string.Equals(deck.Id, stage.DeckId, StringComparison.Ordinal));

    private static bool CheckPassed(Deck deck, int station) =>
        DataStore.GetStationCheck(deck.Id, station)?.Passed == true;

    private static int SeenIn(Deck deck, int station)
    {
        HashSet<string>? seen = DataStore.Data.DeckSeen.TryGetValue(deck.Id, out HashSet<string>? value)
            ? value
            : null;
        if (seen == null) return 0;

        return deck.Sentences
            .Skip(station * StationSize)
            .Take(StationSize)
            .Count(sentence => seen.Contains(sentence.Id));
    }

    private static int CorrectIn(Deck deck, int station) =>
        deck.Sentences
            .Skip(station * StationSize)
            .Take(StationSize)
            .Count(sentence => DataStore.Data.Memory.TryGetValue(sentence.Id, out SentenceMemory? memory)
                               && memory.Correct > 0);
}
