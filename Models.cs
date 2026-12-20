using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace SentenceGym;

public sealed class SentenceItem
{
    public string Id { get; set; } = "";
    public string English { get; set; } = "";
    public string Chinese { get; set; } = "";
    public string Hint { get; set; } = "";

    /// <summary>每日新闻句的来源；普通课程为空。新闻课只提供英文原句，不伪造中文翻译。</summary>
    public string SourceName { get; set; } = "";
    public string SourceUrl { get; set; } = "";
    public string SourceTitle { get; set; } = "";

    [JsonIgnore]
    public bool IsNews => !string.IsNullOrWhiteSpace(SourceName);

    /// <summary>逐词信息：音标/词性/释义/语法点。为空时按 English 自动拆分（兼容旧数据）。</summary>
    public List<WordToken> Words { get; set; } = new();

    [JsonIgnore]
    public IReadOnlyList<string> Tokens => English
        .Trim()
        .Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>取得逐词信息；无内置音标时用通用词典自动填充，保证任何句子都能逐词练。</summary>
    public IReadOnlyList<WordToken> GetWords()
    {
        if (Words.Count > 0) return Words;
        if (_derivedWords == null)
        {
            _derivedWords = Tokens.Select(t =>
            {
                var detail = Lexicon.GetDetail(t);
                return new WordToken
                {
                    Text = t,
                    Phonetic = detail.Phonetic,
                    PartOfSpeech = detail.PartOfSpeech,
                    Meaning = detail.Meaning,
                    Grammar = Lexicon.GetGrammar(t)
                };
            }).ToList();
        }
        return _derivedWords;
    }

    private List<WordToken>? _derivedWords;
}

/// <summary>单个词条的展示与作答信息。</summary>
public sealed class WordToken
{
    public string Text { get; set; } = "";
    public string Phonetic { get; set; } = "";
    public string PartOfSpeech { get; set; } = "";
    public string Meaning { get; set; } = "";
    public string Grammar { get; set; } = "";

    [JsonIgnore]
    public string DetailLine => string.Join("  ", new[] { PartOfSpeech, Meaning }.Where(s => !string.IsNullOrWhiteSpace(s)));

    [JsonIgnore]
    public bool HasDetail => !string.IsNullOrWhiteSpace(Phonetic) || !string.IsNullOrWhiteSpace(DetailLine);
}

public sealed class Deck
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Subtitle { get; set; } = "";
    public string Level { get; set; } = "A1";
    public string AccentKey { get; set; } = "lime";
    public List<SentenceItem> Sentences { get; set; } = new();
    public bool IsCustom { get; set; }

    [JsonIgnore]
    public bool IsNews => Id.StartsWith("news-", StringComparison.OrdinalIgnoreCase);

    [JsonIgnore]
    public Brush AccentBrush => Palette.For(AccentKey);

    [JsonIgnore]
    public string CountLabel => $"{Sentences.Count} 句";
}

public sealed class SentenceMemory
{
    public int Level { get; set; }
    public int Seen { get; set; }
    public int Correct { get; set; }
    public int Lapses { get; set; }
    public double IntervalDays { get; set; }
    public double LastResponseSeconds { get; set; }
    public DateTime? DueDate { get; set; }
    public DateTime? LastSeen { get; set; }
}

/// <summary>一站段末检查的结果：10 题里答对几题，错题是哪些，是否过站。</summary>
public sealed class StationCheckResult
{
    public int Attempts { get; set; }
    public int LastScore { get; set; }
    public int BestScore { get; set; }
    public bool Passed { get; set; }
    public DateTime? LastAt { get; set; }
    public List<string> WrongIds { get; set; } = new();
}

public sealed class DayRecord
{
    public string Date { get; set; } = "";
    public int Count { get; set; }
    public int Xp { get; set; }
    public int Correct { get; set; }
    public int Total { get; set; }
}

