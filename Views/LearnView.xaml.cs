using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SentenceGym.Controls;
using SentenceGym.Services;

namespace SentenceGym.Views;

/// <summary>
/// 整课词卡学习页：先讲一遍，再进拼写测试。
///
/// 版式是横向三栏，不是上下堆叠——人眼横向扫读更省力：
///   左栏 = 这个词本身（音标 / 大字 / 词性 / 释义 / 记忆钩子 / 构词）
///   中栏 = 句子里怎么用（主例句 + 补充例句 + 真题句）
///   右栏 = 周边的词（短语搭配 / 同近义 / 同根 / 反义 / 同句词）
/// 一个词铺开 8 类信息，为的是「过度学习」：见得多，捞得回。
///
/// 这一页只负责「见过一面」——不判对错、不打分。认识/不认识都往前翻，
/// 区别只在「不认识」会被标成生词，复习时优先出现。
/// 学过的事实写进 WordMemory.IntroducedAt，课程点课时据此决定是先讲还是直接测。
/// </summary>
public partial class LearnView : UserControl
{
    private readonly MainWindow _host;
    private readonly List<CoreWord> _words;
    private readonly List<LearnCard> _cards;
    private readonly string _title;
    private readonly int _lesson;
    private int _index;
    private readonly bool _viewThenPractice;
    private bool _focusMode;
    private bool _hasSide;
    private bool _hasPeers;
    private bool _hasExample;
    private double _rightWidth;
    private bool _recallOpen;
    private bool _startTestAfterRecall;
    private readonly HashSet<string> _recallDone = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>左栏与右栏用的中性色。成分色、目标色统一由 SentenceBubbles 提供。</summary>
    private static readonly SolidColorBrush LimeBrushStatic = Freeze("#C9F26B");

    public LearnView(MainWindow host, List<CoreWord> words, string title, int lesson,
        bool viewThenPractice = false)
    {
        InitializeComponent();
        ApplyWordBubbleTheme();
        _focusMode = UserSettings.Current.WordFocusMode;
        _viewThenPractice = viewThenPractice;
        VolumeButton.Content = $"音量 · {SpeechService.VolumeLabel}";
        RateButton.Content = $"速度 · {SpeechService.RateLabel}";
        FocusButton.Content = _focusMode ? "看例句" : "专注背词";
        _host = host;
        _words = words;
        _title = title;
        _lesson = lesson;
        _cards = VocabStore.BuildLearnCards(words, lesson > 0
            ? (host.CourseTrack switch
            {
                CourseTrack.Cet4 => "四级词汇",
                CourseTrack.Daily => "日常生活",
                _ => "入门课程"
            })
            : "高频词");

        HeaderTitle.Text = title;
        StudyBar.Maximum = Math.Max(1, _cards.Count);
        Render();   // 构造即渲染，别等 Loaded——否则第一帧是空卡
        Loaded += (_, _) => Focus();
        PreviewKeyDown += View_KeyDown;
    }

    /// <summary>日间保留紫色泡泡，夜间换成卡片底色，避免白底白字。</summary>
    private void ApplyWordBubbleTheme()
    {
        if (ThemeService.IsNight)
        {
            WordBubble.Background = (Brush)FindResource("CardBrush");
            return;
        }

        var bubble = new RadialGradientBrush
        {
            GradientOrigin = new Point(0.35, 0.25),
            Center = new Point(0.42, 0.32),
            RadiusX = 0.85,
            RadiusY = 0.9
        };
        bubble.GradientStops.Add(new GradientStop(Color.FromRgb(255, 255, 255), 0));
        bubble.GradientStops.Add(new GradientStop(Color.FromRgb(251, 247, 255), 0.45));
        bubble.GradientStops.Add(new GradientStop(Color.FromRgb(239, 230, 252), 1));
        WordBubble.Background = bubble;
    }

