using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using SentenceGym.Controls;
using SentenceGym.Services;

namespace SentenceGym.Views;

public enum PracticeKind { Translate, Dictation, Chunk, Cloze, Reading, FreeTranslate }
public enum Difficulty { Easy, Normal, Hard }
public enum PracticePhase { Input, Answer, Summary }

/// <summary>一个字母格：目标字母 + 显示框引用（简单难度）。</summary>
internal sealed class LetterBox
{
    public int WordIndex { get; init; }
    public int LetterIndex { get; init; }
    public char Target { get; init; }
    public TextBox Box { get; init; } = null!;
    public TextBlock Ghost { get; init; } = null!;
    public Border Cell { get; init; } = null!;
    public string Value => Box.Text;
}

/// <summary>一个词格：目标词 + 输入框 + 下划线（普通难度，对齐句乐部）。</summary>
internal sealed class WordBox
{
    public int WordIndex { get; init; }
    public string Target { get; init; } = "";
    public TextBox Box { get; init; } = null!;
    public Border Underline { get; init; } = null!;

    /// <summary>未判错时这条框线的颜色。句子卡片用珊瑚色强调，普通分格用浅灰。</summary>
    public Brush Accent { get; init; } = new SolidColorBrush(Color.FromRgb(0xD7, 0xDC, 0xE5));

    public string Value => Box.Text.Trim();
}

public sealed partial class PracticeView : UserControl
{
    private readonly MainWindow _shell;
    private readonly Deck? _deck;
    private readonly List<SentenceItem> _queue;
    private readonly string _sessionTitle;
    private readonly bool _isReview;
    private readonly StationCheckContext? _check;
    private bool _checkRecorded;

    // 词题模式：把高频词当「一词一句」塞进同一套练习引擎，但记账走词账
    private readonly bool _isWordMode;
    private bool IsTenMinute => _sessionTitle.StartsWith("今天 10 分钟", StringComparison.Ordinal);
    private readonly int _lessonNumber;
    private readonly List<WordPracticeItem> _wordItems = new();
    private readonly Dictionary<string, WordPracticeItem> _wordById = new(StringComparer.OrdinalIgnoreCase);
    private WordPracticeItem? _currentWord;

    private SentenceItem? _current;

    /// <summary>从学习卡「听写这句」进来时，记住来源学习页——答完/退出都回去，不丢进度。</summary>
    public LearnView? ReturnToLearn { get; set; }
    private int _index;
    private PracticeKind _kind = PracticeKind.Translate;
    private readonly PracticeKind _initialKind;
    private Difficulty _difficulty = Difficulty.Normal;
    private bool _autoDifficulty = true;
    private string _easyTarget = "";
    private bool _easyCloze;
    private readonly Stopwatch _questionWatch = new();
    private string _firstAttempt = "";
    private bool _firstAttemptWrong;
    private PracticePhase _phase = PracticePhase.Input;

    // 四练：拼句用到的积木池与已选顺序
    private string[] _chunkTexts = Array.Empty<string>();
    private readonly List<int> _chunkOrder = new();
    private readonly List<int> _chunkBankOrder = new();

    // 计分（对齐句乐部：Perfect 一次拼对未退格未看提示 / Great 退格过但首次提交对 / 断连）
    private int _combo;
    private int _maxCombo;
    private int _score;
    private int _answered;
    private int _correct;
    private int _firstTryCorrect;
    private int _sessionSeconds;

    // 本句作答状态
    private readonly List<List<LetterBox>> _words = new();   // 简单模式：按字母
    private readonly List<LetterBox> _flat = new();
    private readonly List<WordBox> _wordBoxes = new();        // 普通模式：按词
    private bool _usedBackspace;
    private bool _sawAnswer;
    private bool _suppressText;
    private bool _wrongMarked;      // 是否已判定过错误并标红（订正中）
    private int _submissionCount;   // 本句提交次数：1 = 首次提交（决定 Perfect/Great/断连）

    // 说完再走：口说验收（不录音，只看敢不敢开口）+ 换词再说
    private DispatcherTimer? _sayTimer;
    private int _sayLeft;
    private bool _sayRated;
    private int _lastSayRating;   // 0 = 没评过；1 = 顺；2 = 卡。重说后改评，先把上次的减掉。
    private int _stuckLevel;   // 0 = 没求助；1 = 句块；2 = 首字母；3 = 直接给答案
    private bool _sawHint;     // 用过句块/首字母：仍然可以答对，但不算「裸说」
    private readonly DispatcherTimer _stageToastTimer = new() { Interval = TimeSpan.FromMilliseconds(2600) };
    private string _shownStage = "";

    // 一局多段：按题切换题型和阶段提示（今天 10 分钟）
    private IReadOnlyList<PracticeKind>? _kindPlan;
    private IReadOnlyList<string>? _stagePlan;
    private IReadOnlyList<Deck?>? _deckPlan;
    private readonly Dictionary<string, (int Answered, int Correct)> _stageStats = new(StringComparer.Ordinal);
    private readonly HashSet<string> _stageItemsSeen = new(StringComparer.OrdinalIgnoreCase);
    private bool _suppressModeChange;

    // 错题回炉
    private readonly List<SentenceItem> _wrongSentences = new();
    private readonly HashSet<string> _reinforcedIds = new(StringComparer.OrdinalIgnoreCase);

    private readonly DispatcherTimer _timer = new();
    private string _activeNoteId = "";

    private static readonly Dictionary<string, (string Name, string Color)> Roles = new()
    {
        ["pred"] = ("谓语", "#E0528A"),
        ["subj"] = ("主语", "#4A7BD9"),
        ["obj"] = ("宾语", "#E8933B"),
        ["attr"] = ("定语", "#3FAE7B"),
        ["adv"] = ("状语", "#9B6DD9"),
        ["comp"] = ("补语", "#2FA6B5"),
        ["none"] = ("", "#9AA1AE")
    };

    public PracticeView(MainWindow shell, Deck? deck, List<SentenceItem> sentences, string sessionTitle,
                        bool isReview, PracticeKind initialKind = PracticeKind.Translate,
                        StationCheckContext? check = null)
    {
        InitializeComponent();
        _shell = shell;
        _deck = deck;
        _queue = sentences.ToList();
        _sessionTitle = sessionTitle;
        _isReview = isReview;
        _check = check;
        _initialKind = initialKind;
        InitCommon();
    }

    /// <summary>一局多段：同一个窗口里按题换题型，用于「今天 10 分钟」的 到期 → 错题 → 裸说。</summary>
    public PracticeView(MainWindow shell, Deck? deck, PracticeScript script, string sessionTitle, bool isReview)
    {
        InitializeComponent();
        _shell = shell;
        _deck = deck ?? script.Deck;
        _queue = script.Sentences.ToList();
        _sessionTitle = sessionTitle;
        _isReview = isReview;
        _check = null;
        _initialKind = script.Kinds.FirstOrDefault(PracticeKind.Translate);
        _kindPlan = script.Kinds.ToList();
        _stagePlan = script.Stages.ToList();
        _deckPlan = script.Decks.ToList();
        InitCommon();
    }

    /// <summary>词题模式：一词一句，复用同一套输入/判错/答案页/快捷键，记账走词账。</summary>
    public PracticeView(MainWindow shell, List<WordPracticeItem> words, string sessionTitle,
                        int lessonNumber, bool isReview, PracticeKind initialKind = PracticeKind.Translate)
    {
        InitializeComponent();
        _shell = shell;
        _queue = words.Select(ToSentenceItem).ToList();
        _sessionTitle = sessionTitle;
        _isReview = isReview;
        _isWordMode = true;
        _lessonNumber = lessonNumber;
        _initialKind = initialKind;
        _wordItems.AddRange(words);
        foreach (WordPracticeItem item in words) _wordById[item.Key] = item;
        InitCommon();
    }

    private static SentenceItem ToSentenceItem(WordPracticeItem item) => new()
    {
        Id = item.Key,
        English = item.Word,
        Chinese = item.Chinese,
        Hint = string.IsNullOrWhiteSpace(item.Phonetic)
            ? item.PartOfSpeech
            : $"{item.Phonetic}　{item.PartOfSpeech}",
        Words = new List<WordToken>
        {
            new()
            {
                Text = item.Word, Phonetic = item.Phonetic,
                PartOfSpeech = item.PartOfSpeech, Meaning = item.Chinese, Grammar = item.Grammar
            }
        }
    };