public sealed class AppData
{
    public string LearnerName { get; set; } = "同学";
    public int TotalXp { get; set; }
    public int StreakDays { get; set; }
    public DateTime? LastStudyDate { get; set; }
    public DateTime? LastRestDate { get; set; }
    public int DailyGoal { get; set; } = 8;
    public DateTime GoalDate { get; set; } = DateTime.Today;
    public int TodaySentences { get; set; }
    /// <summary>今天有几句话是「没点答案、第一次就说对」的——这是真正盯的那个数。</summary>
    public int TodayBareSentences { get; set; }
    /// <summary>裸说的按天账本：yyyy-MM-dd -> 当天裸说句数。只留最近 120 天。</summary>
    public Dictionary<string, int> BareHistory { get; set; } = new();
    /// <summary>开口验收自评：顺 / 卡。只用来告诉自己「敢不敢开口」，不做识别。</summary>
    public int TodaySaySmooth { get; set; }
    public int TodaySayStuck { get; set; }
    public string? LastDeckId { get; set; }
    public Dictionary<string, SentenceMemory> Memory { get; set; } = new();
    /// <summary>卡组曝光账本：deckId -> 在这门课里实际练过的句键。卡组进度只看它，避免把别的课学过的句子算进来。</summary>
    public Dictionary<string, HashSet<string>> DeckSeen { get; set; } = new();
    /// <summary>旧版 state 只按句键记账，首次升级时用句子原来的归属卡组补一次曝光，之后不再回填。</summary>
    public bool DeckSeenMigrated { get; set; }
    /// <summary>段末检查账本：deckId:station -> 最近/最佳成绩与错题。</summary>
    public Dictionary<string, StationCheckResult> StationChecks { get; set; } = new();
    /// <summary>统一错题本：kind:itemId -> 句子/单词/语法错题。</summary>
    public Dictionary<string, MistakeRecord> Mistakes { get; set; } = new();
    /// <summary>首次升级时把旧句账/词账/语法账并进统一错题本，只做一次。</summary>
    public bool MistakesImported { get; set; }
    /// <summary>答案页笔记：句子 ID -> 用户笔记（仅存本机）。</summary>
    public Dictionary<string, string> Notes { get; set; } = new();
    /// <summary>核心词记忆：词键（w1:the / p:say-tell）-> 记忆状态。</summary>
    public Dictionary<string, WordMemory> Words { get; set; } = new();
    /// <summary>发音专项进度：课 ID -> 完成状态；不占句子复习记忆。</summary>
    public Dictionary<string, PronunciationProgress> Pronunciation { get; set; } = new();
    /// <summary>语法微课进度：课 ID -> 完成状态；不占句子复习记忆。</summary>
    public Dictionary<string, GrammarProgress> GrammarLessons { get; set; } = new();
    /// <summary>语法刷题统计：总题数、连对与今日量。</summary>
    public GrammarDrillProgress GrammarDrill { get; set; } = new();
    /// <summary>语法开口练：自己先说、再看原句；不占句子复习记忆。</summary>
    public GrammarSpeakProgress GrammarSpeak { get; set; } = new();
    public List<Deck> CustomDecks { get; set; } = new();
    public List<DayRecord> History { get; set; } = new();
}

/// <summary>入门课程的一课，供课程地图网格绑定。</summary>
public sealed class LessonCardItem
{
    public required int Number { get; init; }
    public required string BandLabel { get; init; }
    public required int Seen { get; init; }
    public required int Mastered { get; init; }
    public required int Total { get; init; }
    public required double Percent { get; init; }
    public required bool Complete { get; init; }
    public required bool Unlocked { get; init; }
    public required bool IsCurrent { get; init; }
    public required string StatusText { get; init; }
    public Brush AccentBrush { get; init; } = Palette.Lime;
    public Brush ForegroundBrush { get; init; } = Palette.Ink;
    public string NumberText => Number.ToString("00");
    public string ProgressText => $"{Mastered}/{Total} 已掌握";
}

public sealed class DeckCardItem
{
    public required Deck Deck { get; init; }
    public required int Learned { get; init; }
    public required int Total { get; init; }
    public required double Percent { get; init; }
    public SentenceItem? MatchedSentence { get; init; }
    public int MatchedCount { get; init; }
    public Brush AccentBrush => Deck.AccentBrush;
    public string ProgressText => $"已学 {Learned} / {Total} 句";
    public Visibility DeleteVisibility => Deck.IsCustom ? Visibility.Visible : Visibility.Collapsed;
    public Visibility CancelVisibility =>
        Learned > 0 && Learned < Total ? Visibility.Visible : Visibility.Collapsed;
    public string TypeLabel => Deck.IsCustom ? "我的课程" : Deck.IsNews ? "每日新闻" : "系统课程";
    public Visibility MatchVisibility => MatchedSentence is null ? Visibility.Collapsed : Visibility.Visible;
    public string MatchPreview => MatchedSentence is null
        ? ""
        : $"命中 {MatchedCount} 句 · {MatchedSentence.English}";
    public string ActionLabel => MatchedSentence is null ? "开始练习" : "练这一句";
}

/// <summary>课程库新闻区的文章卡：一篇长新闻，不是单条 8 句摘要。</summary>
public sealed class NewsArticleCardItem
{
    public required NewsArticle Article { get; init; }
    public required bool IsSaved { get; init; }
    public string Excerpt => Article.Summary.Length > 150
        ? Article.Summary[..150].TrimEnd() + "…"
        : Article.Summary;
    public string CountLabel => $"{Article.Sentences.Count} 句 · {Article.SourceName}";
    public Visibility SaveButtonVisibility => IsSaved ? Visibility.Collapsed : Visibility.Visible;
    public Visibility SavedLabelVisibility => IsSaved ? Visibility.Visible : Visibility.Collapsed;
}