    private static SolidColorBrush Freeze(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)!);
        brush.Freeze();
        return brush;
    }

    // ------------------------------------------------------------ 渲染

    private void Render()
    {
        if (_cards.Count == 0)
        {
            HeaderSub.Text = "这一课没有可学习的词。";
            return;
        }

        LearnCard card = _cards[_index];
        CoreWord? word = _words.FirstOrDefault(w => w.Id == card.Key);
        WordExtra? extra = WordExtras.Get(card.Word);

        // 翻页、从听写返回、切专注模式都从干净卡片开始；回忆层只由 BeginRecall 打开。
        RecallOverlay.Visibility = Visibility.Collapsed;
        _recallOpen = false;
        _startTestAfterRecall = false;

        // ---- 左栏：词本身 ----
        TagText.Text = card.Tag;
        PhoneticText.Text = string.IsNullOrWhiteSpace(card.Phonetic) ? " " : card.Phonetic;
        WordText.Text = card.Word;
        // 长词不能顶到泡泡边上再硬折行：宁可缩小两号，也要让它在泡泡里完整待着
        WordText.FontSize = card.Word.Length switch
        {
            <= 7 => 52,
            <= 9 => 44,
            <= 11 => 34,
            <= 13 => 29,
            _ => 25
        };
        PosText.Text = card.PartOfSpeech;

        // 主释义要和词性对得上：词书里 book 的第一义是动词「预订」，
        // 但卡片标的是名词——那就取名词义「书」，别让泡泡下面挂个用不上的意思
        string primary = PickPrimary(card, extra);
        MeaningText.Text = primary;

        var posBrush = Palette.PosColor(card.PartOfSpeech);
        PosLine.Background = posBrush;
        PosLine.Visibility = string.IsNullOrWhiteSpace(card.PartOfSpeech)
            ? Visibility.Collapsed : Visibility.Visible;

        RenderMeaningList(extra, primary);
        RenderForms(card);

        _hasExample = card.HasExample;
        FocusExampleText.Text = card.HasExample ? card.Example : "";
        FocusExampleZh.Text = card.HasExample ? card.ExampleZh : "";

        MnemonicBox.Visibility = extra?.HasMnemonic == true ? Visibility.Visible : Visibility.Collapsed;
        MnemonicText.Text = extra?.Mnemonic ?? "";

        MorphBox.Visibility = card.HasMorphology ? Visibility.Visible : Visibility.Collapsed;
        MorphText.Text = card.Morphology;

        StatLine.Text = BuildStat(card, word, extra);

        // ---- 右栏：周边的词 ----
        RenderPhrases(extra);
        RenderSynos(extra);
        RenderRels(extra);
        RenderAntos(extra);

        // 功能词（the / is / was 这类）不在四级词书里，右栏会全空。
        // 与其留一条空栏，不如收起来，把宽度让给例句——多读两句比看空白强。
        int sideSections = CountSideSections(extra);
        bool hasSide = sideSections > 0;
        _hasSide = hasSide;
        _rightWidth = hasSide ? (sideSections >= 2 ? 350 : 290) : 0;
        RightScroll.Visibility = hasSide ? Visibility.Visible : Visibility.Collapsed;
        RightSep.Visibility = hasSide ? Visibility.Visible : Visibility.Collapsed;
        // 只有一块周边信息时，右栏收窄——一条 350px 的栏里摆两行短语太浪费
        RightCol.Width = new GridLength(_rightWidth);

        // 同句词固定在左栏：它讲的是「这个词的句子」，跟左栏的词本身是一回事
        RenderPeers(word, LeftPeerPanel, withCaption: true);
        _hasPeers = LeftPeerPanel.Children.Count > 0;
        LeftPeerSection.Visibility = _hasPeers ? Visibility.Visible : Visibility.Collapsed;

        // ---- 中栏：句子里怎么用 ----
        // 每条例句现在多了「成分链 + 语法说明」两行，条数要收一收，
        // 否则中栏一屏只能看到一句半，反而不如少而完整。
        int budget = sideSections >= 2
            ? (extra?.HasExam == true ? 2 : 3)
            : (extra?.HasExam == true ? 3 : 4);
        RenderSentences(card, extra, budget);

        // ---- 头部与底部 ----
        string modeText = _focusMode
            ? "专注背词 · 每张即时回忆"
            : _viewThenPractice
                ? "看完就练 · 每张即时回忆"
                : "先看一遍 · 每张即时回忆，再拼写";
        HeaderSub.Text = _lesson > 0
            ? $"第 {_lesson} 课 · 共 {_cards.Count} 词 · {modeText}"
            : $"{_cards.Count} 个词 · {modeText}";

        int studied = _cards.Count(c => c.Introduced || VocabStore.IsIntroduced(c.Key));
        CounterText.Text = $"{_index + 1} / {_cards.Count}　已看过 {studied}";
        StudyBar.Value = studied;

        PrevButton.IsEnabled = _index > 0;

        bool last = _index >= _cards.Count - 1;
        // 看完就练：最后一张不再要求先点「开始测试」，而是把「认识」直接变成开始练习。
        // 这样最后一张也会被标记为已看过，不会因为最后一张没点「认识」而每次重进都重新过整课。
        KnowButton.Content = last && _viewThenPractice ? "看完就练 →" : "认识 · 回忆 →";
        KnowButton.Visibility = last && !_viewThenPractice ? Visibility.Collapsed : Visibility.Visible;
        TestButton.Visibility = last && !_viewThenPractice ? Visibility.Visible : Visibility.Collapsed;

        HintText.Text = _focusMode
            ? (last
                ? _viewThenPractice
                    ? "专注背词：最后一张。点「看完就练」前先做一次遮卡回忆。"
                    : "专注背词：只看词、音标、释义和词形。F 返回例句讲解，最后一张可直接开始测试。"
                : "专注背词：点「认识」后先遮住卡片，看中文拼一次。空格发音，F 返回例句讲解。")
            : (last
                ? _viewThenPractice
                    ? "这一课的词都见过了。点「看完就练」前先做一次遮卡回忆，再进练习。"
                    : "这一课的词都见过了。开始测试：看中文拼拼写，拼错会停留订正。"
                : "← → 翻页　空格 发音　点「认识」后先遮住卡片，看中文拼一次");

        ApplyFocusLayout();

        // 翻到新词时三栏都回到顶部；否则上一张卡滚到一半，下一张会从半截开始。
        LeftScroll.ScrollToTop();
        MiddleScroll.ScrollToTop();
        RightScroll.ScrollToTop();

        // 背单词页也吃「自动朗读」设置：翻到哪张卡，就把那个词读一遍。
        if (UserSettings.Current.AutoSpeak)
        {
            string speakWord = card.Word;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_index >= 0 && _index < _cards.Count && _cards[_index].Word == speakWord)
                    SpeechService.TrySpeak(speakWord);
            }), DispatcherPriority.Background);
        }
    }

    private static int CountSideSections(WordExtra? extra)
    {
        if (extra == null) return 0;
        int n = 0;
        if (extra.Phrases.Count > 0) n++;
        if (extra.Synos.Count > 0) n++;
        if (extra.Rels.Count > 0) n++;
        if (extra.Antos.Count > 0) n++;
        return n;
    }

    /// <summary>多义项：词书 trans 能把一个词的几层意思摊开，主释义之外才有信息量。</summary>
    /// <summary>
    /// 主释义：优先取词书里和卡片词性对得上的那一项，对不上才用词表自带的。
    /// 泡泡下面挂的意思必须是这个词在这一页要你记的那个，不是数据库里的第一条。
    /// </summary>
    private static string PickPrimary(LearnCard card, WordExtra? extra)
    {
        if (extra == null || extra.Trans.Count == 0) return card.Meaning;

        string pos = card.PartOfSpeech ?? "";
        foreach ((string itemPos, string cn) in extra.Trans)
        {
            if (string.IsNullOrWhiteSpace(cn)) continue;
            if (pos.Length > 0 && itemPos.Length > 0
                && !itemPos.Contains(pos) && !pos.Contains(itemPos)) continue;
            if (string.Equals(cn, card.Meaning, StringComparison.Ordinal)) return card.Meaning;
            return cn;
        }
        return card.Meaning;
    }

    private void RenderMeaningList(WordExtra? extra, string primary)
    {
        MeaningList.Children.Clear();
        if (extra == null) return;

        var shown = new List<string>();
        foreach ((string pos, string cn) in extra.Trans)
        {
            if (string.IsNullOrWhiteSpace(cn)) continue;
            // 主释义已经摊在上面了：只要这一条把主释义的每个义项都包住，就不再重复
            if (string.Equals(cn, primary, StringComparison.Ordinal)) continue;
            if (Covers(cn, primary)) continue;
            if (shown.Contains(cn)) continue;
            shown.Add(cn);

            var line = new TextBlock
            {
                FontSize = 16.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 5),
                LineHeight = 24, Foreground = (Brush)FindResource("MutedBrush")
            };
            if (!string.IsNullOrWhiteSpace(pos))
                line.Inlines.Add(new Run(pos + "　") { FontWeight = FontWeights.Bold, FontSize = 13.5 });
            line.Inlines.Add(new Run(cn));
            MeaningList.Children.Add(line);
            if (shown.Count >= 3) break;
        }
    }

    /// <summary>cn 是否已经把 primary 的每个义项都包含进去了（知道；认识；通晓 ⊇ 知道；认识）。</summary>
    private static bool Covers(string cn, string primary)
    {
        if (string.IsNullOrWhiteSpace(primary)) return false;
        string[] parts = primary.Split(new[] { '；', ';' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return false;
        foreach (string part in parts)
            if (!cn.Contains(part.Trim(), StringComparison.Ordinal)) return false;
        return true;
    }

    /// <summary>
    /// 词形变化：句子里真正出现的常常是变形（was / studied / later），
    /// 所以卡片上直接把这一族摊开。不规则动词查内置表，规则词按词性推，
    /// 推不准的词（长形容词、带连字符的）宁可不显示，也不给错形态。
    /// </summary>
    private void RenderForms(LearnCard card)
    {
        FormsPanel.Children.Clear();
        List<(string Label, string Form)> forms = WordFormHelper.Collect(card.Word, card.PartOfSpeech);
        FormsSection.Visibility = forms.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (forms.Count == 0) return;

        foreach ((string label, string form) in forms)
        {
            var chip = new Border
            {
                Background = (Brush)FindResource("SoftBrush"), CornerRadius = new CornerRadius(8),
                Padding = new Thickness(9, 4, 9, 5), Margin = new Thickness(0, 0, 6, 6)
            };
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock
            {
                Text = label, FontSize = 11, Foreground = (Brush)FindResource("MutedBrush")
            });
            stack.Children.Add(new TextBlock
            {
                Text = form, FontSize = 16.5, FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("InkBrush"), FontFamily = new FontFamily("Consolas, Microsoft YaHei UI")
            });
            chip.Child = stack;
            FormsPanel.Children.Add(chip);
        }
    }

    private static List<(string Label, string Form)> CollectForms(string raw, string pos)
    {
        string word = (raw ?? "").Trim().ToLowerInvariant();
        var result = new List<(string, string)>();
        if (word.Length < 2 || word.Contains(' ') || word.Contains('-')) return result;

        // 1) 这个词本身就是某个不规则动词的变形（was / went / been）：先给原形，再给同族
        foreach ((string lemma, WordForms.Inflection[] set) in WordForms.Irregular)
        {
            if (!set.Any(f => string.Equals(f.Form, word, StringComparison.Ordinal))) continue;
            result.Add(("原形", lemma));
            foreach (WordForms.Inflection item in set)
                if (!string.Equals(item.Form, word, StringComparison.Ordinal))
                    result.Add((LabelFor(item), item.Form));
            return result;
        }

        // 2) 不规则动词本身（be / go / take）：整族列出来
        if (WordForms.Irregular.TryGetValue(word, out WordForms.Inflection[]? irregular))
        {
            foreach (WordForms.Inflection item in irregular)
                result.Add((LabelFor(item), item.Form));
            return result;
        }

        // 3) 规则词：按词性只推该有的那一两种
        if (pos.Contains("名词"))
        {
            result.Add(("复数", Plural(word)));
            return result;
        }

        if (pos.Contains("动词"))
        {
            foreach (string type in new[] { "s", "ed", "ing" })
            {
                string? form = WordForms.Inflections(word)
                    .Where(i => i.Type == type)
                    .Select(i => i.Form)
                    .FirstOrDefault(f => !string.Equals(f, word, StringComparison.Ordinal));
                if (form != null) result.Add((FormLabel(type), form));
            }
            return result;
        }

        if (pos.Contains("形容词") && !pos.Contains("副词") && word.Length <= 7)
            return Comparatives(word);

        return result;
    }

    private static string FormLabel(string type) => type switch
    {
        "s" => "三单",
        "ed" => "过去式",
        "ing" => "现在分词",
        _ => type
    };

    /// <summary>WordForms 只分 s/ed/ing 三类，ed 里混着过去式和过去分词，这里按词形分开标。</summary>
    private static readonly HashSet<string> PastParticiples = new(StringComparer.OrdinalIgnoreCase)
    {
        "been", "done", "gone", "seen", "eaten", "taken", "given", "written", "spoken",
        "broken", "chosen", "forgotten", "driven", "worn", "thrown", "drawn", "flown",
        "known", "grown", "shown", "ridden", "risen", "shaken", "stolen", "woken",
        "beaten", "bitten", "hidden", "begun", "sung", "swum"
    };

    private static string LabelFor(WordForms.Inflection item)
    {
        if (item.Type == "ed" && (PastParticiples.Contains(item.Form) || item.Form.EndsWith("en")))
            return "过去分词";
        return FormLabel(item.Type);
    }

    private static string Plural(string word)
    {
        if (word.EndsWith('y') && "aeiou".IndexOf(word[^2]) < 0) return word[..^1] + "ies";
        if (word.EndsWith('s') || word.EndsWith('x') || word.EndsWith('z')
            || word.EndsWith("ch") || word.EndsWith("sh")) return word + "es";
        return word + "s";
    }

    /// <summary>比较级/最高级：只处理短词，拼写规则不确定的直接放弃。</summary>
    private static List<(string Label, string Form)> Comparatives(string word)
    {
        var list = new List<(string, string)>();
        string[] bad = { "ful", "ous", "ive", "ant", "ent", "ing", "ed", "al", "able" };
        if (bad.Any(word.EndsWith)) return list;

        bool consonantY = word.EndsWith('y') && "aeiou".IndexOf(word[^2]) < 0;
        bool cvc = word.Length >= 3
                   && "aeiou".IndexOf(word[^1]) < 0
                   && "aeiou".IndexOf(word[^2]) >= 0
                   && "aeiou".IndexOf(word[^3]) < 0
                   && word[^1] is not ('w' or 'y');

        if (consonantY)
        {
            list.Add(("比较级", word[..^1] + "ier"));
            list.Add(("最高级", word[..^1] + "iest"));
        }
        else if (word.EndsWith('e'))
        {
            list.Add(("比较级", word + "r"));
            list.Add(("最高级", word + "st"));
        }
        else if (cvc)
        {
            list.Add(("比较级", word + word[^1] + "er"));
            list.Add(("最高级", word + word[^1] + "est"));
        }
        else
        {
            list.Add(("比较级", word + "er"));
            list.Add(("最高级", word + "est"));
        }
        return list;
    }

    private string BuildStat(LearnCard card, CoreWord? word, WordExtra? extra)
    {
        var parts = new List<string> { card.Tag };
        if (word != null && word.Cet4Rank > 0 && !card.Tag.Contains("四级"))
            parts.Add($"四级 No.{word.Cet4Rank}");
        int pool = SentenceIndex.SentenceCountFor(card.Key);
        if (pool > 0) parts.Add($"语料里出现过 {pool} 句");
        if (extra?.IsViaLemma == true) parts.Add($"释义取自原形 {extra.Via}");
        return string.Join("　·　", parts);
    }

    // ------------------------------------------------------------ 例句

    private void RenderSentences(LearnCard card, WordExtra? extra, int max)
    {
        SentencePanel.Children.Clear();
        ExamBox.Visibility = Visibility.Collapsed;

        // 真题句要占一块纵向空间，前面就少铺一条——宁可少一句，也别让中栏滚起来
        int budget = extra?.HasExam == true ? Math.Max(1, max - 1) : max;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 主例句：卡片自己的那句，永远排第一
        if (card.HasExample)
        {
            SentencePanel.Children.Add(BuildSentenceCard(card.Example, card.ExampleZh, card.Word, true));
            seen.Add(Normalize(card.Example));
        }

        // 词书例句：多给两句不同语境
        if (extra != null)
        {
            foreach ((string en, string zh) in extra.Sentences)
            {
                if (SentencePanel.Children.Count >= budget) break;
                if (!seen.Add(Normalize(en))) continue;
                SentencePanel.Children.Add(BuildSentenceCard(en, zh, card.Word, false));
            }
        }

        // 语料里还能复现它的句子：补到预算上限
        foreach (SentenceRef more in SentenceIndex.SentencesFor(card.Key, budget + 3))
        {
            if (SentencePanel.Children.Count >= budget) break;
            if (!seen.Add(Normalize(more.Text))) continue;
            SentencePanel.Children.Add(BuildSentenceCard(more.Text, more.Chinese, card.Word, false));
        }

        // 真题句
        if (extra?.HasExam == true)
        {
            ExamLabel.Text = extra.ExamLabel;
            ExamBubbles.Children.Clear();
            ExamBubbles.Children.Add(SentenceBubbles.Build(extra.ExamText, card.Word, BubbleStyle.Exam,
                onWordClickWithAnchor: (token, anchor) => _host.ShowWordCard(token.Text, token, anchor)));
            SyntaxReport? examReport = SentenceBubbles.Analyze(extra.ExamText);
            ExamSyntax.Children.Clear();
            SentenceBubbles.FillStructure(ExamSyntax, examReport, 12.5);
            FrameworkElement? examNotes = SentenceBubbles.BuildClauseNotes(examReport, BubbleStyle.Exam);
            if (examNotes != null) ExamSyntax.Children.Add(new Border { Child = examNotes, Margin = new Thickness(0, 6, 0, 0) });
            ExamBox.Visibility = Visibility.Visible;
        }
    }

    private static string Normalize(string text) =>
        (text ?? "").Trim().TrimEnd('.', '!', '?', '。').ToLowerInvariant();

    private Border BuildSentenceCard(string english, string chinese, string word, bool primary)
    {
        SyntaxReport? report = SentenceBubbles.Analyze(english);
        var stack = new StackPanel();

        var en = SentenceBubbles.Build(english, word, primary ? BubbleStyle.Primary : BubbleStyle.Secondary,
            onWordClickWithAnchor: (token, anchor) => _host.ShowWordCard(token.Text, token, anchor));
        // 逐词拆成泡泡：每个词都带词性和中文，从句再括起来
        stack.Children.Add(en);

        if (!string.IsNullOrWhiteSpace(chinese))
            stack.Children.Add(new TextBlock
            {
                Text = chinese, FontSize = primary ? 18 : 16.5, TextWrapping = TextWrapping.Wrap,
                Foreground = (Brush)FindResource("MutedBrush"), Margin = new Thickness(0, primary ? 7 : 5, 0, 0)
            });

        // 结构行：句型名 + 成分链（主语 + 系动词 + 表语），把所有句子的主谓宾都摊在明面上
        var structure = new WrapPanel { Margin = new Thickness(0, primary ? 9 : 7, 0, 0) };
        SentenceBubbles.FillStructure(structure, report, primary ? 15 : 14);
        if (structure.Children.Count > 0) stack.Children.Add(structure);

        // 从句清单：哪几个词是一伙的、这伙人顶什么成分、自己是什么句型
        FrameworkElement? notes = SentenceBubbles.BuildClauseNotes(report, primary ? BubbleStyle.Primary : BubbleStyle.Secondary);
        if (notes != null) stack.Children.Add(notes);

        // 句型的语法解释：只跟在句子后面，不另起一块，读句子时顺手就看了
        if (report != null && primary && !string.IsNullOrWhiteSpace(report.StructureNote)
            && !report.StructureNote.StartsWith("槽位序列不在"))
            stack.Children.Add(new TextBlock
            {
                Text = report.StructureNote, FontSize = 14.5, LineHeight = 23,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0),
                Foreground = (Brush)FindResource("MutedBrush")
            });

        return new Border
        {
            Background = (Brush)FindResource(primary ? "SkySoftBrush" : "CardBrush"),
            BorderBrush = primary ? Brushes.Transparent : (Brush)FindResource("SoftBrush"),
            BorderThickness = new Thickness(primary ? 0 : 1.2),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(primary ? 18 : 14, primary ? 15 : 11,
                primary ? 18 : 14, primary ? 15 : 11),
            Margin = new Thickness(0, 0, 0, primary ? 10 : 8),
            Child = stack
        };
    }


    // ------------------------------------------------------------ 右栏

    private void RenderPhrases(WordExtra? extra)
    {
        PhrasePanel.Children.Clear();
        PhraseSection.Visibility = extra?.Phrases.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (extra == null) return;

        foreach ((string en, string zh) in extra.Phrases.Take(6))
        {
            var line = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            line.Children.Add(new TextBlock
            {
                Text = en, FontSize = 19, FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("InkBrush"), TextWrapping = TextWrapping.Wrap
            });
            if (!string.IsNullOrWhiteSpace(zh))
                line.Children.Add(new TextBlock
                {
                    Text = zh, FontSize = 17, Foreground = (Brush)FindResource("MutedBrush"),
                    TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0)
                });
            PhrasePanel.Children.Add(line);
        }
    }

    private void RenderSynos(WordExtra? extra)
    {
        SynoPanel.Children.Clear();
        SynoSection.Visibility = extra?.Synos.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (extra == null) return;

        foreach (WordExtraGroup group in extra.Synos)
        {
            var card = new Border
            {
                Background = (Brush)FindResource("CardBrush"), BorderBrush = (Brush)FindResource("SoftBrush"),
                BorderThickness = new Thickness(1.2), CornerRadius = new CornerRadius(10),
                Padding = new Thickness(13, 10, 13, 11), Margin = new Thickness(0, 0, 0, 10)
            };
            var stack = new StackPanel();
            if (!string.IsNullOrWhiteSpace(group.Pos) || !string.IsNullOrWhiteSpace(group.Chinese))
                stack.Children.Add(new TextBlock
                {
                    Text = string.Join("　", new[] { group.Pos, group.Chinese }
                        .Where(s => !string.IsNullOrWhiteSpace(s))),
                    FontSize = 13.5, Foreground = (Brush)FindResource("MutedBrush"),
                    TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6)
                });
            stack.Children.Add(new TextBlock
            {
                Text = string.Join("　", group.Words.Select(w => w.Word)),
                FontSize = 20, FontWeight = FontWeights.SemiBold, LineHeight = 29,
                Foreground = (Brush)FindResource("InkBrush"), TextWrapping = TextWrapping.Wrap
            });
            card.Child = stack;
            SynoPanel.Children.Add(card);
        }
    }

    private void RenderRels(WordExtra? extra)
    {
        RelPanel.Children.Clear();
        RelSection.Visibility = extra?.Rels.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (extra == null) return;

        foreach (WordExtraGroup group in extra.Rels)
        {
            var line = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            line.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(group.Pos) ? "同族" : group.Pos,
                FontSize = 13, FontWeight = FontWeights.Bold,
                Foreground = (Brush)FindResource("MutedBrush"), Margin = new Thickness(0, 0, 0, 3)
            });
            foreach ((string text, string meaning) in group.Words)
            {
                var row = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 2) };
                row.Inlines.Add(new Run(text)
                {
                    FontSize = 19, FontWeight = FontWeights.SemiBold,
                    Foreground = (Brush)FindResource("InkBrush")
                });
                if (!string.IsNullOrWhiteSpace(meaning))
                    row.Inlines.Add(new Run("　" + meaning)
                    {
                        FontSize = 15, Foreground = (Brush)FindResource("MutedBrush")
                    });
                line.Children.Add(row);
            }
            RelPanel.Children.Add(line);
        }
    }

    private void RenderAntos(WordExtra? extra)
    {
        AntoPanel.Children.Clear();
        AntoSection.Visibility = extra?.Antos.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (extra == null) return;

        var wrap = new WrapPanel();
        foreach (string anto in extra.Antos)
            wrap.Children.Add(new Border
            {
                Background = (Brush)FindResource("SoftBrush"), CornerRadius = new CornerRadius(999),
                Padding = new Thickness(12, 4, 12, 5), Margin = new Thickness(0, 0, 7, 7),
                Child = new TextBlock { Text = anto, FontSize = 18, Foreground = (Brush)FindResource("InkBrush") }
            });
        AntoPanel.Children.Add(wrap);
    }

    /// <summary>同句词：这个词的主例句里还藏着哪些词表词，顺手一起收。</summary>
    private void RenderPeers(CoreWord? word, Panel panel, bool withCaption)
    {
        panel.Children.Clear();
        if (word == null) return;

        SentenceRef? best = SentenceIndex.BestFor(word.Id, word);
        if (best == null) return;

        IReadOnlyList<CoreWord> peers = SentenceIndex.PeersOf(best, word);
        if (peers.Count == 0) return;

        var wrap = new WrapPanel();
        foreach (CoreWord peer in peers.Take(8))
            wrap.Children.Add(new Border
            {
                Background = LimeBrushStatic, CornerRadius = new CornerRadius(999),
                Padding = new Thickness(12, 4, 12, 5), Margin = new Thickness(0, 0, 7, 7),
                Child = new TextBlock
                {
                    Text = $"{peer.Word} {ShortMeaning(peer.Meaning)}",
                    FontSize = 15.5, Foreground = (Brush)FindResource("InkBrush")
                }
            });
        panel.Children.Add(wrap);

        if (!withCaption) return;
        panel.Children.Add(new TextBlock
        {
            Text = $"“{best.Text}”",
            FontSize = 13.5, Foreground = (Brush)FindResource("MutedBrush"),
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0)
        });
    }

    private static string ShortMeaning(string meaning)
    {
        string text = (meaning ?? "").Trim();
        int cut = text.IndexOfAny(new[] { '；', ';', '，', ',' });
        if (cut > 0) text = text[..cut];
        return text.Length > 8 ? text[..8] : text;
    }

    // ------------------------------------------------------------ 操作

    /// <summary>专注背词：收起例句和周边词，只留词、音标、释义、词形和记忆钩子。</summary>
    private void ApplyFocusLayout()
    {
        LeftCol.Width = _focusMode ? new GridLength(1, GridUnitType.Star) : new GridLength(300);
        MiddleCol.Width = _focusMode ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        MiddleCol.MinWidth = _focusMode ? 0 : 320;
        RightCol.Width = _focusMode ? new GridLength(0) : new GridLength(_rightWidth);
        LeftSep.Visibility = _focusMode ? Visibility.Collapsed : Visibility.Visible;
        MiddleScroll.Visibility = _focusMode ? Visibility.Collapsed : Visibility.Visible;
        RightSep.Visibility = _focusMode || !_hasSide ? Visibility.Collapsed : Visibility.Visible;
        RightScroll.Visibility = _focusMode || !_hasSide ? Visibility.Collapsed : Visibility.Visible;
        LeftScroll.Padding = _focusMode
            ? new Thickness(52, 34, 52, 34)
            : new Thickness(26, 24, 22, 24);
        LeftScroll.VerticalContentAlignment = _focusMode ? VerticalAlignment.Center : VerticalAlignment.Top;
        LeftPanel.HorizontalAlignment = _focusMode ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        LeftPanel.MinWidth = _focusMode ? 520 : 0;
        LeftPanel.MaxWidth = _focusMode ? 560 : double.PositiveInfinity;
        TagPill.HorizontalAlignment = _focusMode ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        WordBubbleGrid.HorizontalAlignment = _focusMode ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        FocusExampleBox.Visibility = _focusMode && _hasExample ? Visibility.Visible : Visibility.Collapsed;
        LeftPeerSection.Visibility = _focusMode || !_hasPeers ? Visibility.Collapsed : Visibility.Visible;
        StatLine.Visibility = _focusMode ? Visibility.Collapsed : Visibility.Visible;
        FocusButton.Content = _focusMode ? "看例句" : "专注背词";
    }

    private void Advance()
    {
        if (_index >= _cards.Count - 1)
        {
            if (_viewThenPractice)
            {
                StartTest();
                return;
            }
            Render();
            return;
        }
        _index++;
        Render();
    }

    /// <summary>
    /// 每张卡只做一次短回忆：先看中文，再拼刚才的词；不增加正式测试题量。
    /// 记不住就回卡再看，下一次点「认识」可以再试一次。
    /// </summary>
    private void BeginRecallOrAdvance()
    {
        if (_cards.Count == 0) return;
        LearnCard card = _cards[_index];
        if (_recallDone.Contains(card.Key))
        {
            Advance();
            return;
        }
        BeginRecall(card);
    }

    private void BeginRecall(LearnCard card)
    {
        _recallOpen = true;
        RecallOverlay.Visibility = Visibility.Visible;
        RecallMeta.Text = $"第 {_index + 1} / {_cards.Count} 张 · {card.PartOfSpeech}";
        RecallPromptZh.Text = string.IsNullOrWhiteSpace(MeaningText.Text) ? card.Meaning : MeaningText.Text;
        RecallInput.Text = "";
        RecallInput.IsEnabled = true;
        RecallCheckButton.Visibility = Visibility.Visible;
        RecallBackButton.Visibility = Visibility.Collapsed;
        RecallNextButton.Visibility = Visibility.Collapsed;
        RecallFeedback.Text = "看中文，拼出刚才的词；想不起来就回卡再看。";
        HintText.Text = "遮住卡片，看中文拼一次；记不住就回卡再看。";
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_recallOpen) RecallInput.Focus();
        }), DispatcherPriority.Background);
    }

    private void RecallCheck_Click(object sender, RoutedEventArgs e)
    {
        if (!_recallOpen || _cards.Count == 0) return;
        LearnCard card = _cards[_index];
        string typed = NormalizeRecall(RecallInput.Text);
        string answer = NormalizeRecall(card.Word);
        if (typed == answer)
        {
            _recallDone.Add(card.Key);
            RecallInput.IsEnabled = false;
            RecallCheckButton.Visibility = Visibility.Collapsed;
            RecallBackButton.Visibility = Visibility.Collapsed;
            RecallNextButton.Visibility = Visibility.Visible;
            RecallFeedback.Text = $"拼对了：{card.Word}　·　下一张继续";
            HintText.Text = "拼对了，点「下一张」继续。";
            return;
        }

        RecallInput.IsEnabled = false;
        RecallCheckButton.Visibility = Visibility.Collapsed;
        RecallBackButton.Visibility = Visibility.Visible;
        RecallFeedback.Text = $"差一点，正确拼写是 {card.Word}。回卡再看一眼，再试一次。";
        HintText.Text = "差一点；回卡再看一眼，再试一次。";
    }

    private static string NormalizeRecall(string value)
    {
        return string.Join(" ", (value ?? "")
            .Trim()
            .TrimEnd('.', '!', '?')
            .ToLowerInvariant()
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private void RecallBack_Click(object sender, RoutedEventArgs e)
    {
        _recallOpen = false;
        RecallOverlay.Visibility = Visibility.Collapsed;
        HintText.Text = "回到卡片再瞄一眼；看完再试一次这次回忆。";
        Focus();
    }

    private void RecallNext_Click(object sender, RoutedEventArgs e)
    {
        if (!_recallOpen) return;
        if (_startTestAfterRecall)
        {
            _startTestAfterRecall = false;
            StartTest();
            return;
        }
        Advance();
    }

    private void RecallInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            if (RecallNextButton.Visibility == Visibility.Visible) RecallNext_Click(this, new RoutedEventArgs());
            else RecallCheck_Click(this, new RoutedEventArgs());
            return;
        }
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            RecallBack_Click(this, new RoutedEventArgs());
        }
    }

    private void Know_Click(object sender, RoutedEventArgs e)
    {
        if (_cards.Count == 0 || _recallOpen) return;
        VocabStore.MarkIntroduced(_cards[_index].Key);
        BeginRecallOrAdvance();
    }

    private void Unknown_Click(object sender, RoutedEventArgs e)
    {
        if (_cards.Count == 0 || _recallOpen) return;
        // 不认识 = 记成生词，下次复习优先出现；但仍然算「见过一面」，不会再来回卡学习页
        VocabStore.MarkIntroduced(_cards[_index].Key);
        VocabStore.MarkNew(_cards[_index].Key);
        BeginRecallOrAdvance();
    }

    private void Prev_Click(object sender, RoutedEventArgs e)
    {
        if (_index <= 0) return;
        _index--;
        Render();
    }

    private void WordBubble_Click(object sender, MouseButtonEventArgs e)
    {
        if (_cards.Count == 0) return;
        if (!SpeechService.TrySpeak(_cards[_index].Word))
            HintText.Text = "系统未安装英文语音包，朗读不可用。";
        e.Handled = true;
    }

    private void Volume_Click(object sender, RoutedEventArgs e)
    {
        string label = SpeechService.CycleVolume();
        UserSettings.Current.SpeechVolume = SpeechService.VolumeKey;
        UserSettings.Current.Save();
        VolumeButton.Content = $"音量 · {label}";
        HintText.Text = label == "最大"
            ? "朗读音量切到「最大」；这是内置最大档，仍嫌小就再调高 Windows 系统音量。"
            : $"朗读音量切到「{label}」，下一次发音就用这一档。";
        if (_cards.Count > 0) SpeechService.TrySpeak(_cards[_index].Word);
    }

    private void Rate_Click(object sender, RoutedEventArgs e)
    {
        string label = SpeechService.CycleRate();
        UserSettings.Current.SpeechRate = SpeechService.RateKey;
        UserSettings.Current.Save();
        RateButton.Content = $"速度 · {label}";
        HintText.Text = label == "慢速"
            ? "朗读切到慢速，词和句子都会放慢一点；再点一次回到正常。"
            : "朗读速度回到正常。";
        if (_cards.Count > 0) SpeechService.TrySpeak(_cards[_index].Word);
    }

    private void Focus_Click(object sender, RoutedEventArgs e)
    {
        _focusMode = !_focusMode;
        UserSettings.Current.WordFocusMode = _focusMode;
        UserSettings.Current.Save();
        Render();
        HintText.Text = _focusMode
            ? "已进入专注背词：只留词、音标、释义和词形。F 或「看例句」随时切回。"
            : "已回到例句讲解：逐词成分和周边词都展开。F 或「专注背词」可以再收起。";
    }

    private void Speak_Click(object sender, RoutedEventArgs e)
    {
        if (_cards.Count == 0) return;
        if (!SpeechService.TrySpeak(_cards[_index].Word)) HintText.Text = "系统未安装英文语音包，朗读不可用。";
    }

    private void Skip_Click(object sender, RoutedEventArgs e) => StartTest();

    private void Exit_Click(object sender, RoutedEventArgs e) =>
        _host.NavigateTo(_lesson > 0 ? "course" : "vocab");

    private void Test_Click(object sender, RoutedEventArgs e)
    {
        if (_cards.Count == 0 || _recallOpen) return;
        if (!_recallDone.Contains(_cards[_index].Key))
        {
            _startTestAfterRecall = true;
            BeginRecall(_cards[_index]);
            return;
        }
        StartTest();
    }

    private void StartTest()
    {
        if (_cards.Count == 0) return;
        // 最后一张原来只显示「开始测试」，点它并不会写 IntroducedAt；
        // 结果整课永远差最后一个词，下次进课又被拉回词卡。这里补上最后一张的「看过」。
        if (_index >= _cards.Count - 1)
            VocabStore.MarkIntroduced(_cards[_index].Key);
        _host.StartWordPracticeFromLearn(_words, _title, _lesson);
    }

    private void Dictate_Click(object sender, RoutedEventArgs e)
    {
        if (_cards.Count == 0) return;
        _host.StartExampleDictation(_words[_index], _cards[_index], this);
    }

    /// <summary>听写答完后回来，停在原来那张卡上。</summary>
    public void ResumeAfterDictation()
    {
        Render();
        Focus();
    }

    /// <summary>冒烟测试专用：回答当前词卡的即时回忆。</summary>
    internal string CurrentWordForSmoke => _cards.Count == 0 ? "" : _cards[_index].Word;

    private void View_KeyDown(object sender, KeyEventArgs e)
    {
        if (_cards.Count == 0) return;
        if (_recallOpen)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                RecallBack_Click(this, new RoutedEventArgs());
            }
            else if (e.Key == Key.Enter)
            {
                e.Handled = true;
                if (RecallNextButton.Visibility == Visibility.Visible) RecallNext_Click(this, new RoutedEventArgs());
                else RecallCheck_Click(this, new RoutedEventArgs());
            }
            return;
        }
        switch (e.Key)
        {
            case Key.Left:
                Prev_Click(this, new RoutedEventArgs());
                e.Handled = true;
                break;
            case Key.Right:
            case Key.Enter:
                Know_Click(this, new RoutedEventArgs());
                e.Handled = true;
                break;
            case Key.Space:
                Speak_Click(this, new RoutedEventArgs());
                e.Handled = true;
                break;
            case Key.F:
                Focus_Click(this, new RoutedEventArgs());
                e.Handled = true;
                break;
            case Key.R:
                Rate_Click(this, new RoutedEventArgs());
                e.Handled = true;
                break;
            case Key.Escape:
                _host.NavigateTo(_lesson > 0 ? "course" : "vocab");
                e.Handled = true;
                break;
        }
    }
}