    private void InitCommon()
    {
        Loaded += (_, _) => ScheduleInputFocus();
        IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is true) ScheduleInputFocus();
        };
        ComboBadge.RenderTransform = new ScaleTransform(1, 1);
        ModeTranslate.Checked += Mode_Changed;
        ModeDictation.Checked += Mode_Changed;
        ModeChunk.Checked += Mode_Changed;
        ModeCloze.Checked += Mode_Changed;
        ModeReading.Checked += Mode_Changed;
        ModeFree.Checked += Mode_Changed;

        _kind = ResolveInitialKind(_initialKind);
        // 「自由」是整句题：词题里没有可自由翻译的句子，直接藏掉，别给出假入口。
        if (_isWordMode && _kind == PracticeKind.FreeTranslate) _kind = PracticeKind.Translate;
        ModeFree.Visibility = _isWordMode ? Visibility.Collapsed : Visibility.Visible;
        // 构造阶段 RadioButton 还没有进入同一个可视树，GroupName 不一定会自动互斥；
        // 这里显式清掉其他项，避免“中译英”和“填空”同时亮。
        ModeTranslate.IsChecked = _kind == PracticeKind.Translate;
        ModeDictation.IsChecked = _kind == PracticeKind.Dictation;
        ModeChunk.IsChecked = _kind == PracticeKind.Chunk;
        ModeCloze.IsChecked = _kind == PracticeKind.Cloze;
        ModeReading.IsChecked = _kind == PracticeKind.Reading;
        ModeFree.IsChecked = _kind == PracticeKind.FreeTranslate;
        DiffAuto.Checked += Diff_Changed;
        DiffEasy.Checked += Diff_Changed;
        DiffNormal.Checked += Diff_Changed;
        DiffHard.Checked += Diff_Changed;
        ApplyDefaultDifficulty();
        RefreshShortcutTooltips();

        _timer.Interval = TimeSpan.FromSeconds(1);
        _timer.Tick += (_, _) => { _sessionSeconds++; TimerText.Text = $"{_sessionSeconds / 60:00}:{_sessionSeconds % 60:00}"; };
        _timer.Start();

        _stageToastTimer.Tick += (_, _) =>
        {
            _stageToastTimer.Stop();
            HideStageToast();
        };
        Unloaded += (_, _) => _stageToastTimer.Stop();

        Loaded += (_, _) =>
        {
            BuildOutline();
            LoadCurrent();

            // 截图/自检用：SG_SHOT=answer 时直接摊开答案页
            if (string.Equals(Environment.GetEnvironmentVariable("SG_SHOT"), "answer",
                    StringComparison.OrdinalIgnoreCase))
                Dispatcher.BeginInvoke(new Action(() => DebugShowAnswer()), DispatcherPriority.Background);
        };
    }

    /// <summary>默认题型只接管「翻译」这类未指定入口；听写、跟打、新闻阅读等显式入口保持原样。</summary>
    private static PracticeKind ResolveInitialKind(PracticeKind requested)
    {
        if (requested != PracticeKind.Translate) return requested;
        return UserSettings.Current.DefaultPracticeKind switch
        {
            "dictation" => PracticeKind.Dictation,
            "chunk" => PracticeKind.Chunk,
            "cloze" => PracticeKind.Cloze,
            "reading" => PracticeKind.Reading,
            _ => PracticeKind.Translate
        };
    }

    /// <summary>把设置页选的默认难度落到本页的难度单选上；练习页仍可随时手动切换。</summary>
    private void ApplyDefaultDifficulty()
    {
        // 同上：初始 IsChecked 也显式清空，避免自动和默认难度同时高亮。
        DiffAuto.IsChecked = false;
        DiffEasy.IsChecked = false;
        DiffNormal.IsChecked = false;
        DiffHard.IsChecked = false;

        switch (UserSettings.Current.DefaultDifficulty)
        {
            case "easy":
                DiffEasy.IsChecked = true;
                break;
            case "normal":
                DiffNormal.IsChecked = true;
                break;
            case "hard":
                DiffHard.IsChecked = true;
                break;
            default:
                _autoDifficulty = true;
                DiffAuto.IsChecked = true;
                break;
        }
    }

    /// <summary>所有已有的快捷键提示都从 UserSettings 取，改键后不会留下旧提示。</summary>
    private void RefreshShortcutTooltips()
    {
        UserSettings s = UserSettings.Current;
        SpeakButton.ToolTip = $"{s.DisplayFor("speak")} · 发音";
        SlowButton.ToolTip = $"{s.DisplayFor("slowSpeak")} · 一个词一个词读";
        ShowAnswerButton.ToolTip = $"{s.DisplayFor("showAnswer")} · 显示答案";
        MasterButton.ToolTip = $"{s.DisplayFor("master")} · 标记掌握";
        NewWordButton.ToolTip = $"{s.DisplayFor("newWord")} · 加入生词本";
        AiButton.ToolTip = $"{s.DisplayFor("aiTutor")} · 打开 DeepSeek 网页版";
        SubmitButton.ToolTip = s.DisplayFor("submit");

        AnswerPrevButton.ToolTip = $"上一题（{s.DisplayFor("prev")}）";
        AnswerSpeakButton.ToolTip = $"{s.DisplayFor("speak")} · 发音";
        AnswerSlowButton.ToolTip = $"{s.DisplayFor("slowSpeak")} · 逐词读";
        AnswerMasterButton.ToolTip = s.DisplayFor("master");
        AnswerNewWordButton.ToolTip = s.DisplayFor("newWord");
        AnswerAiButton.ToolTip = $"{s.DisplayFor("aiTutor")} · DeepSeek 网页版";
        ReanswerButton.ToolTip = $"{s.DisplayFor("retry")} · 重答";
        NextButton.ToolTip = $"下一题（{s.DisplayFor("next")}）";
    }

    // ==================== 加载与模式 ====================

    /// <summary>当前题真正所属的卡组：10 分钟会把多个卡组串进一局，记账不能都挂在第一课上。</summary>
    private Deck? CurrentDeck =>
        _deckPlan != null && _index >= 0 && _index < _deckPlan.Count && _deckPlan[_index] != null
            ? _deckPlan[_index]
            : _deck;

    /// <summary>按脚本推进：这一题用什么题型、头上挂哪一段，都在进来时算好，不打断。</summary>
    private void ApplyPlanForCurrent()
    {
        if (_kindPlan == null || _isWordMode) return;

        if (_index < _kindPlan.Count && _kindPlan[_index] != _kind)
        {
            PracticeKind planned = _kindPlan[_index];
            _suppressModeChange = true;
            _kind = planned;
            ModeTranslate.IsChecked = planned == PracticeKind.Translate;
            ModeDictation.IsChecked = planned == PracticeKind.Dictation;
            ModeChunk.IsChecked = planned == PracticeKind.Chunk;
            ModeCloze.IsChecked = planned == PracticeKind.Cloze;
            ModeReading.IsChecked = planned == PracticeKind.Reading;
            ModeFree.IsChecked = planned == PracticeKind.FreeTranslate;
            _suppressModeChange = false;
        }

        string stage = _stagePlan != null && _index < _stagePlan.Count ? _stagePlan[_index] : "";
        StagePill.Visibility = string.IsNullOrWhiteSpace(stage) ? Visibility.Collapsed : Visibility.Visible;
        if (!string.IsNullOrWhiteSpace(stage) && _stagePlan != null)
        {
            int total = _stagePlan.Count(s => string.Equals(s, stage, StringComparison.Ordinal));
            int pos = 0;
            for (int i = 0; i <= _index && i < _stagePlan.Count; i++)
                if (string.Equals(_stagePlan[i], stage, StringComparison.Ordinal)) pos++;
            StageText.Text = total > 1 ? $"{stage} · {pos}/{total}" : stage;
        }
        else
        {
            StageText.Text = stage;
        }
        ShowStageToast(stage);
    }

    /// <summary>换段时给一句人话，别让用户只看到一个小胶囊变了颜色。</summary>
    private void ShowStageToast(string stage)
    {
        if (string.IsNullOrWhiteSpace(stage) || string.Equals(stage, _shownStage, StringComparison.Ordinal)) return;
        _shownStage = stage;
        StageToastText.Text = stage switch
        {
            var s when s.Contains("到期") => "到期复习 · 先凭记忆写，写完再开口",
            var s when s.Contains("错题") => "错题回炉 · 这几句刚错过，慢一点也要自己写出来",
            var s when s.Contains("裸说") => "裸说 · 不看提示，先开口再说",
            var s when s.Contains("热身") => "热身 · 先把这一组找回来",
            _ => "加练 · 把今天的句子再走一遍"
        };
        StageToast.Visibility = Visibility.Visible;
        StageToast.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
        _stageToastTimer.Stop();
        _stageToastTimer.Start();
    }

    private void HideStageToast()
    {
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(320));
        fade.Completed += (_, _) => StageToast.Visibility = Visibility.Collapsed;
        StageToast.BeginAnimation(OpacityProperty, fade);
    }

    private void LoadCurrent()
    {
        if (_index < 0) _index = 0;
        if (_index >= _queue.Count) { ShowSummary(); return; }

        _current = _queue[_index];
        ApplyPlanForCurrent();
        _easyCloze = false;
        _easyTarget = "";
        if (!_isWordMode) _shell.RememberPracticeSentence(_current);
        _currentWord = _isWordMode && _wordById.TryGetValue(_current.Id, out WordPracticeItem? w) ? w : null;
        TopWordCardButton.Visibility = _currentWord == null ? Visibility.Collapsed : Visibility.Visible;

        // 朗读预热：把当前句和后面三句先合成好，点发音就不用等引擎现做
        SpeechService.Preload(_queue.Skip(_index).Take(4).Select(PreloadText));
        if (_autoDifficulty) _difficulty = ChooseAutoDifficulty(_current);
        _questionWatch.Restart();
        _firstAttempt = "";
        _firstAttemptWrong = false;
        AttemptSummaryPanel.Visibility = Visibility.Collapsed;
        _phase = PracticePhase.Input;
        _usedBackspace = false;
        _sawAnswer = false;
        _suppressText = true;
        _submissionCount = 0;
        _wrongMarked = false;
        _stuckLevel = 0;
        _sawHint = false;
        StuckHintPanel.Visibility = Visibility.Collapsed;
        _activeNoteId = _current.Id;

        InputPhase.Visibility = Visibility.Visible;
        AnswerPhase.Visibility = Visibility.Collapsed;
        SummaryPanel.Visibility = Visibility.Collapsed;
        AnswerActionBar.Visibility = Visibility.Collapsed;
        WordCardOverlay.Visibility = Visibility.Collapsed;
        OutlineOverlay.Visibility = Visibility.Collapsed;
        AiOverlay.Visibility = Visibility.Collapsed;
        NoteBox.Visibility = Visibility.Collapsed;
        AnswerSentencePanel.Children.Clear();
        AnswerExtraPanel.Children.Clear();
        AnswerPeerPanel.Children.Clear();
        AnswerRelatedPanel.Children.Clear();
        AnswerPeerBlock.Visibility = Visibility.Collapsed;
        AnswerRelatedCaption.Visibility = Visibility.Collapsed;
        WordSlotsPanel.Children.Clear();
        ChunkInputPanel.Visibility = Visibility.Collapsed;
        ClozeInputPanel.Visibility = Visibility.Collapsed;
        ReadingInputPanel.Visibility = Visibility.Collapsed;
        FreeInputPanel.Visibility = Visibility.Collapsed;
        ChunkBankPanel.Children.Clear();
        ChunkAnswerPanel.Children.Clear();
        ChunkMsg.Text = "";
        ClozeInputBox.Text = "";
        ReadingInputBox.Text = "";
        HardInputArea.Visibility = Visibility.Collapsed;
        _chunkTexts = Array.Empty<string>();
        _chunkOrder.Clear();
        _chunkBankOrder.Clear();
        _words.Clear();
        _flat.Clear();
        _wordBoxes.Clear();

        SessionNameText.Text = _sessionTitle;
        UpdateProgress();
        UpdateScoreUi(animate: false);

        bool dictation = _kind == PracticeKind.Dictation;
        bool sentenceMode = UsesSentenceUnit;
        bool isNews = _current.IsNews;
        ChinesePrompt.Visibility = sentenceMode ? Visibility.Collapsed : Visibility.Visible;
        ChinesePrompt.Text = dictation
            ? "🔊 听发音，把听到的英文拼出来"
            : isNews ? "新闻原句 · 先读懂大意" : sentenceMode ? PracticeChinese : _current.Chinese;
        ChinesePrompt.FontSize = dictation ? 22 : _isWordMode ? 28 : 34;

        string hint = _isWordMode ? BuildWordHint() : _current.Hint;
        HintText.Text = isNews ? $"来源：{_current.SourceName} · {_current.Hint}" : hint;
        HintText.FontSize = _isWordMode ? 15.5 : 14.5;
        HintText.Visibility = isNews || (!sentenceMode && !dictation && !string.IsNullOrWhiteSpace(hint))
            ? Visibility.Visible : Visibility.Collapsed;
        AnswerChinese.Text = sentenceMode ? PracticeChinese : _current.Chinese;
        bool wordCardWithSentence = _isWordMode && _currentWord is { HasSentence: true };
        AnswerChineseRow.Visibility = wordCardWithSentence || isNews ? Visibility.Collapsed : Visibility.Visible;

        AnswerSourceRow.Visibility = isNews ? Visibility.Visible : Visibility.Collapsed;
        AnswerSourceName.Text = isNews ? _current.SourceName : "";
        AnswerSourceTitle.Text = isNews ? _current.SourceTitle : "";
        AnswerSourceLink.Visibility = isNews && !string.IsNullOrWhiteSpace(_current.SourceUrl)
            ? Visibility.Visible : Visibility.Collapsed;
        NoteBox.Text = DataStore.GetNote(_current.Id);

        PopulateSentenceContext();
        BuildSlots();
        UpdateDifficultyUi();
        UpdateInputTip();

        if (dictation || _difficulty == Difficulty.Easy || (_isWordMode && UserSettings.Current.AutoSpeak))
            Dispatcher.BeginInvoke(new Action(SpeakCurrent), DispatcherPriority.Background);

        ScheduleInputFocus();
        _suppressText = false;
    }

    private string PreloadText(SentenceItem item)
    {
        if (_isWordMode && _wordById.TryGetValue(item.Id, out WordPracticeItem? word)
            && !string.IsNullOrWhiteSpace(word.SentenceFull))
            return word.SentenceFull;
        return item.English;
    }

    private bool UsesSentenceUnit => _kind is PracticeKind.Chunk or PracticeKind.Cloze or PracticeKind.Reading;

    private string PracticeSentence =>
        UsesSentenceUnit && _isWordMode && _currentWord is { HasSentence: true }
            ? _currentWord.SentenceFull
            : _current?.English ?? "";

    private string PracticeChinese =>
        UsesSentenceUnit && _isWordMode && _currentWord is { HasSentence: true }
            && !string.IsNullOrWhiteSpace(_currentWord.SentenceZh)
            ? _currentWord.SentenceZh
            : _current?.Chinese ?? "";

    private string ExpectedAnswer
    {
        get
        {
            if (!UsesSentenceUnit) return _current?.English ?? "";
            if (_kind == PracticeKind.Cloze && _isWordMode && _currentWord is { HasSentence: true })
                return _currentWord.Word;
            return PracticeSentence;
        }
    }

    /// <summary>词模式的提示行：音标 + 词性 + 进度。卡片模式下音标已经在卡里，这里不重复。</summary>
    private string BuildWordHint()
    {
        if (_currentWord == null) return "看中文意思，拼出这个单词";
        bool cardMode = _currentWord.HasSentence && UserSettings.Current.ShowSentenceContext;

        var parts = new List<string>();
        if (cardMode)
        {
            // 音标和词性已经在卡片上了，这一行只交代进度，别再重复一遍
            parts.Add($"第 {_index + 1} / {_queue.Count} 词");
            return string.Join("　", parts);
        }
        if (UserSettings.Current.ShowPhoneticHint && !string.IsNullOrWhiteSpace(_currentWord.Phonetic))
            parts.Add(_currentWord.Phonetic);
        if (!string.IsNullOrWhiteSpace(_currentWord.PartOfSpeech))
            parts.Add(_currentWord.PartOfSpeech);
        parts.Add($"第 {_index + 1} / {_queue.Count} 词");
        return string.Join("　", parts);
    }

    /// <summary>
    /// 句学词的题干层：整句英文（只挖目标词）+ 整句中文 + 同句还能抓到哪些词。
    /// 语境给足，考点只有一个词——这才是「在句子里学词」，而不是背词表。
    /// </summary>
    private void PopulateSentenceContext()
    {
        SentenceContextPanel.Visibility = Visibility.Collapsed;
        PeerPanel.Children.Clear();
        if (UsesSentenceUnit) return;

        bool cardMode = _isWordMode && _currentWord is { HasSentence: true }
                        && UserSettings.Current.ShowSentenceContext;
        WordSlotsPanel.Margin = new Thickness(0, cardMode ? 26 : (_isWordMode ? 30 : 48), 0, 0);

        if (!_isWordMode || _currentWord == null) return;
        if (!UserSettings.Current.ShowSentenceContext || !_currentWord.HasSentence) return;

        SentenceZhText.Text = _currentWord.SentenceZh ?? "";
        SentenceZhText.Visibility = string.IsNullOrWhiteSpace(_currentWord.SentenceZh)
            ? Visibility.Collapsed : Visibility.Visible;

        if (_currentWord.PeerCount > 1)
        {
            PeerPanel.Children.Add(MakePill($"这句能抓到 {_currentWord.PeerCount} 个词",
                (Brush)FindResource("LimeFillBrush")));
            if (!string.IsNullOrWhiteSpace(_currentWord.PeersLine))
            {
                PeerPanel.Children.Add(new TextBlock
                {
                    Text = _currentWord.PeersLine,
                    FontSize = 16.5,
                    Foreground = (Brush)FindResource("MutedBrush"),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(4, 0, 0, 4),
                    TextWrapping = TextWrapping.Wrap
                });
            }
        }

        SentenceContextPanel.Visibility = Visibility.Visible;
    }

    private Border MakePill(string text, Brush background, double fontSize = 16)
    {
        var border = new Border
        {
            Background = background,
            BorderBrush = (Brush)FindResource("InkBrush"),
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(11, 5, 11, 5),
            Margin = new Thickness(0, 0, 8, 4),
            VerticalAlignment = VerticalAlignment.Center
        };
        border.Child = new TextBlock
        {
            Text = text, FontSize = fontSize, FontWeight = FontWeights.Bold,
            Foreground = (Brush)FindResource("InkBrush")
        };
        return border;
    }

    private void BuildSlots()
    {
        if (_current == null) return;

        if (_kind == PracticeKind.FreeTranslate)
        {
            FreeInputPanel.Visibility = Visibility.Visible;
            FreeInputBox.Text = "";
            FreeInputBox.Foreground = (Brush)FindResource("InkBrush");
            FreeInputBox.BorderBrush = (Brush)FindResource("OutlineBrush");
            FreePlaceholder.Visibility = Visibility.Visible;
            FreeHintText.Text = "想到什么写什么，意思对就算过；不要求逐字一样";
            FreeHintText.Foreground = (Brush)FindResource("MutedBrush");
            return;
        }

        if (UsesSentenceUnit)
        {
            BuildSentenceModeInput();
            return;
        }

        ChunkInputPanel.Visibility = Visibility.Collapsed;
        ClozeInputPanel.Visibility = Visibility.Collapsed;
        ReadingInputPanel.Visibility = Visibility.Collapsed;

        // 简单档不是字母格：整句只挖一个关键词，填这一个空就够了。
        if (_difficulty == Difficulty.Easy)
        {
            BuildEasyCloze();
            return;
        }

        // 词题 + 开着语境：整句铺成成分卡片，目标词那一格是输入框（版式对齐答案页）
        if (_isWordMode && _currentWord is { HasSentence: true } && UserSettings.Current.ShowSentenceContext)
        {
            BuildSentenceCardSlots();
            return;
        }

        if (_difficulty == Difficulty.Normal) { BuildWordSlots(); return; }
        if (_difficulty == Difficulty.Hard) return; // 困难：整句输入框
        BuildLetterSlots();                          // 兜底：旧字母格
    }

    /// <summary>
    /// 简单档 = 整句挖空：只留一个关键词的空，填这个词，不再按字母拆。
    /// 词题优先挖当前词，句题挑句子里最有实义的一个词。
    /// </summary>
    private void BuildEasyCloze()
    {
        if (_current == null) return;

        string sentence = _isWordMode && _currentWord != null
            ? (!string.IsNullOrWhiteSpace(_currentWord.SentenceFull)
                ? _currentWord.SentenceFull
                : (!string.IsNullOrWhiteSpace(_currentWord.Example) ? _currentWord.Example : _current.English))
            : _current.English;

        WordToken? target = null;
        if (_isWordMode && _currentWord != null)
        {
            string answerForm = _currentWord.Word;
            if (!string.IsNullOrWhiteSpace(_currentWord.SentenceFull))
                VocabStore.TryBlank(_currentWord.SentenceFull, _currentWord.Word, out _, out answerForm, out _);
            target = new WordToken
            {
                Text = answerForm,
                Phonetic = _currentWord.Phonetic,
                PartOfSpeech = _currentWord.PartOfSpeech,
                Meaning = _currentWord.Chinese,
                Grammar = _currentWord.Grammar
            };
        }
        else
        {
            target = _current.GetWords()
                .FirstOrDefault(t => IsContentWord(t.Text) && !string.IsNullOrWhiteSpace(t.Meaning))
                ?? _current.GetWords().FirstOrDefault(t => IsContentWord(t.Text))
                ?? _current.GetWords().FirstOrDefault(t => !string.IsNullOrWhiteSpace(t.Meaning));
        }

        _easyTarget = CleanLetters(target?.Text ?? "");
        _easyCloze = _easyTarget.Length > 0 && !string.IsNullOrWhiteSpace(sentence);
        if (!_easyCloze)
        {
            // 句子或词太短时不硬挖，退回按词分格，至少能作答。
            BuildWordSlots();
            return;
        }

        WordSlotsPanel.Children.Clear();
        WordSlotsPanel.Visibility = Visibility.Collapsed;
        HardInputArea.Visibility = Visibility.Collapsed;
        SentenceContextPanel.Visibility = Visibility.Collapsed;
        PeerPanel.Children.Clear();
        ClozeInputPanel.Visibility = Visibility.Visible;
        ClozePrompt.Text = BuildSingleBlankPrompt(sentence, _easyTarget);
        ClozeHintText.Text = "只填被挖空的词，忽略大小写与标点";
        ClozeInputBox.Text = "";
        ClozeInputBox.Foreground = (Brush)FindResource("InkBrush");
        ClozeInputBox.BorderBrush = (Brush)FindResource("OutlineBrush");
    }

    private static bool IsContentWord(string raw)
    {
        string w = CleanLetters(raw);
        if (w.Length < 3) return false;
        return !new[]
        {
            "a", "an", "the", "and", "or", "but", "to", "of", "in", "on", "at", "for", "with",
            "is", "are", "was", "were", "be", "been", "being", "it", "this", "that", "these", "those",
            "i", "you", "he", "she", "we", "they", "my", "your", "his", "her", "our", "their",
            "as", "by", "from", "not", "do", "does", "did", "have", "has", "had", "can", "could",
            "will", "would", "should", "may", "might", "must", "am", "me", "him", "us", "them"
        }.Contains(w);
    }

    /// <summary>把句子里指定词替换成一条空线；找不到就退而挖最长的词。</summary>
    private static string BuildSingleBlankPrompt(string sentence, string target)
    {
        string cleanTarget = CleanLetters(target);
        foreach (Match match in Regex.Matches(sentence, @"[A-Za-z]+(?:['’][A-Za-z]+)?"))
        {
            if (string.Equals(CleanLetters(match.Value), cleanTarget, StringComparison.OrdinalIgnoreCase))
                return sentence[..match.Index] + "____" + sentence[(match.Index + match.Length)..];
        }

        Match longest = Regex.Matches(sentence, @"[A-Za-z]+(?:['’][A-Za-z]+)?")
            .Cast<Match>().OrderByDescending(m => m.Length).FirstOrDefault()!;
        return longest == null
            ? sentence
            : sentence[..longest.Index] + "____" + sentence[(longest.Index + longest.Length)..];
    }

    // ==================== 四练：拼句 / 填空 / 跟打 ====================

    private void BuildSentenceModeInput()
    {
        WordSlotsPanel.Children.Clear();
        WordSlotsPanel.Visibility = Visibility.Collapsed;
        HardInputArea.Visibility = Visibility.Collapsed;
        ChunkInputPanel.Visibility = _kind == PracticeKind.Chunk ? Visibility.Visible : Visibility.Collapsed;
        ClozeInputPanel.Visibility = _kind == PracticeKind.Cloze ? Visibility.Visible : Visibility.Collapsed;
        ReadingInputPanel.Visibility = _kind == PracticeKind.Reading ? Visibility.Visible : Visibility.Collapsed;

        if (_kind == PracticeKind.Chunk) BuildChunkPuzzle();
        if (_kind == PracticeKind.Cloze)
        {
            ClozePrompt.Text = _isWordMode && _currentWord is { HasSentence: true }
                ? _currentWord.SentenceBlank
                : BuildClozePrompt(PracticeSentence);
            ClozeHintText.Text = _isWordMode && _currentWord is { HasSentence: true }
                ? "只补空格处的词，忽略大小写"
                : "补全整句，忽略大小写与标点";
            ClozeInputBox.Text = "";
            ClozeInputBox.Foreground = (Brush)FindResource("InkBrush");
            ClozeInputBox.BorderBrush = (Brush)FindResource("OutlineBrush");
        }
        if (_kind == PracticeKind.Reading)
        {
            ReadingPrompt.Text = PracticeSentence;
            ReadingInputBox.Text = "";
            ReadingInputBox.Foreground = (Brush)FindResource("InkBrush");
            ReadingInputBox.BorderBrush = (Brush)FindResource("OutlineBrush");
        }
    }

    private void BuildChunkPuzzle()
    {
        _chunkTexts = SplitIntoChunks(PracticeSentence);
        _chunkOrder.Clear();
        _chunkBankOrder.Clear();
        for (int i = 0; i < _chunkTexts.Length; i++) _chunkBankOrder.Add(i);
        for (int i = _chunkBankOrder.Count - 1; i > 0; i--)
        {
            int j = Random.Shared.Next(i + 1);
            (_chunkBankOrder[i], _chunkBankOrder[j]) = (_chunkBankOrder[j], _chunkBankOrder[i]);
        }

        ChunkPrompt.Text = PracticeChinese;
        ChunkMsg.Text = "";
        ChunkAnswerPlaceholder.Visibility = Visibility.Visible;

        ChunkBankPanel.Children.Clear();
        ChunkAnswerPanel.Children.Clear();

        for (int i = 0; i < _chunkBankOrder.Count; i++)
        {
            int index = _chunkBankOrder[i];
            var button = MakeChunkChip(_chunkTexts[index]);
            button.Click += (_, _) => AddChunk(index);
            ChunkBankPanel.Children.Add(button);
        }
        RenderChunkAnswer();
    }

    private void RenderChunkAnswer()
    {
        ChunkAnswerPanel.Children.Clear();
        ChunkAnswerPlaceholder.Visibility = _chunkOrder.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        for (int i = 0; i < _chunkOrder.Count; i++)
        {
            int orderIndex = i;
            int chunkIndex = _chunkOrder[i];
            var button = MakeChunkChip(_chunkTexts[chunkIndex], selected: true);
            button.Click += (_, _) => RemoveChunk(orderIndex);
            ChunkAnswerPanel.Children.Add(button);
        }

        // 上方只保留还没选的积木；顺序信息在下方答案条里
        ChunkBankPanel.Children.Clear();
        foreach (int index in _chunkBankOrder)
        {
            if (_chunkOrder.Contains(index)) continue;
            int chunkIndex = index;
            var button = MakeChunkChip(_chunkTexts[chunkIndex]);
            button.Click += (_, _) => AddChunk(chunkIndex);
            ChunkBankPanel.Children.Add(button);
        }
    }

    private Button MakeChunkChip(string text, bool selected = false)
    {
        var button = new Button
        {
            Content = text,
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            Padding = new Thickness(12, 7, 12, 7),
            Margin = new Thickness(0, 0, 8, 8),
            Cursor = Cursors.Hand,
            Background = (Brush)FindResource(selected ? "LimeBrush" : "SurfaceAltBrush"),
            Foreground = (Brush)FindResource(selected ? "OnAccentBrush" : "InkBrush"),
            BorderBrush = (Brush)FindResource("OutlineBrush"),
            BorderThickness = new Thickness(1.5),
            ToolTip = selected ? "点击撤回这块" : "点击按顺序放进去"
        };
        return button;
    }

    private void AddChunk(int index)
    {
        if (index < 0 || index >= _chunkTexts.Length || _chunkOrder.Contains(index)) return;
        _chunkOrder.Add(index);
        ChunkMsg.Text = "";
        RenderChunkAnswer();
    }

    private void RemoveChunk(int orderIndex)
    {
        if (orderIndex < 0 || orderIndex >= _chunkOrder.Count) return;
        _chunkOrder.RemoveAt(orderIndex);
        ChunkMsg.Text = "";
        RenderChunkAnswer();
    }

    private string BuildChunkSentence() =>
        string.Join(" ", _chunkOrder.Select(i => _chunkTexts[i]));

    private void SentenceInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        SubmitAnswer();
    }

    private static string BuildClozePrompt(string sentence)
    {
        if (string.IsNullOrWhiteSpace(sentence)) return "";

        string[] stop = new[]
        {
            "a", "an", "the", "and", "or", "but", "to", "of", "in", "on", "at", "for", "with",
            "is", "are", "was", "were", "be", "been", "being", "it", "this", "that", "these", "those",
            "i", "you", "he", "she", "we", "they", "my", "your", "his", "her", "our", "their",
            "as", "by", "from", "not", "do", "does", "did", "have", "has", "had", "can", "could",
            "will", "would", "should", "may", "might", "must"
        };
        var builder = new System.Text.StringBuilder();
        int cursor = 0;
        int contentIndex = 0;
        int blanked = 0;
        foreach (Match match in Regex.Matches(sentence, @"[A-Za-z]+(?:['’][A-Za-z]+)?"))
        {
            builder.Append(sentence, cursor, match.Index - cursor);
            string word = match.Value;
            bool isContent = word.Length >= 3 && !stop.Contains(word.ToLowerInvariant());
            if (isContent) contentIndex++;
            bool shouldBlank = isContent && contentIndex % 2 == 0;
            if (shouldBlank)
            {
                builder.Append("____");
                blanked++;
            }
            else
            {
                builder.Append(word);
            }
            cursor = match.Index + match.Length;
        }
        builder.Append(sentence, cursor, sentence.Length - cursor);
        if (blanked == 0)
        {
            string longest = Regex.Matches(sentence, @"[A-Za-z]+")
                .Cast<Match>().OrderByDescending(m => m.Length).FirstOrDefault()?.Value ?? "";
            if (!string.IsNullOrEmpty(longest))
                return Regex.Replace(sentence, $@"\b{Regex.Escape(longest)}\b", "____", RegexOptions.IgnoreCase);
        }
        return builder.ToString();
    }

    private static string[] SplitIntoChunks(string sentence)
    {
        if (string.IsNullOrWhiteSpace(sentence)) return Array.Empty<string>();

        ChunkSentence? exact = ChunkStore.All.FirstOrDefault(s =>
            NormalizeLetters(s.En) == NormalizeLetters(sentence));
        if (exact is { Chunks.Count: >= 2 })
            return exact.Chunks.Select(c => c.Text.Trim()).Where(t => t.Length > 0).ToArray();

        string[] words = Regex.Split(sentence.Trim(), @"\s+")
            .Where(w => w.Length > 0).ToArray();
        if (words.Length <= 2) return words;

        // 没有现成语块数据时，按“三词一块 + 标点收尾”切；至少保证不是一整句一块
        var groups = new List<string>();
        var current = new List<string>();
        foreach (string word in words)
        {
            current.Add(word);
            bool endPunct = Regex.IsMatch(word, @"[,;:.!?]$");
            if (endPunct || current.Count >= 3)
            {
                groups.Add(string.Join(" ", current));
                current.Clear();
            }
        }
        if (current.Count > 0) groups.Add(string.Join(" ", current));

        if (groups.Count >= 2 && !groups[^1].Contains(' '))
        {
            groups[^2] = groups[^2] + " " + groups[^1];
            groups.RemoveAt(groups.Count - 1);
        }
        while (groups.Count > 6)
        {
            int merge = groups.Count / 2;
            groups[merge - 1] = groups[merge - 1] + " " + groups[merge];
            groups.RemoveAt(merge);
        }
        return groups.ToArray();
    }

    /// <summary>
    /// 整句卡片式的填空：每个词一张卡（音标 / 词 / 词性），只有目标词那一张是输入框。
    /// 语境全给你，答案只有一个空——这是「句学词」在界面上的样子。
    /// </summary>
    private void BuildSentenceCardSlots()
    {
        if (_currentWord == null) return;
        WordPracticeItem item = _currentWord;
        List<WordToken> tokens = SentenceIndex.Describe(item.SentenceFull);
        VocabStore.TryBlank(item.SentenceFull, item.Word, out _, out string answerForm, out _);

        string targetCore = CleanLetters(answerForm);
        bool first = true;
        string lastSlot = "";
        SyntaxReport? syntax = SentenceBubbles.Analyze(item.SentenceFull);

        for (int i = 0; i < tokens.Count; i++)
        {
            WordToken token = tokens[i];
            string core = CleanLetters(token.Text);
            bool isTarget = first && string.Equals(core, targetCore, StringComparison.OrdinalIgnoreCase);
            if (isTarget) first = false;
            string slot = SlotAt(syntax, i, core);
            bool showSlot = !string.IsNullOrWhiteSpace(slot) && slot != lastSlot;
            if (isTarget) showSlot = !string.IsNullOrWhiteSpace(slot);

            WordSlotsPanel.Children.Add(isTarget
                ? BuildInputCard(token, core, slot, showSlot)
                : BuildStaticCard(token, slot, showSlot));
            lastSlot = slot;
        }
    }

    private static string SlotAt(SyntaxReport? report, int index, string core)
    {
        if (report == null || report.Tokens.Count == 0) return "";
        if (index < report.Tokens.Count &&
            string.Equals(CleanLetters(report.Tokens[index].Text), core, StringComparison.OrdinalIgnoreCase))
            return report.Tokens[index].Slot;
        SyntaxToken? match = report.Tokens.FirstOrDefault(t =>
            string.Equals(CleanLetters(t.Text), core, StringComparison.OrdinalIgnoreCase));
        return match?.Slot ?? "";
    }

    private static DropShadowEffect SoftStickerShadow(bool coral)
    {
        // 贴纸感：轻、软、往下落一点；不再用 0 模糊的黑硬投影
        return new DropShadowEffect
        {
            BlurRadius = coral ? 14 : 18,
            ShadowDepth = 3,
            Direction = 270,
            Color = coral ? Color.FromRgb(214, 104, 78) : Color.FromRgb(82, 64, 46),
            Opacity = coral ? 0.16 : 0.12
        };
    }

    /// <summary>
    /// 非考点词：也是泡泡——上挂词性、中放词、下垂中文。
    ///
    /// 这里给中文是故意的：练习只挖一个空，其他词不是答案，
    /// 把整句意思铺在眼前，注意力才能全留给那个要填的词。
    /// </summary>
    private Border BuildStaticCard(WordToken token, string slot, bool showSlot = true)
    {
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };

        string pos = token.PartOfSpeech;
        string slotName = SentenceBubbles.SlotName(slot);
        string top = showSlot && !string.IsNullOrWhiteSpace(slotName)
            ? (string.IsNullOrWhiteSpace(pos) ? slotName : slotName + " · " + pos)
            : pos;
        if (!string.IsNullOrWhiteSpace(top))
            stack.Children.Add(new TextBlock
            {
                Text = top, FontSize = 16, FontWeight = FontWeights.SemiBold,
                Foreground = showSlot && !string.IsNullOrWhiteSpace(slot)
                    ? SentenceBubbles.SlotBrush(slot)
                    : SentenceBubbles.Tint(SentenceBubbles.Ink, 190),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 2)
            });

        var bubble = new Border
        {
            Background = (Brush)FindResource("SurfaceAltBrush"),
            BorderBrush = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, 7, 14, 8),
            HorizontalAlignment = HorizontalAlignment.Center,
            MinWidth = Math.Max(62, token.Text.Length * 12 + 28),
            Effect = SoftStickerShadow(false)
        };
        bubble.Child = new TextBlock
        {
            Text = token.Text, FontSize = 25, FontWeight = FontWeights.Bold,
            Foreground = (Brush)FindResource("InkBrush"),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        stack.Children.Add(bubble);

        string zh = SentenceBubbles.ShortZhFor(
            CleanLetters(token.Text).ToLowerInvariant(), token.Meaning, CleanLetters(token.Text), pos);
        if (zh.Length > 0)
            stack.Children.Add(new TextBlock
            {
                Text = zh, FontSize = 17.5, Foreground = (Brush)FindResource("MutedBrush"),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap,
                MaxWidth = 150, Margin = new Thickness(0, 3, 0, 0)
            });

        var card = new Border
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            Margin = new Thickness(0, 0, 10, 10),
            Child = stack
        };
        card.Cursor = Cursors.Hand;
        card.ToolTip = "点词看释义";
        card.MouseLeftButtonUp += (_, _) => ShowWordCard(token.Text, token);
        return card;
    }

    /// <summary>
    /// 考点词：同样是泡泡，只是心是空的，等着被填。
    /// 上挂音标（或「填这里」），下垂词性——和旁边的泡泡一个家族，
    /// 但它空着，一眼就知道这一句只挖了这一个洞。
    /// </summary>
    private Border BuildInputCard(WordToken token, string core, string slot, bool showSlot = true)
    {
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };

        string topText = _difficulty == Difficulty.Hard
            ? "填这里"
            : UserSettings.Current.ShowPhoneticHint && !string.IsNullOrWhiteSpace(token.Phonetic)
                ? token.Phonetic
                : "填这里";
        string slotName = SentenceBubbles.SlotName(slot);
        if (showSlot && !string.IsNullOrWhiteSpace(slotName))
            topText = slotName + " · " + topText;
        stack.Children.Add(new TextBlock
        {
            Text = topText, FontSize = 16, FontWeight = FontWeights.SemiBold,
            FontFamily = new FontFamily("Consolas"),
            Foreground = showSlot && !string.IsNullOrWhiteSpace(slot)
                ? SentenceBubbles.SlotBrush(slot)
                : (Brush)FindResource("MutedBrush"),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 2)
        });

        var box = new TextBox
        {
            FontSize = 26, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Consolas"),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            Padding = new Thickness(0, 2, 0, 1), CaretBrush = (Brush)FindResource("CoralBrush"),
            Foreground = (Brush)FindResource("InkBrush"), IsUndoEnabled = false,
            MinWidth = Math.Max(92, core.Length * 16)
        };

        var inner = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        inner.Children.Add(box);
        inner.Children.Add(new Border
        {
            Height = 2.4, Width = Math.Max(46, core.Length * 9), CornerRadius = new CornerRadius(2),
            Background = (Brush)FindResource("CoralBrush"),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 2, 0, 3)
        });

        var card = new Border
        {
            Background = (Brush)FindResource("CardBrush"),
            BorderBrush = (Brush)FindResource("CoralBrush"),
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(16, 9, 16, 10),
            HorizontalAlignment = HorizontalAlignment.Center,
            MinWidth = Math.Max(124, core.Length * 18 + 30),
            Child = inner,
            Effect = SoftStickerShadow(true)
        };

        var wb = new WordBox
        {
            WordIndex = 0, Target = core, Box = box, Underline = card,
            Accent = (Brush)FindResource("CoralBrush")
        };
        box.Tag = wb;
        if (_difficulty == Difficulty.Easy && core.Length > 0)
        {
            // 简单档在句学词模式里给首字母，保留语境但不让空太难
            box.Text = core[..1];
        }
        box.TextChanged += WordBox_TextChanged;
        box.PreviewKeyDown += WordBox_PreviewKeyDown;
        _wordBoxes.Add(wb);

        stack.Children.Add(card);

        if (_difficulty != Difficulty.Hard && !string.IsNullOrWhiteSpace(token.PartOfSpeech))
            stack.Children.Add(new TextBlock
            {
                Text = token.PartOfSpeech, FontSize = 15, FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("MutedBrush"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 3, 0, 0)
            });

        return new Border
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            Margin = new Thickness(0, 0, 10, 10),
            Child = stack
        };
    }

    /// <summary>普通难度：每个单词一个输入框+下划线（对齐句乐部真实布局）。</summary>
    private void BuildWordSlots()
    {
        if (_current == null) return;
        var tokens = _current.English.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var brushInk = (Brush)FindResource("InkBrush");

        for (int wi = 0; wi < tokens.Length; wi++)
        {
            string target = CleanLetters(tokens[wi]);
            if (target.Length == 0) continue;

            // 下划线宽度随词长自适应（普通档只提示词数，长度参考真实词长但不显示字母）
            double width = Math.Max(56, target.Length * 17 + 16);
            var underline = new Border
            {
                Width = width, Height = 56, Margin = new Thickness(0, 0, 12, 0),
                BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#D7DCE5")!),
                BorderThickness = new Thickness(0, 0, 0, 2.5),
                Background = Brushes.Transparent
            };
            var box = new TextBox
            {
                FontSize = 27, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Consolas"),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                Padding = new Thickness(0, 0, 0, 4), CaretBrush = brushInk,
                Foreground = brushInk, IsUndoEnabled = false
            };
            var wb = new WordBox { WordIndex = wi, Target = target, Box = box, Underline = underline };
            box.Tag = wb;
            box.TextChanged += WordBox_TextChanged;
            box.PreviewKeyDown += WordBox_PreviewKeyDown;
            underline.Child = box;
            _wordBoxes.Add(wb);
            WordSlotsPanel.Children.Add(underline);
        }
    }

    private void BuildLetterSlots()
    {
        if (_current == null) return;
        var tokens = _current.English.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);

        for (int wi = 0; wi < tokens.Length; wi++)
        {
            string letters = CleanLetters(tokens[wi]);
            if (letters.Length == 0) continue;
            var wordBoxes = new List<LetterBox>();
            var group = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 0) };
            for (int li = 0; li < letters.Length; li++)
            {
                double width = _difficulty == Difficulty.Easy ? 30 : 24;
                var cell = new Border
                {
                    Width = width, Height = 46, Margin = new Thickness(1, 0, 1, 0),
                    BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#D7DCE5")!),
                    BorderThickness = new Thickness(0, 0, 0, 2.5),
                    Background = Brushes.Transparent
                };
                var grid = new Grid();
                var ghost = new TextBlock
                {
                    Text = _difficulty == Difficulty.Easy ? letters[li].ToString().ToUpperInvariant() : "",
                    FontSize = 21, FontFamily = new FontFamily("Consolas"),
                    Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#C7CDD8")!),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    IsHitTestVisible = false
                };
                var box = new TextBox
                {
                    MaxLength = 1, FontSize = 22, FontWeight = FontWeights.SemiBold,
                    FontFamily = new FontFamily("Consolas"),
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                    Padding = new Thickness(0, 0, 0, 4), CaretBrush = Brushes.Transparent,
                    Foreground = (Brush)FindResource("InkBrush"),
                    IsUndoEnabled = false
                };
                var lb = new LetterBox { WordIndex = wi, LetterIndex = li, Target = letters[li], Box = box, Ghost = ghost, Cell = cell };
                box.Tag = lb;
                box.TextChanged += LetterBox_TextChanged;
                box.PreviewKeyDown += LetterBox_PreviewKeyDown;
                grid.Children.Add(ghost);
                grid.Children.Add(box);
                cell.Child = grid;
                group.Children.Add(cell);
                wordBoxes.Add(lb);
                _flat.Add(lb);
            }
            _words.Add(wordBoxes);
            WordSlotsPanel.Children.Add(group);
        }
    }

    private void UpdateDifficultyUi()
    {
        if (_kind == PracticeKind.FreeTranslate)
        {
            WordSlotsPanel.Visibility = Visibility.Collapsed;
            HardInputArea.Visibility = Visibility.Collapsed;
            return;
        }

        if (UsesSentenceUnit)
        {
            WordSlotsPanel.Visibility = Visibility.Collapsed;
            HardInputArea.Visibility = Visibility.Collapsed;
            return;
        }

        bool cardMode = IsSentenceCardMode;
        bool hard = _difficulty == Difficulty.Hard && !cardMode;
        bool easy = _difficulty == Difficulty.Easy && _easyCloze;
        WordSlotsPanel.Visibility = hard || easy ? Visibility.Collapsed : Visibility.Visible;
        HardInputArea.Visibility = hard ? Visibility.Visible : Visibility.Collapsed;
        if (hard) HardInputBox.Text = "";

        DiffAuto.ToolTip = _autoDifficulty
            ? $"自动难度：本题按熟练度选择「{DifficultyName(_difficulty)}」"
            : "按熟练度自动选择：新词普通，熟练后困难，连错降为简单";
    }

    private bool IsSentenceCardMode =>
        _isWordMode && _currentWord is { HasSentence: true } && UserSettings.Current.ShowSentenceContext;

    private static string DifficultyName(Difficulty difficulty) => difficulty switch
    {
        Difficulty.Easy => "简单",
        Difficulty.Hard => "困难",
        _ => "普通"
    };

    private Difficulty ChooseAutoDifficulty(SentenceItem item)
    {
        int level = 0;
        int lapses = 0;
        if (_isWordMode)
        {
            level = VocabStore.GetLevel(item.Id);
            lapses = VocabStore.GetLapses(item.Id);
        }
        else if (DataStore.Data.Memory.TryGetValue(item.Id, out SentenceMemory? memory))
        {
            level = memory.Level;
            lapses = memory.Lapses;
        }

        // 反复出错的词先降难度，避免连续挫败；熟练后再撤掉提示。
        if (lapses >= 2) return Difficulty.Easy;
        if (level >= 2) return Difficulty.Hard;
        return Difficulty.Normal;
    }

    // ==================== 词格输入交互（普通模式） ====================

    private void WordBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressText || _phase != PracticePhase.Input) return;
        if (sender is not TextBox box || box.Tag is not WordBox wb) return;
        // 输入过程中不判红：统一用墨色；提交后才逐词判红。用户订正输入时清除红色标记。
        box.Foreground = (Brush)FindResource("InkBrush");
        wb.Underline.BorderBrush = wb.Accent;
        if (_wrongMarked && !string.IsNullOrWhiteSpace(box.Text))
        {
            // 有错误待订正：输入保持中性色，直到再次提交统一判定
        }
    }

    private void WordBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox box || box.Tag is not WordBox wb) return;
        int i = _wordBoxes.IndexOf(wb);

        if (e.Key == Key.Space)
        {
            e.Handled = true;
            if (i >= 0 && i + 1 < _wordBoxes.Count) _wordBoxes[i + 1].Box.Focus();
        }
        else if (e.Key == Key.Back && string.IsNullOrEmpty(box.Text))
        {
            e.Handled = true;
            if (i > 0) { _wordBoxes[i - 1].Box.Focus(); _wordBoxes[i - 1].Box.CaretIndex = _wordBoxes[i - 1].Box.Text.Length; }
        }
        else if (e.Key == Key.Left)
        {
            e.Handled = true;
            if (i > 0) _wordBoxes[i - 1].Box.Focus();
        }
        else if (e.Key == Key.Right)
        {
            e.Handled = true;
            if (i >= 0 && i + 1 < _wordBoxes.Count) _wordBoxes[i + 1].Box.Focus();
        }
        else if (e.Key == Key.Enter)
        {
            e.Handled = true;
            SubmitAnswer();
        }
    }

    private void UpdateInputTip()
    {
        UserSettings settings = UserSettings.Current;
        string submit = settings.DisplayFor("submit");
        string speak = settings.DisplayFor("speak");
        string answer = settings.DisplayFor("showAnswer");

        if (_kind == PracticeKind.FreeTranslate)
        {
            InputTip.Visibility = Visibility.Visible;
            InputTip.Text = $"自由翻译 · 意思对就算过 · {submit} 提交 · {speak} 发音 · {answer} 看原句";
            return;
        }

        if (UsesSentenceUnit)
        {
            InputTip.Visibility = Visibility.Collapsed;
            InputTip.Text = _kind switch
            {
                PracticeKind.Chunk => "点击上方积木按顺序拼句 · 点已放好的积木撤回 · Enter 提交",
                PracticeKind.Cloze => $"补全整句 · 忽略大小写与标点 · {submit} 提交",
                PracticeKind.Reading => $"对照跟打 · 忽略大小写与标点 · {submit} 提交",
                _ => ""
            };
            return;
        }

        InputTip.Visibility = Visibility.Visible;

        // 整句卡片模式下没有「下一词」，提示要跟着场景换，不然全是废话
        bool cardMode = _isWordMode && _currentWord is { HasSentence: true }
                        && settings.ShowSentenceContext;
        if (_easyCloze)
        {
            InputTip.Text = $"填出被挖空的词 · 忽略大小写与标点 · {submit} 提交 · {speak} 发音";
            return;
        }
        if (cardMode)
        {
            InputTip.Text = $"{submit} 提交 · {speak} 发音 · {answer} 答案 · Backspace 删除";
            return;
        }

        InputTip.Text = _difficulty == Difficulty.Hard
            ? $"整句输入 · 忽略大小写与标点 · {submit} 提交 · {speak} 发音"
            : $"空格 跳到下一词 · ←/→ 移动 · Backspace 删除 · {submit} 提交 · {speak} 发音 · {answer} 答案";
    }

    private void FreeInput_TextChanged(object sender, TextChangedEventArgs e)
    {
        FreePlaceholder.Visibility = string.IsNullOrEmpty(FreeInputBox.Text)
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Mode_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressModeChange) return;
        _kind = ModeChunk.IsChecked == true ? PracticeKind.Chunk
              : ModeCloze.IsChecked == true ? PracticeKind.Cloze
              : ModeReading.IsChecked == true ? PracticeKind.Reading
              : ModeFree.IsChecked == true ? PracticeKind.FreeTranslate
              : ModeDictation.IsChecked == true ? PracticeKind.Dictation
              : PracticeKind.Translate;
        if (!IsLoaded) return;
        LoadCurrent();
    }

    private void Diff_Changed(object sender, RoutedEventArgs e)
    {
        if (DiffAuto.IsChecked == true)
        {
            _autoDifficulty = true;
        }
        else
        {
            _autoDifficulty = false;
            _difficulty = DiffHard.IsChecked == true ? Difficulty.Hard
                        : DiffEasy.IsChecked == true ? Difficulty.Easy : Difficulty.Normal;
        }

        if (!IsLoaded || _phase != PracticePhase.Input) return;
        LoadCurrent(); // 重建分格
    }

    // ==================== 分格输入交互 ====================

    private void LetterBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressText || _phase != PracticePhase.Input) return;
        if (sender is not TextBox box || box.Tag is not LetterBox lb) return;
        if (_suppressText) return;

        string value = box.Text;
        if (value.Length > 0)
        {
            char c = value[^1];
            bool ok = char.ToUpperInvariant(c) == char.ToUpperInvariant(lb.Target);
            box.Foreground = ok
                ? (Brush)FindResource("InkBrush")
                : (Brush)FindResource("DangerBrush");
            lb.Cell.BorderBrush = ok
                ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#9AA1AE")!)
                : (Brush)FindResource("DangerBrush");
            lb.Ghost.Visibility = Visibility.Collapsed;
            // 输入满自动跳下一格
            if (box.CaretIndex >= value.Length)
                Dispatcher.BeginInvoke(new Action(() => FocusNext(lb, false)), DispatcherPriority.Input);
        }
        else
        {
            box.Foreground = (Brush)FindResource("InkBrush");
            lb.Cell.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#D7DCE5")!);
            lb.Ghost.Visibility = _difficulty == Difficulty.Easy ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void LetterBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox box || box.Tag is not LetterBox lb) return;

        if (e.Key == Key.Space)
        {
            e.Handled = true;
            FocusNextWord(lb);
        }
        else if (e.Key == Key.Back)
        {
            _usedBackspace = true;
            if (string.IsNullOrEmpty(box.Text))
            {
                e.Handled = true;
                FocusPrev(lb, clearDestination: true);
            }
        }
        else if (e.Key == Key.Left)
        {
            e.Handled = true;
            FocusPrev(lb, clearDestination: false);
        }
        else if (e.Key == Key.Right)
        {
            e.Handled = true;
            FocusNext(lb, false);
        }
        else if (e.Key == Key.Enter)
        {
            e.Handled = true;
            SubmitAnswer();
        }
    }

    private void HardInput_TextChanged(object sender, TextChangedEventArgs e) { /* 困难模式实时判红无意义，整句提交 */ }
    private void HardInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { e.Handled = true; SubmitAnswer(); }
    }

    private void FocusFirstBox()
    {
        if (!IsVisible || _phase != PracticePhase.Input) return;

        TextBox? target = null;
        if (UsesSentenceUnit)
        {
            if (_kind == PracticeKind.Cloze) target = ClozeInputBox;
            else if (_kind == PracticeKind.Reading) target = ReadingInputBox;
        }
        else if (_easyCloze)
        {
            target = ClozeInputBox;
        }
        else if (_wordBoxes.Count > 0)
        {
            // 句学词卡片模式也会生成 _wordBoxes，不能因为难度是“困难”就去抓隐藏的大输入框
            target = _wordBoxes[0].Box;
        }
        else if (_flat.Count > 0)
        {
            target = _flat[0].Box;
        }
        else
        {
            target = HardInputBox;
        }

        if (target == null || !target.IsVisible) return;

        // 新题、换模式、从答案页回来时都把键盘焦点直接放到第一个空
        target.Focus();
        Keyboard.Focus(target);
        var focusScope = Window.GetWindow(this) as DependencyObject ?? this;
        FocusManager.SetFocusedElement(focusScope, target);
        target.CaretIndex = target.Text.Length;

        // 页面刚切换时焦点偶尔会被外层按钮抢走，等一轮输入队列后再兜一次
        target.Dispatcher.BeginInvoke(new Action(() =>
        {
            if (target.IsVisible && _phase == PracticePhase.Input)
            {
                target.Focus();
                Keyboard.Focus(target);
            }
        }), DispatcherPriority.Input);
    }

    public void FocusActiveInput()
    {
        if (_phase == PracticePhase.Input) FocusFirstBox();
    }

    private void ScheduleInputFocus()
    {
        Dispatcher.BeginInvoke(new Action(FocusFirstBox), DispatcherPriority.Loaded);
        Dispatcher.BeginInvoke(new Action(FocusFirstBox), DispatcherPriority.Input);
        Dispatcher.BeginInvoke(new Action(FocusFirstBox), DispatcherPriority.ApplicationIdle);

        // 点“开始练习/下一题”时按钮的 Click 事件会在页面加载后继续把焦点抢回去，
        // 再压一个短定时器，等按钮事件彻底走完再落焦点。
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            FocusFirstBox();
        };
        timer.Start();
    }

    private void FocusNext(LetterBox lb, bool clearDestination)
    {
        int i = _flat.IndexOf(lb);
        if (i < 0 || i + 1 >= _flat.Count) return;
        var next = _flat[i + 1];
        if (clearDestination) next.Box.Text = "";
        next.Box.Focus();
        next.Box.SelectAll();
    }

    private void FocusPrev(LetterBox lb, bool clearDestination)
    {
        int i = _flat.IndexOf(lb);
        if (i <= 0) return;
        var prev = _flat[i - 1];
        if (clearDestination) prev.Box.Text = "";
        prev.Box.Focus();
        prev.Box.CaretIndex = prev.Box.Text.Length;
    }

    private void FocusNextWord(LetterBox lb)
    {
        var word = _words.FirstOrDefault(w => w.Contains(lb));
        if (word == null) return;
        int wi = _words.IndexOf(word);
        if (wi + 1 < _words.Count && _words[wi + 1].Count > 0)
            _words[wi + 1][0].Box.Focus();
    }

    // ==================== 提交与判定 ====================

    /// <summary>
    /// 统一记账入口：句子题记句子账，词题记词账。
    /// 入门课程里一次拼对即算掌握，与课程解锁、覆盖率共用同一份词记忆。
    /// </summary>
    private void RecordResult(bool correct, int combo, string reason = "")
    {
        double responseSeconds = _questionWatch.Elapsed.TotalSeconds;
        _questionWatch.Stop();

        if (!_isWordMode && _stagePlan != null && _index < _stagePlan.Count
            && _current != null && _stageItemsSeen.Add(_current.Id))
        {
            string stage = _stagePlan[_index];
            (int answered, int correctCount) = _stageStats.TryGetValue(stage, out var stat) ? stat : (0, 0);
            _stageStats[stage] = (answered + 1, correctCount + (correct ? 1 : 0));
        }

        if (!_isWordMode)
        {
            Deck? itemDeck = CurrentDeck;
            if (itemDeck != null && _check == null) DataStore.MarkDeckSeen(itemDeck.Id, _current!.Id);
            Deck? sourceDeck = _check?.SourceDeck ?? itemDeck;
            // 裸说：没点过答案，第一次就把整句说出来/写对。只在「中译英 / 自由翻译」上算，
            // 拼句、听写、阅读那些不算「能说出来」。
            bool bareSay = correct && !_sawAnswer && !_sawHint && _submissionCount <= 1
                           && _kind is PracticeKind.Translate or PracticeKind.FreeTranslate;
            DataStore.RecordAnswer(_current!, correct, combo, responseSeconds,
                reason: reason,
                courseId: sourceDeck?.Id ?? "review",
                courseTitle: sourceDeck?.Title ?? "句子练习",
                bareSay: bareSay);
            // 句子账接进词账：练过的句子，把它里面认得出的词一并推进
            VocabStore.ApplySentenceFeedback(_current!.English, correct);
            return;
        }
        bool firstTry = correct && !_sawAnswer && _submissionCount <= 1;
        string wordCourse = _lessonNumber > 0
            ? $"入门 1000 词 · 第 {_lessonNumber} 课"
            : "背单词";
        VocabStore.RecordAnswer(_current!.Id, correct,
            markMastered: _lessonNumber > 0 && firstTry, responseSeconds: responseSeconds,
            reason: reason, courseId: _deck?.Id ?? "vocab", courseTitle: wordCourse);
    }

    /// <summary>首错原因：看答案优先；听写算没听清，拼句算词序，其余按拼错。</summary>
    private string WrongReason()
    {
        if (_sawAnswer) return MistakeBook.ReasonLookAnswer;
        if (_isWordMode) return MistakeBook.ReasonSpelling;
        return _kind switch
        {
            PracticeKind.Dictation => MistakeBook.ReasonListening,
            PracticeKind.Chunk => MistakeBook.ReasonOrder,
            _ => MistakeBook.ReasonSpelling
        };
    }

    private void Submit_Click(object sender, RoutedEventArgs e) => SubmitAnswer();

    // ==================== 卡住了：整句 → 句块 → 填一个词 → 整句 ====================

    private void Stuck_Click(object sender, RoutedEventArgs e)
    {
        if (_phase != PracticePhase.Input || _current == null) return;

        _stuckLevel++;
        if (_stuckLevel >= 3)
        {
            ShowAnswer_Click(sender, e);
            return;
        }
        _sawHint = true;

        StuckHintPanel.Visibility = Visibility.Visible;
        if (_stuckLevel == 1)
        {
            StuckHintTitle.Text = "第一档 · 先按块说：只给块的意思，不给英文";
            StuckHintText.Text = BuildChunkMeaningHint(_current.English);
        }
        else
        {
            StuckHintTitle.Text = "第二档 · 只补一个词：首字母给你了";
            StuckHintText.Text = MaskFirstLetter(_current.English);
        }
        InputBoxFocus();
    }

    /// <summary>把句子按语法角色切成 2–3 块，每块只报「中文意思 + 几个词」，不泄英文。</summary>
    private static string BuildChunkMeaningHint(string english)
    {
        List<WordToken> words = english
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(t => new WordToken
            {
                Text = t,
                Meaning = Lexicon.GetDetail(t).Meaning,
                Grammar = Lexicon.GetGrammar(t)
            })
            .ToList();

        var groups = new List<List<WordToken>>();
        if (words.Any(w => !string.IsNullOrWhiteSpace(w.Grammar)))
        {
            var current = new List<WordToken>();
            string lastRole = "";
            foreach (WordToken word in words)
            {
                string role = word.Grammar;
                if (current.Count > 0 && role != lastRole && role is "主语" or "谓语" or "状语")
                {
                    groups.Add(current);
                    current = new List<WordToken>();
                }
                current.Add(word);
                lastRole = role;
            }
            if (current.Count > 0) groups.Add(current);
        }
        if (groups.Count < 2)
        {
            int size = Math.Max(2, (int)Math.Ceiling(words.Count / 3.0));
            groups.Clear();
            for (int i = 0; i < words.Count; i += size)
                groups.Add(words.Skip(i).Take(size).ToList());
        }

        var parts = new List<string>();
        for (int i = 0; i < groups.Count; i++)
        {
            List<WordToken> group = groups[i];
            string meaning = string.Join("", group.Select(w => string.IsNullOrWhiteSpace(w.Meaning) ? "…" : w.Meaning));
            parts.Add($"{i + 1}. {meaning}（{group.Count} 词）");
        }
        return string.Join("　", parts) + "\n按这几块一块一块往外说，连成整句再提交。";
    }

    /// <summary>每个词只留首字母，其余变下划线；标点和冠词、功能词保留，避免把句子拆散。</summary>
    private static string MaskFirstLetter(string english)
    {
        var kept = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "a", "an", "the", "i", "you", "we", "he", "she", "it", "they", "to", "of", "in", "on", "at", "is", "am", "are" };
        var parts = new List<string>();
        foreach (string raw in english.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string core = raw.TrimEnd('.', ',', '!', '?', ';', ':');
            string tail = raw.Substring(core.Length);
            if (core.Length <= 2 || kept.Contains(core))
            {
                parts.Add(raw);
                continue;
            }
            parts.Add(core[0] + new string('_', core.Length - 1) + tail);
        }
        return string.Join(" ", parts);
    }

    private void InputBoxFocus()
    {
        if (_difficulty == Difficulty.Normal || IsSentenceCardMode)
        {
            if (_wordBoxes.Count > 0) _wordBoxes[0].Box.Focus();
        }
        else if (_words.Count > 0 && _words[0].Count > 0)
        {
            _words[0][0].Box.Focus();
        }
        else if (HardInputBox != null)
        {
            HardInputBox.Focus();
        }
    }

    private void ShowAnswer_Click(object sender, RoutedEventArgs e)
    {
        if (_phase != PracticePhase.Input || _current == null) return;
        _sawAnswer = true;   // 看答案按官方规则打断连击，并纳入错题
        _combo = 0;
        if (_submissionCount == 0)
        {
            _submissionCount = 1;
            _answered++;
            RecordResult(false, 0, MistakeBook.ReasonLookAnswer);
            if (_reinforcedIds.Add(_current.Id))
            {
                _wrongSentences.Add(_current);
                // 每日新闻保持固定 8 句；答错/看答案只记录，不把队列撑成 9+
                if (!_current.IsNews && _check == null) _queue.Add(_current);
            }
            _shell.RefreshChrome();
        }
        UpdateScoreUi(false);
        ShowAnswerPage("看答案", true);
    }

    private void SubmitAnswer()
    {
        if (_phase != PracticePhase.Input || _current == null) return;

        string typed;
        if (_kind == PracticeKind.FreeTranslate)
        {
            typed = FreeInputBox.Text;
        }
        else if (UsesSentenceUnit)
        {
            typed = _kind switch
            {
                PracticeKind.Chunk => BuildChunkSentence(),
                PracticeKind.Cloze => ClozeInputBox.Text,
                PracticeKind.Reading => ReadingInputBox.Text,
                _ => ""
            };
        }
        else if (_easyCloze)
        {
            typed = ClozeInputBox.Text;
        }
        else
        {
            typed = _difficulty == Difficulty.Hard && !IsSentenceCardMode
                ? HardInputBox.Text
                : BuildTypedSentence();
        }

        if (string.IsNullOrWhiteSpace(typed))
        {
            if (_kind == PracticeKind.Chunk) ChunkMsg.Text = "先把积木按顺序放进答案条";
            if (_easyCloze) ShowToast("先把挖空的词填上");
            return;
        }

        string expected = _easyCloze ? _easyTarget : ExpectedAnswer;
        double freeCoverage = 1;
        bool correct = _kind == PracticeKind.FreeTranslate
            ? FreeTranslation.IsAcceptable(expected, typed, out freeCoverage, out _)
            : NormalizeLetters(typed) == NormalizeLetters(expected);
        bool isFirstSubmission = _submissionCount == 0;
        if (isFirstSubmission)
        {
            _firstAttempt = typed.Trim();
            _firstAttemptWrong = !correct;
        }

        // ===== 答错：逐词/逐字母判红，停留输入页让用户订正（对齐句乐部真实行为） =====
        if (!correct && !_sawAnswer)
        {
            _submissionCount++;
            if (isFirstSubmission)
            {
                _answered++;
                _combo = 0;
                RecordResult(false, 0, WrongReason());
                if (_reinforcedIds.Add(_current.Id))
                {
                    _wrongSentences.Add(_current);
                    if (!_current.IsNews && _check == null) _queue.Add(_current);   // 本组末尾自动回炉一次
                }
                _shell.RefreshChrome();
            }
            _wrongMarked = true;
            if (UsesSentenceUnit) MarkSentenceWrong();
            else MarkWrongWords();
            PlayFeedbackSound("订正");
            UpdateScoreUi(false);
            ScheduleInputFocus();

            // 连错到设定次数就自动给答案：卡住不该一直卡着，看一眼答案再往下走
            int revealLimit = UserSettings.Current.RevealAfterErrors;
            if (revealLimit > 0 && _submissionCount >= revealLimit)
            {
                _sawAnswer = true;
                _combo = 0;
                ShowToast("");
                ShowAnswerPage($"连错 {_submissionCount} 次 · 直接给答案", false);
                return;
            }

            string wrongHint = _kind == PracticeKind.FreeTranslate
                ? $"{FreeTranslation.ScoreLabel(freeCoverage)} · {FreeTranslation.Diagnose(expected, typed, freeCoverage)}"
                : UsesSentenceUnit
                    ? "还没完全对上，改好后重新提交"
                    : "有拼写错误（红色），订正后重新提交";
            ShowToast(revealLimit > 0
                ? $"{wrongHint} · 再错 {Math.Max(0, revealLimit - _submissionCount)} 次给答案"
                : wrongHint);
            return; // 停留输入页
        }

        // ===== 答对（含订正后答对）：进入答案页 =====
        _submissionCount++;
        string badge;
        if (_sawAnswer)
        {
            _combo = 0;
            badge = "看答案";
        }
        else if (!isFirstSubmission)
        {
            badge = "订正成功";       // 断连已发生，连击不恢复
        }
        else if (_usedBackspace)
        {
            _combo++;
            badge = "Great";
        }
        else
        {
            _combo++;
            badge = "Perfect";
        }

        _maxCombo = Math.Max(_maxCombo, _combo);

        // 只有首次提交就答对（且没看答案）才计入积分与一次答对率
        int xpGain = 0;
        if (isFirstSubmission)
        {
            _answered++;
            RecordResult(true, _combo);
            int gain = 10 + Math.Min(Math.Max(_combo - 1, 0), 5) * 2;
            xpGain = gain;
            _score += gain;
            _correct++;
            if (badge == "Perfect" || badge == "Great") _firstTryCorrect++;
            _shell.RefreshChrome();
        }
        // 订正后答对：不计一次答对率、不加分、连击不恢复

        ClearWrongMarks();
        ShowAnswerPage(badge, correct, xpGain);
        PlayFeedbackSound(badge);
        UpdateScoreUi(animate: isFirstSubmission);
    }

    /// <summary>提交错误后逐词/逐字母判红：正确=墨色，错误=红色下划线。</summary>
    private void MarkWrongWords()
    {
        if (_current == null) return;
        var brushInk = (Brush)FindResource("InkBrush");
        var brushDanger = (Brush)FindResource("DangerBrush");

        if (_kind == PracticeKind.FreeTranslate)
        {
            FreeInputBox.Foreground = brushDanger;
            FreeInputBox.BorderBrush = brushDanger;
            return;
        }
        var targetTokens = _current.English.Trim()
            .Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(CleanLetters).ToList();

        if (_easyCloze)
        {
            ClozeInputBox.Foreground = brushDanger;
        }
        else if (_difficulty == Difficulty.Normal || IsSentenceCardMode)
        {
            for (int i = 0; i < _wordBoxes.Count; i++)
            {
                var wb = _wordBoxes[i];
                string typedWord = CleanLetters(wb.Value);
                string targetWord = i < targetTokens.Count ? targetTokens[i] : "";
                bool ok = typedWord.Length > 0 &&
                          string.Equals(typedWord, targetWord, StringComparison.OrdinalIgnoreCase);
                wb.Box.Foreground = ok ? brushInk : brushDanger;
                wb.Underline.BorderBrush = ok
                    ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#9AA1AE")!)
                    : brushDanger;
            }
        }
        else if (_difficulty == Difficulty.Easy)
        {
            foreach (var lb in _flat)
            {
                char c = string.IsNullOrEmpty(lb.Box.Text) ? '\0' : lb.Box.Text[^1];
                lb.Box.Foreground = char.ToUpperInvariant(c) == char.ToUpperInvariant(lb.Target)
                    ? brushInk : brushDanger;
            }
        }
        else
        {
            HardInputBox.Foreground = brushDanger;
        }
    }

    private void MarkSentenceWrong()
    {
        var danger = (Brush)FindResource("DangerBrush");
        if (_kind == PracticeKind.Cloze) ClozeInputBox.Foreground = danger;
        if (_kind == PracticeKind.Reading) ReadingInputBox.Foreground = danger;
        if (_kind == PracticeKind.Chunk) ChunkMsg.Text = "顺序或拼写还没对上，点答案条里的积木撤回再试";
    }

    private void ClearWrongMarks()
    {
        ClozeInputBox.Foreground = (Brush)FindResource("InkBrush");
        ReadingInputBox.Foreground = (Brush)FindResource("InkBrush");
        ChunkMsg.Text = "";
        foreach (WordBox wb in _wordBoxes)
        {
            wb.Underline.BorderBrush = wb.Accent;
            wb.Box.Foreground = (Brush)FindResource("InkBrush");
        }
        if (_difficulty == Difficulty.Hard)
            HardInputBox.Foreground = (Brush)FindResource("InkBrush");
    }

    private string BuildTypedSentence()
    {
        if (_difficulty == Difficulty.Normal || IsSentenceCardMode)
            return string.Join(" ", _wordBoxes.Select(w => w.Value).Where(s => s.Length > 0));

        var parts = new List<string>();
        for (int wi = 0; wi < _words.Count; wi++)
        {
            var word = _words[wi];
            string s = string.Concat(word.Select(b => b.Value)).Trim();
            if (s.Length > 0) parts.Add(s);
        }
        return string.Join(" ", parts);
    }

    // ==================== 答案页 ====================

    /// <summary>截图/自检用：直接展开当前题的答案页，不用真的答一遍。</summary>
    internal void DebugShowAnswer()
    {
        if (_phase != PracticePhase.Input) return;
        ShowAnswerPage("看答案", false);
    }

    // ==================== 说完再走 ====================

    /// <summary>
    /// 口说验收：不录音、不识别，只走「看中文 → 三秒内开口 → 自评顺/卡」。
    /// 换词再说：同一句骨架换掉关键词再各说一遍，从「会这一句」挪到「会这一类」。
    /// </summary>
    private void PrepareSayCheck(string badge)
    {
        _sayTimer?.Stop();
        _sayRated = false;
        _lastSayRating = 0;
        SayCountdown.Visibility = Visibility.Collapsed;
        SaySmoothButton.Visibility = Visibility.Collapsed;
        SayStuckButton.Visibility = Visibility.Collapsed;
        SwapBlock.Visibility = Visibility.Collapsed;
        SwapPanel.Children.Clear();

        bool canSay = !_isWordMode
                      && (_kind == PracticeKind.Translate || _kind == PracticeKind.FreeTranslate);
        if (!canSay || _current == null)
        {
            SayCheckCard.Visibility = Visibility.Collapsed;
            return;
        }

        SayCheckCard.Visibility = Visibility.Visible;
        SayStartButton.Visibility = Visibility.Visible;
        SayStartButton.Content = "开始 3 秒";
        SayCheckTitle.Text = badge is "Perfect" or "Great"
            ? "开口验收 · 写对了，再把它说顺"
            : "开口验收 · 先看中文，3 秒内开口";
        SayCheckHint.Text = $"不用录音，自己数三下；说完按 顺 / 卡。今天 顺 {DataStore.Data.TodaySaySmooth} · 卡 {DataStore.Data.TodaySayStuck}";
        BuildSwap();
    }

    private void SayStart_Click(object sender, RoutedEventArgs e)
    {
        _sayTimer?.Stop();
        _sayRated = false;
        _sayLeft = 3;
        SayCountdown.Text = "3";
        SayCountdown.Visibility = Visibility.Visible;
        SayStartButton.Visibility = Visibility.Collapsed;
        SaySmoothButton.Visibility = Visibility.Collapsed;
        SayStuckButton.Visibility = Visibility.Collapsed;
        SayCheckHint.Text = "现在开口说这句话——说完再点 顺 / 卡。";

        _sayTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _sayTimer.Tick += (_, _) =>
        {
            _sayLeft--;
            if (_sayLeft > 0)
            {
                SayCountdown.Text = _sayLeft.ToString();
                return;
            }

            _sayTimer?.Stop();
            SayCountdown.Visibility = Visibility.Collapsed;
            SaySmoothButton.Visibility = Visibility.Visible;
            SayStuckButton.Visibility = Visibility.Visible;
            SayCheckHint.Text = "说完了？顺 = 一口气说出来；卡 = 中间停住或没说完。";
        };
        _sayTimer.Start();
    }

    private void SayRate_Click(object sender, RoutedEventArgs e)
    {
        if (_sayRated) return;
        _sayRated = true;
        bool smooth = (sender as FrameworkElement)?.Tag as string == "smooth";
        // 同一句重说后改评：先把上一次的自评减掉，避免「顺」越点越多
        if (_lastSayRating == 1) DataStore.Data.TodaySaySmooth = Math.Max(0, DataStore.Data.TodaySaySmooth - 1);
        else if (_lastSayRating == 2) DataStore.Data.TodaySayStuck = Math.Max(0, DataStore.Data.TodaySayStuck - 1);
        if (smooth) DataStore.Data.TodaySaySmooth++;
        else DataStore.Data.TodaySayStuck++;
        _lastSayRating = smooth ? 1 : 2;
        DataStore.Save();

        SaySmoothButton.Visibility = Visibility.Collapsed;
        SayStuckButton.Visibility = Visibility.Collapsed;
        SayStartButton.Visibility = Visibility.Visible;
        SayStartButton.Content = "再说一遍";
        SayCheckHint.Text = (smooth ? "记下了：顺。" : "记下了：卡，正常，下一句再来。")
                            + $" 今天 顺 {DataStore.Data.TodaySaySmooth} · 卡 {DataStore.Data.TodaySayStuck}";
    }

    private string _swapTarget = "";

    private void BuildSwap()
    {
        _swapTarget = "";
        if (_current == null) return;

        List<WordToken> words = _current.GetWords().ToList();
        int nounIndex = words.FindIndex(w => w.PartOfSpeech == "名词" && w.Text.Length > 2);
        int verbIndex = words.FindIndex(w => (w.PartOfSpeech == "动词" || w.PartOfSpeech == "形容词") && w.Text.Length > 2);
        int targetIndex = nounIndex >= 0 ? nounIndex : verbIndex;
        if (targetIndex < 0) return;

        WordToken target = words[targetIndex];
        // 只换「a coffee / eat bread」这种能自然替换的位置；Good afternoon 之类的固定搭配不换。
        if (targetIndex > 0)
        {
            string prevPos = words[targetIndex - 1].PartOfSpeech;
            bool safePrev = prevPos is "冠词" or "动词" or "介词" or "代词" or "数词";
            if (!safePrev) return;
        }
        if (target.Text is "morning" or "afternoon" or "evening" or "night") return;

        var pool = new List<string>();
        foreach (SentenceItem sentence in _queue)
        {
            if (pool.Count >= 3) break;
            foreach (WordToken word in sentence.GetWords())
            {
                if (word.PartOfSpeech != target.PartOfSpeech) continue;
                if (word.Text.Length < 3) continue;
                if (word.Text.Equals(target.Text, StringComparison.OrdinalIgnoreCase)) continue;
                if (pool.Any(p => p.Equals(word.Text, StringComparison.OrdinalIgnoreCase))) continue;
                // 只换同一种词形：try 不换成 tries，coffee 不换成 coffees，避免换出病句
                if (!SameWordForm(target.Text, word.Text)) continue;
                pool.Add(word.Text);
                if (pool.Count >= 3) break;
            }
        }
        if (pool.Count < 2) return;

        _swapTarget = target.Text;
        SwapBlock.Visibility = Visibility.Visible;
        SwapCaption.Text = $"换词再说 · 把 “{target.Text}” 换成下面某个词，各说一遍";
        foreach (string alt in pool)
        {
            var chip = new Button
            {
                Content = alt,
                Style = (Style)FindResource("SmallGhostButton"),
                Margin = new Thickness(0, 0, 8, 6),
                Padding = new Thickness(12, 4, 12, 4),
                MinHeight = 32,
                FontSize = 12.5,
                Tag = alt
            };
            chip.Click += SwapChip_Click;
            SwapPanel.Children.Add(chip);
        }
    }

    private void SwapChip_Click(object sender, RoutedEventArgs e)
    {
        if (_current == null || sender is not Button chip || chip.Tag is not string alt) return;
        string sentence = ReplaceSwapWord(_current.English, _swapTarget, alt);
        SpeechService.TrySpeak(sentence);
        chip.Content = $"✓ {alt}";
        chip.Opacity = 0.65;
    }

    /// <summary>词形同档：第三人称单数/复数、过去式不混着换，避免 “Let me tries” 这类病句。</summary>
    private static bool SameWordForm(string a, string b)
    {
        static int Form(string word)
        {
            string w = word.ToLowerInvariant();
            if (w.EndsWith("ies") && w.Length > 4) return 1;
            if (w.EndsWith("es") && w.Length > 3) return 1;
            if (w.EndsWith("ed") && w.Length > 3) return 2;
            if (w.EndsWith("ing") && w.Length > 4) return 3;
            if (w.EndsWith('s') && w.Length > 3 && !w.EndsWith("ss")) return 1;
            return 0;
        }
        return Form(a) == Form(b);
    }

    private static string ReplaceSwapWord(string sentence, string target, string replacement)
    {
        if (string.IsNullOrWhiteSpace(target)) return sentence;
        return Regex.Replace(sentence, $@"\b{Regex.Escape(target)}\b", replacement,
            RegexOptions.IgnoreCase);
    }

    private void ShowAnswerPage(string badge, bool correct, int xpGain = 0)
    {
        _phase = PracticePhase.Answer;
        InputPhase.Visibility = Visibility.Collapsed;
        AnswerPhase.Visibility = Visibility.Visible;
        AnswerActionBar.Visibility = Visibility.Visible;

        AnswerBadge.Text = badge switch
        {
            "Perfect" => "✨ Perfect · 连击 +1",
            "Great" => "👍 Great · 连击 +1",
            "看答案" => "📖 看答案 · 连击中断",
            "订正" => "✏️ 订正 · 连击中断",
            "订正成功" => "✅ 订正成功 · 连击不恢复",
            _ => badge
        };
        XpGainText.Text = xpGain > 0 ? $"+{xpGain} XP" : "";
        XpGainText.Visibility = xpGain > 0 ? Visibility.Visible : Visibility.Collapsed;
        AnswerBadgeBorder.Background = badge == "Perfect" ? (Brush)FindResource("LimeFillBrush")
                                     : badge == "Great" ? (Brush)FindResource("SkyFillBrush")
                                     : (Brush)FindResource("CoralFillBrush");

        UpdateAttemptSummary();
        BuildAnswerSentence();
        PrepareSayCheck(badge);
        UpdateProgress();
        Dispatcher.BeginInvoke(new Action(() => { }), DispatcherPriority.Background);
    }

    /// <summary>答案页只补一条「首次尝试差在哪」，具体标红仍在输入页完成，避免重复打断。</summary>
    private void UpdateAttemptSummary()
    {
        if (_isWordMode || _current == null || !_firstAttemptWrong || string.IsNullOrWhiteSpace(_firstAttempt))
        {
            AttemptSummaryPanel.Visibility = Visibility.Collapsed;
            return;
        }

        string detail = BuildDiffSummary(_easyCloze ? _easyTarget : _current.English, _firstAttempt);
        AttemptSummaryText.Text = $"首次尝试：{_firstAttempt}　·　{detail}";
        AttemptSummaryPanel.Visibility = Visibility.Visible;
    }

    private static string BuildDiffSummary(string expected, string actual)
    {
        List<string> target = TokenizeForDiff(expected);
        var remaining = new List<string>(TokenizeForDiff(actual));
        var missing = new List<string>();

        foreach (string token in target)
        {
            int index = remaining.FindIndex(t => string.Equals(t, token, StringComparison.OrdinalIgnoreCase));
            if (index >= 0) remaining.RemoveAt(index);
            else missing.Add(token);
        }

        var parts = new List<string>();
        if (missing.Count > 0) parts.Add("少了 " + Preview(missing));
        if (remaining.Count > 0) parts.Add("多了 " + Preview(remaining));
        if (parts.Count == 0) return "单词都对了，检查一下语序和标点。";
        return string.Join(" · ", parts);
    }

    private static string Preview(List<string> tokens)
    {
        string text = string.Join(" ", tokens.Take(5));
        return tokens.Count > 5 ? text + " …" : text;
    }

    private static List<string> TokenizeForDiff(string text) =>
        Regex.Matches(text.ToLowerInvariant(), @"[a-z0-9]+(?:['’][a-z]+)?|[^\s]")
            .Select(match => match.Value)
            .ToList();

    private void ConfigureAnswerColumns(bool showWordColumn, bool showRelatedColumn = false)
    {
        AnswerWordColumn.Visibility = showWordColumn ? Visibility.Visible : Visibility.Collapsed;
        AnswerRelatedBlock.Visibility = showRelatedColumn ? Visibility.Visible : Visibility.Collapsed;
        AnswerLeftColumn.Width = new GridLength(1, GridUnitType.Star);
        AnswerRightColumn.Width = new GridLength(showWordColumn ? 1.0 : 0, GridUnitType.Star);
        Grid.SetColumnSpan(AnswerSentenceColumn, showWordColumn ? 1 : 2);
        AnswerSentenceColumn.Margin = new Thickness(0, 0, showWordColumn ? 30 : 0, 0);
        AnswerSentencePanel.HorizontalAlignment = showWordColumn
            ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        AnswerCardFloat.HorizontalAlignment = showWordColumn
            ? HorizontalAlignment.Stretch : HorizontalAlignment.Center;
        AnswerVerticalRule.Visibility = showWordColumn
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BuildAnswerSentence()
    {
        AnswerSentencePanel.Children.Clear();
        AnswerSentenceExtrasPanel.Children.Clear();
        if (_current == null) return;
        ConfigureAnswerColumns(_isWordMode && _currentWord is { HasSentence: true });
        if (_isWordMode) { BuildAnswerSentenceFromWord(); BuildAnswerExtras(); return; }

        // 普通模式（句读 / 拼写 / 听写）的答案句：和词模式、学习卡共用同一套泡泡
        string sentence = _current.English ?? "";
        StackPanel block = SentenceBubbles.BuildBlock(sentence, null, BubbleStyle.Primary,
            center: true,
            onWordClick: token => ShowWordCard(token.Text, new WordToken
            {
                Text = token.Text,
                Phonetic = token.Phonetic,
                PartOfSpeech = SentenceBubbles.PosCn(token.Pos),
                Meaning = token.Meaning
            }));
        block.MaxWidth = 1120;
        AnswerSentencePanel.Children.Add(block);
    }

    /// <summary>
    /// 答案页的整句：不再自己拼一套成分卡，改走全站统一的词泡泡。
    /// 每个词都是同一个泡泡（上词性 / 中词 / 下中文），从句自动加括号，
    /// 下面跟结构行和句型讲解——学习卡长什么样，这里就长什么样。
    /// </summary>
    private void BuildAnswerSentenceFromWord()
    {
        if (_currentWord == null) return;
        WordPracticeItem item = _currentWord;

        StackPanel block = SentenceBubbles.BuildBlock(item.SentenceFull, item.Word,
            BubbleStyle.Primary, center: true,
            onWordClick: token => ShowWordCard(token.Text, new WordToken
            {
                Text = token.Text,
                Phonetic = token.Phonetic,
                PartOfSpeech = SentenceBubbles.PosCn(token.Pos),
                Meaning = token.Meaning
            }));
        block.MaxWidth = 700;
        AnswerSentencePanel.Children.Add(block);
    }

    /// <summary>
    /// 答案页的「句」这一层：整句英中对照（目标词高亮）、同句还能收的词、以及别的句子里它的样子。
    /// 词只有一个考点，但一个词要在一句话里被记住才算学会。
    /// </summary>
    private void BuildAnswerExtras()
    {
        AnswerExtraPanel.Children.Clear();
        AnswerSentenceExtrasPanel.Children.Clear();
        AnswerPeerPanel.Children.Clear();
        AnswerRelatedPanel.Children.Clear();
        AnswerPeerBlock.Visibility = Visibility.Collapsed;
        AnswerRelatedCaption.Visibility = Visibility.Collapsed;
        if (_currentWord == null) return;
        WordPracticeItem item = _currentWord;
        if (!item.HasSentence) return;

        ConfigureAnswerColumns(true, item.MoreSentences.Count > 0);

        var brushInk = (Brush)FindResource("InkBrush");
        var brushMuted = (Brush)FindResource("MutedBrush");

        AnswerExtraPanel.Children.Add(new Border
        {
            Height = 1.4, Background = (Brush)FindResource("SoftBrush"),
            Margin = new Thickness(0, 18, 0, 14)
        });

        // ---- 目标词条：成分卡片管句子结构，这一行管词义本身 ----
        var info = new WrapPanel
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 2)
        };
        info.Children.Add(new TextBlock
        {
            Text = item.Word, FontSize = 24, FontWeight = FontWeights.Bold,
            Foreground = brushInk, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0)
        });
        string infoLine = string.Join("　", new[] { item.Phonetic, item.PartOfSpeech, item.Chinese }
            .Where(s => !string.IsNullOrWhiteSpace(s)));
        info.Children.Add(new TextBlock
        {
            Text = infoLine, FontSize = 18, Foreground = brushMuted,
            VerticalAlignment = VerticalAlignment.Center
        });
        AnswerExtraPanel.Children.Add(info);

        if (!string.IsNullOrWhiteSpace(item.SentenceZh))
        {
            AnswerSentenceExtrasPanel.Children.Add(new TextBlock
            {
                Text = item.SentenceZh, FontSize = 20, Foreground = brushInk,
                TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Left,
                HorizontalAlignment = HorizontalAlignment.Left, MaxWidth = 760,
                Margin = new Thickness(0, 12, 0, 0)
            });
        }

        // ---- 同句还能收下的词：放到右列「相关词」，不挤练习句 ----
        if (item.PeerCount > 1 && !string.IsNullOrWhiteSpace(item.PeersLine))
        {
            var peerRow = new WrapPanel
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 0, 0, 0)
            };
            peerRow.Children.Add(MakePill($"同句还能收 {item.PeerCount - 1} 词",
                (Brush)FindResource("LimeFillBrush"), 16));
            peerRow.Children.Add(new TextBlock
            {
                Text = item.PeersLine, FontSize = 16, Foreground = brushMuted,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 4), TextWrapping = TextWrapping.Wrap
            });
            AnswerPeerPanel.Children.Add(peerRow);
            AnswerPeerBlock.Visibility = Visibility.Visible;
        }

        // ---- 相关句 ----
        if (item.MoreSentences.Count > 0)
        {
            int relatedWidth = item.MoreSentences.Count > 1 ? 620 : 1200;
            if (AnswerRelatedPanel is System.Windows.Controls.Primitives.UniformGrid relatedGrid)
                relatedGrid.Columns = item.MoreSentences.Count > 1 ? 2 : 1;

            AnswerRelatedCaption.Text =
                $"再见到它 · 这个词在 {Math.Max(item.SentencePool, item.MoreSentences.Count)} 句里出现过";
            AnswerRelatedCaption.Visibility = Visibility.Visible;

            foreach (SentenceRef more in item.MoreSentences)
            {
                // 「相关句」里也是完整句子，照样按全站规矩：泡泡 + 成分链，不许退回纯文本
                bool rightCell = AnswerRelatedPanel.Children.Count % 2 == 1;
                var line = new StackPanel
                {
                    Margin = rightCell
                        ? new Thickness(30, 0, 18, 16)
                        : new Thickness(0, 0, 36, 16)
                };
                StackPanel moreBlock = SentenceBubbles.BuildBlock(more.Text, item.Word,
                    BubbleStyle.Secondary, bare: true, center: false,
                    onWordClick: token => ShowWordCard(token.Text, new WordToken
                    {
                        Text = token.Text,
                        Phonetic = token.Phonetic,
                        PartOfSpeech = SentenceBubbles.PosCn(token.Pos),
                        Meaning = token.Meaning
                    }));
                moreBlock.HorizontalAlignment = HorizontalAlignment.Left;
                moreBlock.MaxWidth = relatedWidth;
                line.Children.Add(moreBlock);

                // 译文紧跟词块，放在结构链前面：先看意思，再看结构
                if (more.HasChinese)
                {
                    line.Children.Add(new TextBlock
                    {
                        Text = more.Chinese, FontSize = 19, Foreground = brushMuted,
                        TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Left,
                        HorizontalAlignment = HorizontalAlignment.Left, MaxWidth = relatedWidth,
                        Margin = new Thickness(0, 6, 0, 0)
                    });
                }

                SyntaxReport? report = SentenceBubbles.Analyze(more.Text);
                if (report != null)
                {
                    FrameworkElement? structure = SentenceBubbles.BuildStructure(report, 13.5);
                    if (structure != null)
                    {
                        structure.Margin = new Thickness(0, 8, 0, 0);
                        structure.HorizontalAlignment = HorizontalAlignment.Left;
                        line.Children.Add(structure);
                    }
                }
                AnswerRelatedPanel.Children.Add(line);
            }
        }
        else
        {
            AnswerRelatedPanel.Children.Add(new TextBlock
            {
                Text = "这一组暂时没有更多例句。",
                FontSize = 15, Foreground = brushMuted,
                TextWrapping = TextWrapping.Wrap,
                HorizontalAlignment = HorizontalAlignment.Left
            });
        }
    }

    private static string InferRole(int index, string pos, int total)
    {
        if (pos.Contains("动词") || pos.Contains("助动词")) return "pred";
        if (pos.Contains("名词") || pos.Contains("代词") || pos.Contains("专有名词"))
            return index == 0 ? "subj" : "obj";
        if (pos.Contains("形容词") || pos.Contains("限定词") || pos.Contains("数词")) return "attr";
        if (pos.Contains("副词") || pos.Contains("介词")) return "adv";
        if (pos.Contains("连词")) return "adv";
        return index == 0 ? "subj" : "none";
    }

    private static Brush PosColor(string pos)
    {
        string hex = pos.Contains("名词") ? "#4A7BD9"
                   : pos.Contains("动词") ? "#E0528A"
                   : pos.Contains("形容词") ? "#3FAE7B"
                   : pos.Contains("副词") ? "#9B6DD9"
                   : pos.Contains("介词") ? "#E8933B"
                   : "#9AA1AE";
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)!);
        b.Freeze();
        return b;
    }

    // ==================== 查词卡 ====================

    private void ShowWordCard(string word, WordToken? detail)
    {
        CardWord.Text = word;
        string phonetic = detail?.Phonetic ?? Lexicon.GetPhonetic(word);
        CardPhoneticUs.Text = string.IsNullOrWhiteSpace(phonetic) ? "—" : phonetic;
        CardPhoneticUk.Text = string.IsNullOrWhiteSpace(phonetic) ? "—" : phonetic;
        string pos = detail?.PartOfSpeech ?? "";
        string meaning = detail?.Meaning ?? "";
        string grammar = detail?.Grammar ?? "";
        CardMeaning.Text = string.IsNullOrWhiteSpace(meaning)
            ? (string.IsNullOrWhiteSpace(grammar) ? "暂无释义，可在设置中接入 AI 助手查询。" : grammar)
            : $"{(string.IsNullOrWhiteSpace(pos) ? "" : pos + " · ")}{meaning}"
              + (string.IsNullOrWhiteSpace(grammar) ? "" : "\n" + grammar);
        CardForms.Text = BuildForms(word, pos);

        // 例词必须是「这个词自己的句子」。不能因为查的是别的词，
        // 就把当前练习词（比如 the）的例句搬过来：better 的卡片里出现
        // The bus is late.，会让人误以为这是 better 的例句。
        string example = "";
        if (_isWordMode && _currentWord != null
            && string.Equals(_currentWord.Word, word, StringComparison.OrdinalIgnoreCase))
        {
            example = _currentWord.Example;
        }
        else if (!_isWordMode)
        {
            example = _current?.English ?? "";
        }

        if (string.IsNullOrWhiteSpace(example))
            example = FindExampleForWord(word);

        // 例句里必须真的出现这个查的词。当前词的例句偶尔是别的短句，
        // 宁可不显示，也不要把“The bus is late.”挂到 better 名下。
        if (!string.IsNullOrWhiteSpace(example) && !SentenceHasWord(example, word))
            example = FindExampleForWord(word);

        CardExample.Content = string.IsNullOrWhiteSpace(example)
            ? null
            : SentenceBubbles.BuildBlock(example, word, BubbleStyle.Compact);
        WordCardOverlay.Visibility = Visibility.Visible;
    }

    /// <summary>给查词卡找「这个词自己的例句」，查不到就留空，绝不借用别的词的句子。</summary>
    private static string FindExampleForWord(string rawWord)
    {
        string word = Regex.Replace(rawWord ?? "", @"[^A-Za-z'\-]", "").Trim();
        if (word.Length == 0) return "";

        CoreWord? core = VocabStore.AllWords.FirstOrDefault(w =>
            string.Equals(w.Word, word, StringComparison.OrdinalIgnoreCase));
        if (core == null) return "";

        SentenceRef? best = SentenceIndex.BestFor(core.Id, core);
        if (best != null && SentenceHasWord(best.Text, word)) return best.Text;
        return SentenceHasWord(core.Example, word) ? core.Example : "";
    }

    private static bool SentenceHasWord(string? sentence, string word)
    {
        if (string.IsNullOrWhiteSpace(sentence)) return false;
        string target = CleanLetters(word);
        if (target.Length == 0) return false;
        return SentenceIndex.Describe(sentence)
            .Any(t => string.Equals(CleanLetters(t.Text), target, StringComparison.OrdinalIgnoreCase));
    }

    private static string BuildForms(string raw, string pos)
    {
        List<(string Label, string Form)> forms = WordFormHelper.Collect(raw, pos);
        if (forms.Count == 0)
            return "—";
        return string.Join("　", forms.Select(item => $"~{item.Label}：{item.Form}"));
    }

    private void CardSpeak_Click(object sender, RoutedEventArgs e) => SpeechService.TrySpeak(CardWord.Text);
    private void CloseWordCard_Click(object sender, RoutedEventArgs e) => WordCardOverlay.Visibility = Visibility.Collapsed;
    private void StopPropagate_Click(object sender, MouseButtonEventArgs e) => e.Handled = true;

    private void AddToVocab_Click(object sender, RoutedEventArgs e)
    {
        if (_current != null)
        {
            if (_isWordMode) VocabStore.MarkNew(_current.Id);
            else DataStore.MarkNew(_current.Id);
        }
        _shell.RefreshChrome();
        WordCardOverlay.Visibility = Visibility.Collapsed;
        ShowToast("已加入生词本，将尽快再次出现");
    }

    // ==================== 答案页操作 ====================

    private void Reanswer_Click(object sender, RoutedEventArgs e)
    {
        if (_current == null) return;
        _phase = PracticePhase.Input;
        _usedBackspace = false;
        _sawAnswer = false;
        _wrongMarked = false;
        _submissionCount = 0;
        AnswerPhase.Visibility = Visibility.Collapsed;
        AnswerActionBar.Visibility = Visibility.Collapsed;
        InputPhase.Visibility = Visibility.Visible;
        NoteBox.Visibility = Visibility.Collapsed;
        // 清空已填字母/词
        _suppressText = true;
        foreach (var lb in _flat)
        {
            lb.Box.Text = "";
            lb.Box.Foreground = (Brush)FindResource("InkBrush");
            lb.Cell.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#D7DCE5")!);
            lb.Ghost.Visibility = _difficulty == Difficulty.Easy ? Visibility.Visible : Visibility.Collapsed;
        }
        foreach (var wb in _wordBoxes)
        {
            wb.Box.Text = "";
            wb.Box.Foreground = (Brush)FindResource("InkBrush");
            wb.Underline.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#D7DCE5")!);
        }
        HardInputBox.Text = "";
        HardInputBox.Foreground = (Brush)FindResource("InkBrush");
        _suppressText = false;
        ScheduleInputFocus();
    }

    private void Next_Click(object sender, RoutedEventArgs e)
    {
        if (_phase == PracticePhase.Input && _current != null)
        {
            // 跳过：断连
            _combo = 0;
            UpdateScoreUi(false);
        }
        _index++;
        if (_index >= _queue.Count) ShowSummary();
        else LoadCurrent();
    }

    private void Prev_Click(object sender, RoutedEventArgs e)
    {
        if (_index <= 0) return;
        _index--;
        LoadCurrent();
    }

    private void SubmitOrNext()
    {
        if (_phase == PracticePhase.Input) SubmitAnswer();
        else if (_phase == PracticePhase.Answer) Next_Click(this, new RoutedEventArgs());
    }

    // ==================== 结算 ====================

    private void ShowSummary()
    {
        _phase = PracticePhase.Summary;
        _timer.Stop();
        InputPhase.Visibility = Visibility.Collapsed;
        AnswerPhase.Visibility = Visibility.Collapsed;
        AnswerActionBar.Visibility = Visibility.Collapsed;
        SummaryPanel.Visibility = Visibility.Visible;
        ClickSound.PlayComplete();
        SessionProgress.Value = 100;
        ProgressLabel.Text = "完成";

        double accuracy = _answered == 0 ? 0 : _correct * 100.0 / _answered;
        double firstTryRate = _answered == 0 ? 0 : _firstTryCorrect * 100.0 / _answered;
        // 评级按官方：一次答对表现 + 连击长度
        double gradeScore = firstTryRate * 0.85 + Math.Min(100, _maxCombo * 12) * 0.15;
        string grade = DataStore.GradeFor(gradeScore);

        SummaryAccuracy.Text = $"{accuracy:F0}%";
        SummaryHit.Text = $"{firstTryRate:F0}%";
        SummaryCombo.Text = _maxCombo.ToString();
        SummaryScore.Text = _score.ToString();
        SummaryGrade.Text = grade;
        SummaryGradeWord.Text = grade switch
        {
            "SSS" => "神级手感，全程一次拼对",
            "SS" => "几乎无误，稳得可怕",
            "S" => "表现出色，继续保持",
            "A" => "不错，还能更顺",
            "B" => "有基础，多刷几遍",
            _ => "刚起步，重复就是捷径"
        };
        GradeBadge.Background = grade switch
        {
            "SSS" => (Brush)FindResource("CoralBrush"),
            "SS" or "S" => (Brush)FindResource("InkBrush"),
            _ => (Brush)FindResource("MutedBrush")
        };
        bool isCheck = _check != null;
        bool checkPassed = isCheck && _correct >= _check!.ScoreToPass;
        int checkScore = isCheck ? _correct : 0;
        int checkTotal = isCheck ? _queue.Count : 0;
        if (isCheck && !_checkRecorded)
        {
            DataStore.RecordStationCheck(_check!.SourceDeck.Id, _check.StationIndex, checkScore, checkTotal,
                _wrongSentences.Select(sentence => sentence.Id));
            _checkRecorded = true;
        }

        bool mainline = !isCheck && MainlineService.IsMainline(_deck);
        Deck? mainlineNext = mainline ? MainlineService.NextDeckFor(_deck) : null;
        bool mainlineDone = mainline && mainlineNext == null;
        bool checkDone = isCheck && checkPassed && MainlineService.NextDeckFor(_check!.SourceDeck) == null;
        if (isCheck)
            SummaryGradeWord.Text = checkPassed ? "这一站过了" : "先练熟再补考";
        int? stationIndex = mainline ? MainlineService.CurrentStationIndex(_deck) : null;
        MainlineStation? currentStation = stationIndex == null ? null : MainlineService.StationFor(_deck, stationIndex.Value);
        bool needsCheck = mainline && currentStation?.NeedsCheck == true;

        SummaryHeadline.Text = isCheck
            ? checkPassed ? "检查通过" : "检查没过"
            : _isReview ? "复习完成"
            : mainline && needsCheck ? "这一站，见完了"
            : "这一课，拿下";
        SummarySubline.Text = isCheck
            ? checkPassed
                ? checkDone
                    ? $"{checkTotal} 题答对 {checkScore} 题 · 主线全部走完。"
                    : $"{checkTotal} 题答对 {checkScore} 题 · 过站，继续下一组。"
                : $"{checkTotal} 题答对 {checkScore} 题 · 还差 {Math.Max(0, _check!.ScoreToPass - checkScore)} 题，回本组练熟再补考。"
            : mainlineDone
                ? $"{MainlineService.TotalSentences} 句主线全部走完，回首页看看整条路。"
                : needsCheck
                    ? $"10 题随机抽测，答对 {MainlineService.PassCheckScore} 题过站。"
                    : firstTryRate >= 80
                        ? (mainline ? "主线这一站记下了，继续下一组？" : "节奏很稳，趁热再来一课？")
                        : "错的句子会再出现，多碰两次就顺了。";

        if (IsTenMinute)
        {
            SummaryHeadline.Text = "10 分钟，收工";
            string recap = string.Join(" · ", _stageStats.Select(pair =>
                $"{(pair.Key.Contains("· ") ? pair.Key[(pair.Key.LastIndexOf("· ", StringComparison.Ordinal) + 2)..] : pair.Key)} {pair.Value.Correct}/{pair.Value.Answered}"));
            SummarySubline.Text = string.IsNullOrWhiteSpace(recap)
                ? $"一次答对 {firstTryRate:F0}% · 错句会回到复习。"
                : $"{recap} · 一次答对 {firstTryRate:F0}% · 错句会回到复习。";
        }
        string nextLabel = isCheck
            ? checkPassed ? (checkDone ? "主线完成" : "继续主线") : "再检查一次"
            : mainlineDone ? "主线完成"
            : needsCheck ? "开始检查"
            : IsTenMinute ? "再走 10 分钟"
            : mainline ? "继续主线" : "再来一组";
        NextSetButton.Content = nextLabel;
        bool canConsolidate = !_isWordMode
            && !_sessionTitle.StartsWith("巩固")
            && DataStore.ConsolidationCount() > 0;
        ConsolidationSummaryButton.Visibility = canConsolidate ? Visibility.Visible : Visibility.Collapsed;
        ReviewWrongButton.IsEnabled = _wrongSentences.Count > 0;
        ReviewWrongButton.Content = _wrongSentences.Count > 0 ? $"复习错题 ({_wrongSentences.Count})" : "本次没有错题";
        RetryButton.Content = isCheck ? "回到本组" : IsTenMinute ? "回首页" : "重刷本课";
        string reviewKey = UserSettings.Current.DisplayFor("summaryReview");
        string retryKey = UserSettings.Current.DisplayFor("summaryRetry");
        string nextKey = UserSettings.Current.DisplayFor("summaryNext");
        ReviewWrongButton.ToolTip = $"只重练本组错题（{reviewKey}）";
        RetryButton.ToolTip = isCheck ? $"回到这一站继续练（{retryKey}）" : IsTenMinute ? $"结束这一轮，回首页（{retryKey}）" : $"把这一组从头再来（{retryKey}）";
        NextSetButton.ToolTip = isCheck && !checkPassed
            ? $"再抽 10 题检查（{nextKey}）"
            : isCheck && checkDone ? $"回首页（{nextKey}）"
            : isCheck ? $"继续主线（{nextKey}）"
            : IsTenMinute ? $"按今天的账重新串一轮（{nextKey}）"
            : needsCheck ? $"开始段末检查（{nextKey}）"
            : mainlineDone ? $"回首页（{nextKey}）"
            : mainline ? $"继续主线（{nextKey}）" : $"开始下一组（{nextKey}）";
        SummaryShortcutHint.Text = $"{reviewKey} 复习错题　·　{retryKey} {(isCheck ? "回到本组" : IsTenMinute ? "回首页" : "重刷本课")}　·　{nextKey} {nextLabel}";
        AnimateGrade();
    }

    private void AnimateGrade()
    {
        GradeBadge.RenderTransform = new ScaleTransform(0.6, 0.6);
        var anim = new DoubleAnimation(0.6, 1, TimeSpan.FromMilliseconds(420))
        {
            EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.6 }
        };
        GradeBadge.RenderTransform.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
        GradeBadge.RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
    }

    private void Consolidate_Click(object sender, RoutedEventArgs e)
    {
        if (!_shell.StartConsolidationSession())
            ConsolidationSummaryButton.Visibility = Visibility.Collapsed;
    }

    private void ReviewWrong_Click(object sender, RoutedEventArgs e)
    {
        if (_wrongSentences.Count == 0) return;
        if (_isWordMode)
        {
            var words = _wrongSentences
                .Select(s => _wordById.TryGetValue(s.Id, out WordPracticeItem? w) ? w : null)
                .Where(w => w != null).Select(w => w!).ToList();
            if (words.Count == 0) return;
            _shell.ShowPracticeView(new PracticeView(_shell, words, "复习错词", _lessonNumber, true));
            return;
        }
        var review = new List<SentenceItem>(_wrongSentences);
        var next = new PracticeView(_shell, _check?.SourceDeck ?? _deck, review, "复习错题", true);
        _shell.ShowPracticeView(next);
    }

    private void Retry_Click(object sender, RoutedEventArgs e)
    {
        if (ReturnToLearn != null) { _shell.ResumeLearn(ReturnToLearn); return; }
        if (IsTenMinute) { _shell.NavigateTo("home"); return; }
        if (_isWordMode)
        {
            if (_lessonNumber > 0) _shell.StartLessonSession(_lessonNumber, _shell.CourseTrack);
            else _shell.NavigateTo("vocab");
            return;
        }
        if (_check != null)
        {
            _shell.StartDeckSession(_check.SourceDeck, forcePractice: true);
            return;
        }
        if (_isReview) _shell.StartReviewSession();
        else if (_deck != null) _shell.StartDeckSession(_deck);
        else _shell.NavigateTo("home");
    }

    private void NextSet_Click(object sender, RoutedEventArgs e)
    {
        if (ReturnToLearn != null) { _shell.ResumeLearn(ReturnToLearn); return; }
        if (IsTenMinute) { _shell.StartTenMinuteSession(); return; }
        if (_isWordMode)
        {
            if (_lessonNumber > 0)
                _shell.StartLessonSession(
                    Math.Min(_lessonNumber + 1, CourseStore.TotalLessons(_shell.CourseTrack)),
                    _shell.CourseTrack);
            else _shell.StartVocabSession(0, 10);
            return;
        }
        if (_check != null)
        {
            if (_correct < _check.ScoreToPass)
            {
                _shell.StartCheckSession(_check.SourceDeck);
                return;
            }
            Deck? next = MainlineService.NextDeckFor(_check.SourceDeck);
            if (next != null) _shell.StartDeckSession(next);
            else _shell.NavigateTo("home");
            return;
        }
        if (_deck != null)
        {
            Deck? next = MainlineService.NextDeckFor(_deck);
            if (next != null) _shell.StartDeckSession(next);
            else _shell.NavigateTo("home");
        }
        else _shell.NavigateTo("home");
    }

    // ==================== 笔记 ====================

    private void OpenNewsSource_Click(object sender, RoutedEventArgs e)
    {
        string url = _current?.SourceUrl ?? "";
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)) return;
        if (uri.Scheme is not ("http" or "https")) return;
        try
        {
            Process.Start(new ProcessStartInfo(uri.ToString()) { UseShellExecute = true });
        }
        catch { /* 浏览器打不开也不影响练习 */ }
    }

    private void Note_Click(object sender, RoutedEventArgs e) =>
        NoteBox.Visibility = NoteBox.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;

    private void NoteBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!string.IsNullOrEmpty(_activeNoteId)) DataStore.SetNote(_activeNoteId, NoteBox.Text);
    }

    // ==================== 课程目录 ====================

    private sealed class OutlineItemVm
    {
        public int Index { get; init; }
        public string Label { get; init; } = "";
    }

    private void BuildOutline()
    {
        OutlineList.ItemsSource = _queue.Select((s, i) => new OutlineItemVm
        {
            Index = i,
            Label = $"{i + 1}. {s.Chinese}   —   {s.English}"
        }).ToList();
    }

    private void CourseTitle_Click(object sender, MouseButtonEventArgs e) =>
        OutlineOverlay.Visibility = Visibility.Visible;

    private void CloseOutline_Click(object sender, RoutedEventArgs e) => OutlineOverlay.Visibility = Visibility.Collapsed;
    private void CloseOutline_Click(object sender, MouseButtonEventArgs e) => OutlineOverlay.Visibility = Visibility.Collapsed;

    private void OutlineItem_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not int index) return;
        _index = index;
        OutlineOverlay.Visibility = Visibility.Collapsed;
        LoadCurrent();
    }

    // ==================== 快捷键（对齐句乐部默认键位） ====================

    private void View_KeyDown(object sender, KeyEventArgs e)
    {
        // Esc 关浮层：固定键，不受键位设置影响
        if (e.Key == Key.Escape)
        {
            if (AiOverlay.Visibility == Visibility.Visible) { AiOverlay.Visibility = Visibility.Collapsed; e.Handled = true; return; }
            if (WordCardOverlay.Visibility == Visibility.Visible) { WordCardOverlay.Visibility = Visibility.Collapsed; e.Handled = true; return; }
            if (OutlineOverlay.Visibility == Visibility.Visible) { OutlineOverlay.Visibility = Visibility.Collapsed; e.Handled = true; return; }
        }

        ModifierKeys mods = Keyboard.Modifiers;

        // 结算页：完全走设置页的键位，避免 M / Enter / Ctrl+R 写死。
        if (_phase == PracticePhase.Summary)
        {
            if (Hit("summaryReview", e.Key, mods))
            {
                e.Handled = true;
                ReviewWrong_Click(this, new RoutedEventArgs());
                return;
            }
            if (Hit("summaryNext", e.Key, mods))
            {
                e.Handled = true;
                NextSet_Click(this, new RoutedEventArgs());
                return;
            }
            if (Hit("summaryRetry", e.Key, mods))
            {
                e.Handled = true;
                Retry_Click(this, new RoutedEventArgs());
                return;
            }
        }

        if (Hit("speak", e.Key, mods)) { e.Handled = true; SpeakCurrent(); return; }
        if (Hit("slowSpeak", e.Key, mods)) { e.Handled = true; SlowPlay(); return; }
        if (Hit("showAnswer", e.Key, mods))
        {
            e.Handled = true;
            if (_phase == PracticePhase.Input) ShowAnswer_Click(this, new RoutedEventArgs());
            return;
        }
        if (Hit("retry", e.Key, mods))
        {
            e.Handled = true;
            if (_phase == PracticePhase.Answer) Reanswer_Click(this, new RoutedEventArgs());
            else if (_phase == PracticePhase.Summary) Retry_Click(this, new RoutedEventArgs());
            return;
        }
        if (Hit("master", e.Key, mods)) { e.Handled = true; Master_Click(this, new RoutedEventArgs()); return; }
        if (Hit("newWord", e.Key, mods)) { e.Handled = true; NewWord_Click(this, new RoutedEventArgs()); return; }
        if (Hit("outline", e.Key, mods)) { e.Handled = true; OutlineOverlay.Visibility = Visibility.Visible; return; }
        if (Hit("aiTutor", e.Key, mods)) { e.Handled = true; AiAssistant_Click(this, new RoutedEventArgs()); return; }
        if (Hit("prev", e.Key, mods)) { e.Handled = true; Prev_Click(this, new RoutedEventArgs()); return; }
        if (Hit("next", e.Key, mods)) { e.Handled = true; Next_Click(this, new RoutedEventArgs()); return; }

        // 提交 / 下一题
        if (Hit("submit", e.Key, mods) && (e.OriginalSource is not TextBox || _phase != PracticePhase.Input))
        {
            e.Handled = true;
            SubmitOrNext();
        }
    }

    /// <summary>这次按键是否命中某个动作的绑定键。</summary>
    private static bool Hit(string action, Key key, ModifierKeys mods)
    {
        UserSettings.Chord chord = UserSettings.Current.ChordFor(action);
        return !chord.IsEmpty && chord.Key == key && chord.Modifiers == mods;
    }

    // ==================== AI 学习助手（练习内浮层） ====================

    private void AiAssistant_Click(object sender, RoutedEventArgs e)
    {
        if (_current == null) return;

        // 按截图反馈：不再用内置的离线小回答，直接打开真实的 DeepSeek 网页版。
        SentenceItem context = _current;
        string source = "练习句";
        if (_isWordMode && _currentWord != null)
        {
            source = "练习词句";
            if (!string.IsNullOrWhiteSpace(_currentWord.SentenceFull))
            {
                context = new SentenceItem
                {
                    Id = _currentWord.Key,
                    English = _currentWord.SentenceFull,
                    Chinese = string.IsNullOrWhiteSpace(_currentWord.SentenceZh)
                        ? _currentWord.Chinese
                        : _currentWord.SentenceZh,
                    Words = SentenceIndex.Describe(_currentWord.SentenceFull)
                };
            }
            else
            {
                context = new SentenceItem
                {
                    Id = _currentWord.Key,
                    English = _currentWord.Word,
                    Chinese = _currentWord.Chinese
                };
            }
        }

        _shell.OpenAiTutor(context, source);
    }

    private void CloseAiOverlay_Click(object sender, RoutedEventArgs e) =>
        AiOverlay.Visibility = Visibility.Collapsed;

    private void AiQuick_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is string q && !string.IsNullOrWhiteSpace(q)) AskAi(q);
    }

    private void AiAsk_Click(object sender, RoutedEventArgs e) => AskAi(AiQuestionBox.Text);

    private void AiQuestion_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { e.Handled = true; AskAi(AiQuestionBox.Text); }
    }

    private async void AskAi(string question)
    {
        if (string.IsNullOrWhiteSpace(question)) return;
        AiAnswerText.Text = "思考中…";
        try
        {
            string answer = await Task.Run(() => AiTutorService.LocalAnswer(question, _current));
            AiAnswerText.Text = answer;
        }
        catch (Exception ex)
        {
            AiAnswerText.Text = $"本地回答出错：{ex.Message}";
        }
    }

    // ==================== 通用 ====================

    private void Speak_Click(object sender, RoutedEventArgs e) => SpeakCurrent();

    private void ShowWordCard_Click(object sender, RoutedEventArgs e)
    {
        if (_currentWord != null)
        {
            ShowWordCard(_currentWord.Word, new WordToken
            {
                Text = _currentWord.Word,
                Phonetic = _currentWord.Phonetic,
                PartOfSpeech = _currentWord.PartOfSpeech,
                Meaning = _currentWord.Chinese,
                Grammar = _currentWord.Grammar
            });
            return;
        }

        // 句题没有“当前单词”，从当前句的逐词卡里挑一个最有实义的词；
        // 不能直接 return，否则工具栏的「单词卡」看起来就是坏的。
        WordToken? target = _current?.GetWords()
            .FirstOrDefault(t => IsContentWord(t.Text) && !string.IsNullOrWhiteSpace(t.Meaning))
            ?? _current?.GetWords().FirstOrDefault(t => IsContentWord(t.Text))
            ?? _current?.GetWords().FirstOrDefault(t => !string.IsNullOrWhiteSpace(t.Meaning));

        if (target == null)
        {
            ShowToast("这句话没有可查的词");
            return;
        }
        ShowWordCard(CleanLetters(target.Text), target);
    }
    private void SpeakCurrent()
    {
        if (_current == null) return;
        string text = UsesSentenceUnit ? PracticeSentence : _current.English;
        if (!SpeechService.TrySpeak(text)) ShowToast("系统未安装英文语音包，朗读不可用");
    }

    private async void SlowPlay_Click(object sender, RoutedEventArgs e)
    {
        if (_current == null) return;

        Button? button = sender as Button;
        object? original = button?.Content;
        if (button != null)
        {
            button.IsEnabled = false;
            button.Content = "🐢 逐词中…";
        }

        try
        {
            bool ok = await SlowPlaySequenceAsync();
            if (!ok) ShowToast("逐词朗读不可用，请检查系统的英文语音包。");
        }
        finally
        {
            if (button != null)
            {
                button.Content = original ?? "🐢 逐词";
                button.IsEnabled = true;
            }
        }
    }

    private async void SlowPlay()
    {
        bool ok = await SlowPlaySequenceAsync();
        if (!ok) ShowToast("逐词朗读不可用，请检查系统的英文语音包。");
    }

    private async Task<bool> SlowPlaySequenceAsync()
    {
        if (_current == null) return false;
        var tokens = (UsesSentenceUnit ? PracticeSentence : _current.English)
            .Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0) return false;

        return await SpeechService.SpeakSequenceAsync(tokens);
    }

    private void Master_Click(object sender, RoutedEventArgs e)
    {
        if (_current == null) return;
        if (_isWordMode)
        {
            VocabStore.MarkMastered(_current.Id);
            ShowToast("已掌握：这一课与覆盖率同步更新");
        }
        else
        {
            DataStore.MarkMastered(_current.Id);
            ShowToast("已掌握：本课程与复习中不再出现");
        }
        _shell.RefreshChrome();
        if (_phase == PracticePhase.Answer) Next_Click(this, new RoutedEventArgs());
    }

    private void NewWord_Click(object sender, RoutedEventArgs e)
    {
        if (_current == null) return;
        if (_isWordMode)
        {
            VocabStore.MarkNew(_current.Id);
            ShowToast("已标为生词：下次训练会优先出现");
        }
        else
        {
            DataStore.MarkNew(_current.Id);
            ShowToast("已加入生词本，将尽快再次出现");
        }
        _shell.RefreshChrome();
    }

    private void UpdateProgress()
    {
        int total = Math.Max(1, _queue.Count);
        int cur = Math.Min(_index + 1, total);
        ProgressLabel.Text = $"({cur}/{_queue.Count})";
        SessionProgress.Value = _queue.Count == 0 ? 100 : _index * 100.0 / _queue.Count;
    }

    private void UpdateScoreUi(bool animate)
    {
        ScoreText.Text = _score.ToString();
        ComboText.Text = $"连击 {_combo}";
        ComboBadge.Background = _combo > 0
            ? (Brush)FindResource("YellowBrush")
            : (Brush)FindResource("SoftBrush");
        if (!animate || _combo == 0) return;
        if (ComboBadge.RenderTransform is not ScaleTransform scale)
        {
            scale = new ScaleTransform(1, 1);
            ComboBadge.RenderTransform = scale;
        }
        var a = new DoubleAnimation(1, 1.22, TimeSpan.FromMilliseconds(110))
        {
            AutoReverse = true, EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, a);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, a);
    }

    private static void PlayFeedbackSound(string badge)
    {
        if (badge == "Perfect" || badge == "Great") ClickSound.PlaySuccess();
        else ClickSound.PlayError();
    }

    private void ShowToast(string message) => InputTip.Text = message;

    private static string CleanLetters(string word) => new(word.Where(char.IsLetterOrDigit).ToArray());

    private static string NormalizeLetters(string text)
    {
        var sb = new System.Text.StringBuilder();
        foreach (char c in text.ToLowerInvariant())
            if (char.IsLetterOrDigit(c)) sb.Append(c);
            else if (c == ' ' && sb.Length > 0 && sb[^1] != ' ') sb.Append(' ');
        return sb.ToString().Trim();
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        int remaining = Math.Max(0, _queue.Count - _index - 1);
        if (_phase != PracticePhase.Summary && _answered > 0 && remaining > 0)
        {
            var result = MessageBox.Show(
                $"本次练习还有 {remaining} 句没练完。\n\n退出后会保留已经答过的记录，未答部分不会写入。\n要继续练吗？",
                "退出练习",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question,
                MessageBoxResult.No);
            if (result != MessageBoxResult.Yes) return;
        }

        if (ReturnToLearn != null) { _shell.ResumeLearn(ReturnToLearn); return; }
        if (_isWordMode) _shell.NavigateTo(_lessonNumber > 0 ? "course" : "vocab");
        else _shell.NavigateTo("home");
    }
}