public sealed class DuePreviewItem
{
    public required string English { get; init; }
    public required string Chinese { get; init; }
    public required string DeckTitle { get; init; }
}

public sealed class WeekBarItem
{
    public required string DayLabel { get; init; }
    public required int Count { get; init; }
    public required double BarHeight { get; init; }
    public Brush BarBrush { get; init; } = Palette.Lime;
    public Brush CountBrush { get; init; } = Palette.Ink;
    public Brush DayBrush { get; init; } = Palette.Muted;
}

public sealed class DeckProgressItem
{
    public required string Title { get; init; }
    public required string Detail { get; init; }
    public required double Percent { get; init; }
    public Brush AccentBrush { get; init; } = Palette.Lime;
}

public static class Palette
{
    public static readonly Brush Ink = Create("#17181A");
    public static readonly Brush Paper = Create("#F7F2E8");
    public static readonly Brush Card = Create("#FFFFFF");
    public static readonly Brush Lime = Create("#C9F26B");
    public static readonly Brush Coral = Create("#FF7A59");
    public static readonly Brush Sky = Create("#A8C8FF");
    public static readonly Brush Yellow = Create("#FFD86B");
    public static readonly Brush Purple = Create("#C8B6FF");
    public static readonly Brush Muted = Create("#6F6A60");
    public static readonly Brush Soft = Create("#E9E3D6");
    public static readonly Brush Success = Create("#2E9E5B");
    public static readonly Brush Danger = Create("#E5484D");
    public static readonly Brush White = Create("#FFFFFF");

    public static Brush Theme(string key, Brush fallback) =>
        System.Windows.Application.Current?.TryFindResource(key) as Brush ?? fallback;

    public static Brush For(string key) => key switch
    {
        "coral" => Coral,
        "sky" => Sky,
        "yellow" => Yellow,
        "purple" => Purple,
        "lime" => Lime,
        _ => Lime
    };

    /// <summary>词性配色：名词蓝、动词粉、形容词绿、副词紫、介词橙，其余灰。学习页与答案页共用。</summary>
    public static Brush PosColor(string pos)
    {
        string hex = pos.Contains("名词") ? "#4A7BD9"
                   : pos.Contains("动词") ? "#E0528A"
                   : pos.Contains("形容词") ? "#3FAE7B"
                   : pos.Contains("副词") ? "#9B6DD9"
                   : pos.Contains("介词") ? "#E8933B"
                   : "#9AA1AE";
        return Create(hex);
    }

    private static Brush Create(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)!);
        brush.Freeze();
        return brush;
    }
}

/// <summary>
/// 轻量通用音标词典：覆盖内置课程与高频词。查不到时返回空串（界面自动隐藏音标，不影响练习）。
/// 采用美式发音 IPA；词条集中维护，后续可随时扩充而无需改动课程数据。
/// </summary>
public static class Lexicon
{
    private static readonly Dictionary<string, string> Table = new(StringComparer.OrdinalIgnoreCase)
    {
        ["I"] = "/aɪ/", ["you"] = "/juː/", ["he"] = "/hiː/", ["she"] = "/ʃiː/", ["it"] = "/ɪt/",
        ["we"] = "/wiː/", ["they"] = "/ðeɪ/", ["me"] = "/miː/", ["him"] = "/hɪm/", ["her"] = "/hɜːr/",
        ["us"] = "/ʌs/", ["them"] = "/ðem/", ["my"] = "/maɪ/", ["your"] = "/jʊr/", ["our"] = "/aʊr/",
        ["their"] = "/ðer/", ["this"] = "/ðɪs/", ["that"] = "/ðæt/", ["these"] = "/ðiːz/", ["those"] = "/ðoʊz/",
        ["what"] = "/wʌt/", ["when"] = "/wen/", ["where"] = "/wer/", ["who"] = "/huː/", ["why"] = "/waɪ/",
        ["how"] = "/haʊ/", ["which"] = "/wɪtʃ/", ["can"] = "/kæn/", ["could"] = "/kʊd/", ["will"] = "/wɪl/",
        ["would"] = "/wʊd/", ["should"] = "/ʃʊd/", ["may"] = "/meɪ/", ["might"] = "/maɪt/", ["must"] = "/mʌst/",
        ["do"] = "/duː/", ["does"] = "/dʌz/", ["did"] = "/dɪd/", ["done"] = "/dʌn/", ["have"] = "/hæv/",
        ["has"] = "/hæz/", ["had"] = "/hæd/", ["be"] = "/biː/", ["am"] = "/æm/", ["is"] = "/ɪz/",
        ["are"] = "/ɑːr/", ["was"] = "/wʌz/", ["were"] = "/wɜːr/", ["been"] = "/bɪn/", ["get"] = "/ɡet/",
        ["got"] = "/ɡɑːt/", ["make"] = "/meɪk/", ["made"] = "/meɪd/", ["take"] = "/teɪk/", ["give"] = "/ɡɪv/",
        ["go"] = "/ɡoʊ/", ["going"] = "/ˈɡoʊɪŋ/", ["come"] = "/kʌm/", ["say"] = "/seɪ/", ["said"] = "/sed/",
        ["see"] = "/siː/", ["saw"] = "/sɔː/", ["know"] = "/noʊ/", ["think"] = "/θɪŋk/", ["want"] = "/wɑːnt/",
        ["like"] = "/laɪk/", ["need"] = "/niːd/", ["needs"] = "/niːdz/", ["feel"] = "/fiːl/", ["look"] = "/lʊk/", ["use"] = "/juːz/",
        ["early"] = "/ˈɜːrli/", ["each"] = "/iːtʃ/", ["other"] = "/ˈʌðər/", ["reading"] = "/ˈriːdɪŋ/", ["books"] = "/bʊks/",
        ["book"] = "/bʊk/", ["money"] = "/ˈmʌni/", ["will"] = "/wɪl/", ["believe"] = "/bɪˈliːv/", ["yourself"] = "/jʊrˈself/",
        ["stop"] = "/stɑːp/", ["learning"] = "/ˈlɜːrnɪŋ/", ["learn"] = "/lɜːrn/", ["protect"] = "/prəˈtekt/",
        ["environment"] = "/ɪnˈvaɪrənmənt/", ["important"] = "/ɪmˈpɔːrtnt/", ["well"] = "/wel/", ["leads"] = "/liːdz/",
        ["success"] = "/səkˈses/", ["helps"] = "/helps/", ["relax"] = "/rɪˈlæks/", ["forward"] = "/ˈfɔːrwərd/",
        ["reply"] = "/rɪˈplaɪ/", ["patience"] = "/ˈpeɪʃns/", ["together"] = "/təˈɡeðər/", ["team"] = "/tiːm/",
        ["little"] = "/ˈlɪtl/", ["practice"] = "/ˈpræktɪs/", ["better"] = "/ˈbetər/", ["matters"] = "/ˈmætərz/",
        ["attitude"] = "/ˈætɪtuːd/", ["only"] = "/ˈoʊnli/", ["succeed"] = "/səkˈsiːd/", ["before"] = "/bɪˈfɔːr/",
        ["act"] = "/ækt/", ["takes"] = "/teɪks/", ["years"] = "/jɪrz/", ["master"] = "/ˈmæstər/", ["skill"] = "/skɪl/",
        ["give"] = "/ɡɪv/", ["dreams"] = "/driːmz/", ["dream"] = "/driːm/",
        ["work"] = "/wɜːrk/", ["play"] = "/pleɪ/", ["read"] = "/riːd/", ["write"] = "/raɪt/", ["speak"] = "/spiːk/",
        ["eat"] = "/iːt/", ["drink"] = "/drɪŋk/", ["sleep"] = "/sliːp/", ["buy"] = "/baɪ/", ["pay"] = "/peɪ/",
        ["let"] = "/let/", ["help"] = "/help/", ["try"] = "/traɪ/", ["keep"] = "/kiːp/", ["leave"] = "/liːv/",
        ["left"] = "/left/", ["stay"] = "/steɪ/", ["stand"] = "/stænd/", ["fall"] = "/fɔːl/", ["run"] = "/rʌn/",
        ["a"] = "/ə/", ["an"] = "/ən/", ["the"] = "/ðə/", ["and"] = "/ənd/", ["or"] = "/ɔːr/", ["but"] = "/bʌt/",
        ["as"] = "/æz/", ["than"] = "/ðæn/", ["because"] = "/bɪˈkɔːz/", ["though"] = "/ðoʊ/", ["although"] = "/ɔːlˈðoʊ/",
        ["to"] = "/tuː/", ["of"] = "/ʌv/", ["in"] = "/ɪn/", ["on"] = "/ɑːn/", ["at"] = "/æt/", ["for"] = "/fɔːr/",
        ["with"] = "/wɪð/", ["from"] = "/frʌm/", ["by"] = "/baɪ/", ["about"] = "/əˈbaʊt/", ["into"] = "/ˈɪntuː/",
        ["out"] = "/aʊt/", ["up"] = "/ʌp/", ["down"] = "/daʊn/", ["here"] = "/hɪr/", ["there"] = "/ðer/",
        ["very"] = "/ˈveri/", ["just"] = "/dʒʌst/", ["really"] = "/ˈriːəli/", ["too"] = "/tuː/", ["so"] = "/soʊ/",
        ["again"] = "/əˈɡen/", ["please"] = "/pliːz/", ["thanks"] = "/θæŋks/", ["thank"] = "/θæŋk/",
        ["yes"] = "/jes/", ["no"] = "/noʊ/", ["not"] = "/nɑːt/", ["now"] = "/naʊ/", ["then"] = "/ðen/",
        ["still"] = "/stɪl/", ["even"] = "/ˈiːvn/", ["also"] = "/ˈɔːlsoʊ/", ["only"] = "/ˈoʊnli/",
        ["good"] = "/ɡʊd/", ["great"] = "/ɡreɪt/", ["best"] = "/best/", ["better"] = "/ˈbetər/",
        ["bad"] = "/bæd/", ["new"] = "/nuː/", ["old"] = "/oʊld/", ["fresh"] = "/freʃ/", ["fine"] = "/faɪn/",
        ["big"] = "/bɪɡ/", ["small"] = "/smɔːl/", ["long"] = "/lɔːŋ/", ["short"] = "/ʃɔːrt/",
        ["happy"] = "/ˈhæpi/", ["sorry"] = "/ˈsɑːri/", ["busy"] = "/ˈbɪzi/", ["ready"] = "/ˈredi/",
        ["sure"] = "/ʃʊr/", ["free"] = "/friː/", ["easy"] = "/ˈiːzi/", ["hard"] = "/hɑːrd/",
        ["day"] = "/deɪ/", ["time"] = "/taɪm/", ["morning"] = "/ˈmɔːrnɪŋ/", ["night"] = "/naɪt/",
        ["week"] = "/wiːk/", ["year"] = "/jɪr/", ["minute"] = "/ˈmɪnɪt/", ["hour"] = "/aʊər/",
        ["today"] = "/təˈdeɪ/", ["tomorrow"] = "/təˈmɑːroʊ/", ["yesterday"] = "/ˈjestərdeɪ/", ["every"] = "/ˈevri/",
        ["person"] = "/ˈpɜːrsn/", ["people"] = "/ˈpiːpl/", ["friend"] = "/frend/", ["family"] = "/ˈfæməli/",
        ["teacher"] = "/ˈtiːtʃər/", ["student"] = "/ˈstuːdnt/", ["student's"] = "/ˈstuːdnts/", ["doctor"] = "/ˈdɑːktər/",
        ["water"] = "/ˈwɔːtər/", ["glass"] = "/ɡlæs/", ["coffee"] = "/ˈkɔːfi/", ["tea"] = "/tiː/",
        ["food"] = "/fuːd/", ["breakfast"] = "/ˈbrekfəst/", ["lunch"] = "/lʌntʃ/", ["dinner"] = "/ˈdɪnər/",
        ["restaurant"] = "/ˈrestərɑːnt/", ["hotel"] = "/hoʊˈtel/", ["station"] = "/ˈsteɪʃn/", ["ticket"] = "/ˈtɪkɪt/",
        ["station."] = "/ˈsteɪʃn/", ["ticket?"] = "/ˈtɪkɪt/", ["bag"] = "/bæɡ/", ["bill"] = "/bɪl/",
        ["check"] = "/tʃek/", ["credit"] = "/ˈkredɪt/", ["cards"] = "/kɑːrdz/", ["card"] = "/kɑːrd/",
        ["idea"] = "/aɪˈdiːə/", ["way"] = "/weɪ/", ["journey"] = "/ˈdʒɜːrni/", ["reward"] = "/rɪˈwɔːrd/",
        ["steps"] = "/steps/", ["step"] = "/step/", ["times"] = "/taɪmz/", ["perfect"] = "/ˈpɜːrfɪkt/",
        ["hungry"] = "/ˈhʌŋɡri/", ["foolish"] = "/ˈfuːlɪʃ/", ["through"] = "/θruː/", ["become"] = "/bɪˈkʌm/",
        ["count"] = "/kaʊnt/", ["agree"] = "/əˈɡriː/", ["recommend"] = "/ˌrekəˈmend/", ["include"] = "/ɪnˈkluːd/",
        ["included"] = "/ɪnˈkluːdɪd/", ["accept"] = "/əkˈsept/", ["open"] = "/ˈoʊpən/", ["nights"] = "/naɪts/",
        ["fun"] = "/fʌn/", ["hobby"] = "/ˈhɑːbi/", ["look,"] = "/lʊk/", ["minutes."] = "/ˈmɪnɪts/",
        ["apples"] = "/ˈæplz/", ["apple"] = "/ˈæpl/", ["every."] = "/ˈevri/", ["like,"] = "/laɪk/",
        ["think,"] = "/θɪŋk/", ["hi,"] = "/haɪ/", ["sorry,"] = "/ˈsɑːri/"
    };

    // 词性 / 中文释义（高频词）；未收录的词界面只显示音标或隐藏详情。
    private static readonly Dictionary<string, (string Pos, string Meaning)> Details = new(StringComparer.OrdinalIgnoreCase)
    {
        ["I"] = ("代词", "我"), ["you"] = ("代词", "你；你们"), ["he"] = ("代词", "他"), ["she"] = ("代词", "她"),
        ["it"] = ("代词", "它"), ["we"] = ("代词", "我们"), ["they"] = ("代词", "他们"), ["me"] = ("代词", "我（宾格）"),
        ["my"] = ("代词", "我的"), ["your"] = ("代词", "你的"), ["this"] = ("代词", "这个"), ["that"] = ("代词", "那个"),
        ["what"] = ("疑问词", "什么"), ["when"] = ("疑问词", "什么时候"), ["where"] = ("疑问词", "哪里"), ["who"] = ("疑问词", "谁"),
        ["why"] = ("疑问词", "为什么"), ["how"] = ("疑问词", "怎样"), ["which"] = ("疑问词", "哪一个"),
        ["can"] = ("情态动词", "能；可以"), ["could"] = ("情态动词", "能（can 过去式/委婉）"), ["will"] = ("情态动词", "将要"),
        ["would"] = ("情态动词", "将会（will 过去式/委婉）"), ["should"] = ("情态动词", "应该"), ["may"] = ("情态动词", "可以；可能"),
        ["must"] = ("情态动词", "必须"), ["do"] = ("助动词", "做（构成疑问/否定）"), ["does"] = ("助动词", "做（第三人称单数）"),
        ["did"] = ("助动词", "做（过去式）"), ["have"] = ("动词", "有；已经"), ["be"] = ("动词", "是；在"), ["am"] = ("系动词", "是"),
        ["is"] = ("系动词", "是"), ["are"] = ("系动词", "是"), ["was"] = ("系动词", "是（过去）"), ["were"] = ("系动词", "是（过去）"),
        ["get"] = ("动词", "得到；到达"), ["make"] = ("动词", "做；使得"), ["give"] = ("动词", "给"), ["go"] = ("动词", "去"),
        ["come"] = ("动词", "来"), ["say"] = ("动词", "说"), ["see"] = ("动词", "看见"), ["know"] = ("动词", "知道"),
        ["think"] = ("动词", "认为；想"), ["want"] = ("动词", "想要"), ["like"] = ("动词", "喜欢"), ["need"] = ("动词", "需要"), ["needs"] = ("动词", "需要"),
        ["early"] = ("副词/形容词", "早"), ["each"] = ("限定词", "每个"), ["other"] = ("代词", "另一个"),
        ["reading"] = ("名词/动名词", "阅读"), ["books"] = ("名词", "书（复数）"), ["book"] = ("名词", "书"),
        ["money"] = ("名词", "钱"), ["will"] = ("名词/情态动词", "意志；将要"), ["believe"] = ("动词", "相信"),
        ["yourself"] = ("代词", "你自己"), ["stop"] = ("动词", "停止"), ["learning"] = ("名词/动名词", "学习"),
        ["learn"] = ("动词", "学习"), ["protect"] = ("动词", "保护"), ["environment"] = ("名词", "环境"),
        ["important"] = ("形容词", "重要的"), ["well"] = ("副词", "好地"), ["leads"] = ("动词", "导致；通向"),
        ["success"] = ("名词", "成功"), ["helps"] = ("动词", "帮助"), ["relax"] = ("动词", "放松"),
        ["forward"] = ("副词", "向前"), ["reply"] = ("名词", "回复"), ["patience"] = ("名词", "耐心"),
        ["together"] = ("副词", "一起"), ["team"] = ("名词", "团队"), ["little"] = ("形容词/副词", "少的；一点"),
        ["practice"] = ("名词/动词", "练习"), ["matters"] = ("动词", "要紧；重要"), ["attitude"] = ("名词", "态度"),
        ["only"] = ("副词", "仅仅；只有"), ["succeed"] = ("动词", "成功"), ["before"] = ("连词/介词", "在……之前"),
        ["act"] = ("动词", "行动"), ["takes"] = ("动词", "花费；拿"), ["years"] = ("名词", "年（复数）"),
        ["master"] = ("动词", "掌握"), ["skill"] = ("名词", "技能"), ["dreams"] = ("名词", "梦想（复数）"),
        ["look"] = ("动词", "看；看起来"), ["work"] = ("动词", "工作；奏效"), ["try"] = ("动词", "尝试"), ["keep"] = ("动词", "保持"),
        ["leave"] = ("动词", "离开；留下"), ["left"] = ("动词", "离开（过去式）"), ["stay"] = ("动词", "停留；待"),
        ["fall"] = ("动词", "跌倒；落下"), ["eat"] = ("动词", "吃"), ["drink"] = ("动词", "喝"), ["buy"] = ("动词", "买"),
        ["pay"] = ("动词", "支付"), ["let"] = ("动词", "让"), ["help"] = ("动词", "帮助"), ["read"] = ("动词", "读"),
        ["speak"] = ("动词", "说（语言）"), ["write"] = ("动词", "写"), ["sleep"] = ("动词", "睡觉"), ["agree"] = ("动词", "同意"),
        ["recommend"] = ("动词", "推荐"), ["accept"] = ("动词", "接受"), ["include"] = ("动词", "包含"),
        ["a"] = ("冠词", "一个"), ["an"] = ("冠词", "一个（元音前）"), ["the"] = ("冠词", "这个；那个（特指）"),
        ["and"] = ("连词", "和"), ["or"] = ("连词", "或者"), ["but"] = ("连词", "但是"), ["to"] = ("介词/不定式", "到；不定式标记"),
        ["of"] = ("介词", "……的"), ["in"] = ("介词", "在……里"), ["on"] = ("介词", "在……上"), ["at"] = ("介词", "在（某点）"),
        ["for"] = ("介词", "为了；给"), ["with"] = ("介词", "和；用"), ["from"] = ("介词", "从"), ["by"] = ("介词", "通过；被"),
        ["about"] = ("介词", "关于"), ["out"] = ("副词", "出去"), ["up"] = ("副词", "向上"), ["here"] = ("副词", "这里"),
        ["there"] = ("副词", "那里"), ["very"] = ("副词", "非常"), ["just"] = ("副词", "只是；刚刚"), ["again"] = ("副词", "再；又"),
        ["please"] = ("副词", "请"), ["not"] = ("副词", "不"), ["good"] = ("形容词", "好的"), ["great"] = ("形容词", "很棒的"),
        ["best"] = ("形容词", "最好的"), ["better"] = ("形容词", "更好的"), ["fresh"] = ("形容词", "新鲜的"), ["fine"] = ("形容词", "好的"),
        ["big"] = ("形容词", "大的"), ["small"] = ("形容词", "小的"), ["happy"] = ("形容词", "开心的"), ["sorry"] = ("形容词", "抱歉的"),
        ["busy"] = ("形容词", "忙碌的"), ["ready"] = ("形容词", "准备好的"), ["sure"] = ("形容词", "确定的"), ["free"] = ("形容词", "空闲的；免费的"),
        ["easy"] = ("形容词", "容易的"), ["hard"] = ("形容词/副词", "难的；努力地"), ["hungry"] = ("形容词", "饥饿的"),
        ["perfect"] = ("形容词", "完美的"), ["day"] = ("名词", "天；日子"), ["time"] = ("名词", "时间"), ["morning"] = ("名词", "早晨"),
        ["night"] = ("名词", "夜晚"), ["week"] = ("名词", "周"), ["year"] = ("名词", "年"), ["minute"] = ("名词", "分钟"),
        ["today"] = ("名词", "今天"), ["people"] = ("名词", "人们"), ["friend"] = ("名词", "朋友"), ["family"] = ("名词", "家庭"),
        ["teacher"] = ("名词", "老师"), ["student"] = ("名词", "学生"), ["water"] = ("名词", "水"), ["glass"] = ("名词", "玻璃杯"),
        ["coffee"] = ("名词", "咖啡"), ["tea"] = ("名词", "茶"), ["food"] = ("名词", "食物"), ["breakfast"] = ("名词", "早餐"),
        ["restaurant"] = ("名词", "餐厅"), ["hotel"] = ("名词", "酒店"), ["station"] = ("名词", "车站"), ["ticket"] = ("名词", "票"),
        ["bag"] = ("名词", "包"), ["bill"] = ("名词", "账单"), ["idea"] = ("名词", "主意"), ["way"] = ("名词", "方法；路"),
        ["journey"] = ("名词", "旅程"), ["reward"] = ("名词", "回报"), ["apple"] = ("名词", "苹果"), ["apples"] = ("名词", "苹果（复数）"),
        ["fun"] = ("名词", "乐趣"), ["idea"] = ("名词", "主意"), ["through"] = ("介词", "穿过；度过")
    };

    // 常见缩写单独一张表：句子卡片按原词 "Don't" 查词，分析器却拆成 do + n't。
    // 不补这张表，缩写词就会没有词性、没有中文，看起来像“漏标”。
    private static readonly Dictionary<string, (string Pos, string Meaning)> Contractions =
        new(StringComparer.OrdinalIgnoreCase)
    {
        ["don't"] = ("助动词", "不"),
        ["doesn't"] = ("助动词", "不（第三人称单数）"),
        ["didn't"] = ("助动词", "没有（过去）"),
        ["can't"] = ("情态动词", "不能"),
        ["cannot"] = ("情态动词", "不能"),
        ["won't"] = ("情态动词", "不会"),
        ["wouldn't"] = ("情态动词", "不会"),
        ["shouldn't"] = ("情态动词", "不应该"),
        ["couldn't"] = ("情态动词", "不能（过去）"),
        ["mustn't"] = ("情态动词", "不准"),
        ["isn't"] = ("系动词", "不是"),
        ["aren't"] = ("系动词", "不是"),
        ["wasn't"] = ("系动词", "不是（过去）"),
        ["weren't"] = ("系动词", "不是（过去）"),
        ["haven't"] = ("动词", "还没有"),
        ["hasn't"] = ("动词", "还没有"),
        ["hadn't"] = ("动词", "还没有（过去）"),
        ["I'm"] = ("代词+系动词", "我是"),
        ["I've"] = ("代词+助动词", "我已经"),
        ["I'll"] = ("代词+情态动词", "我会"),
        ["I'd"] = ("代词+情态动词", "我会；我愿"),
        ["you're"] = ("代词+系动词", "你是"),
        ["you've"] = ("代词+助动词", "你已经"),
        ["you'll"] = ("代词+情态动词", "你会"),
        ["you'd"] = ("代词+情态动词", "你会；你愿"),
        ["we're"] = ("代词+系动词", "我们是"),
        ["we've"] = ("代词+助动词", "我们已经"),
        ["we'll"] = ("代词+情态动词", "我们会"),
        ["we'd"] = ("代词+情态动词", "我们会；我们愿"),
        ["they're"] = ("代词+系动词", "他们是"),
        ["they've"] = ("代词+助动词", "他们已经"),
        ["they'll"] = ("代词+情态动词", "他们会"),
        ["they'd"] = ("代词+情态动词", "他们会；他们愿"),
        ["he's"] = ("代词+系动词", "他是"),
        ["she's"] = ("代词+系动词", "她是"),
        ["it's"] = ("代词+系动词", "它是"),
        ["that's"] = ("指示词+系动词", "那是"),
        ["there's"] = ("副词+系动词", "有"),
        ["let's"] = ("动词+代词", "让我们"),
        ["what's"] = ("疑问词+系动词", "是什么"),
        ["who's"] = ("疑问词+系动词", "是谁"),
        ["here's"] = ("副词+系动词", "这是")
    };

    // 句内语法锚点：点词时优先显示，比泛泛的词性讲解更能留下印象。
    private static readonly Dictionary<string, string> GrammarNotes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["could"] = "Could you...? 是礼貌请求的常用开头，比 Can you 更委婉。",
        ["would"] = "I'd like / I'd love = I would like/love，礼貌地表达想要。",
        ["to"] = "不定式标记 to + 动词原形，如 to eat、to see。",
        ["does"] = "第三人称单数的疑问/否定借助动词 does，后面动词用原形。",
        ["left"] = "leave 的过去式 left，这里表示“把……落在某处”。",
        ["included"] = "被动语态 be + 过去分词，表示“被包含”。",
        ["up"] = "It's up to you. 固定表达，表示“由你决定”。",
        ["more"] = "I couldn't agree more. 字面“不能再同意更多”，即“完全同意”。",
        ["practice"] = "Practice makes perfect. 熟能生巧，make + 宾语 + 形容词。",
        ["stop"] = "stop doing 停止正在做的事；stop to do 停下来去做另一件事。",
        ["will"] = "在 Where there is a will 中，will 作名词意为“意志、意愿”。",
        ["forward"] = "look forward to 期待，其中 to 是介词，后接名词或动名词。",
        ["only"] = "Only + 状语置于句首时，主句要部分倒装（Only in this way can we...）。",
        ["takes"] = "It takes + 时间 + to do：做某事花费多长时间。",
        ["through"] = "through 既指空间上“穿过”，也指“熬过、挺过”某段过程。",
        ["stay"] = "stay + 形容词，表示“保持某种状态”，如 stay hungry。",
        ["like"] = "sound like + 名词：听起来像……；like 作介词表示“像”。"
    };

    public static string GetPhonetic(string rawWord)
    {
        string word = Clean(rawWord);
        if (word.Length == 0) return "";
        if (Table.TryGetValue(word, out string? ipa)) return ipa;
        return "";
    }

    public static (string Phonetic, string PartOfSpeech, string Meaning) GetDetail(string rawWord)
    {
        string word = Clean(rawWord);
        string ipa = GetPhonetic(rawWord);
        if (Details.TryGetValue(word, out var d)) return (ipa, d.Pos, d.Meaning);
        if (Contractions.TryGetValue(word, out var c)) return (ipa, c.Pos, c.Meaning);
        return (ipa, "", "");
    }

    public static string GetGrammar(string rawWord)
    {
        string word = Clean(rawWord);
        return GrammarNotes.TryGetValue(word, out string? note) ? note : "";
    }

    private static string Clean(string rawWord) =>
        string.IsNullOrWhiteSpace(rawWord)
            ? ""
            : rawWord.Trim().TrimEnd('.', '?', '!', ',', ';', ':', '"', '\'');
}

/// <summary>空字符串折叠为 Collapsed，用于音标为空时隐藏音标行。</summary>
public sealed class EmptyToCollapsed : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter,
        System.Globalization.CultureInfo culture) =>
        string.IsNullOrWhiteSpace(value as string) ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter,
        System.Globalization.CultureInfo culture) => Binding.DoNothing;
}
