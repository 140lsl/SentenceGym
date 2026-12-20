using System.Diagnostics;
using System.Speech.Synthesis;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using SentenceGym.Controls;
using SentenceGym.Services;

namespace SentenceGym.Views;

/// <summary>
/// 新闻全文阅读页：默认把每个词排成参考图里的色块（上方成分/词性、下方中文），
/// 每句末尾给句型和结构说明；开关一关就是纯原文。点词块在右下角浮出单词卡。
/// 成分来自本机 spaCy；解析不可用时自动退回纯原文，不硬贴错误标签。
/// </summary>
public partial class NewsArticleView : UserControl
{
    private readonly MainWindow _shell;
    private readonly NewsArticle _article;
    private readonly Dictionary<string, ParserResult> _parserResults = new(StringComparer.OrdinalIgnoreCase);
    private bool _annotationsOn = true;
    private int _displayMode; // 0=骨干，1=标准，2=完整
    private bool _analysisReady;
    private bool _articleReading;
    private bool _articlePaused;
    private SpeechSynthesizer? _articleVoice;
    private string _articleSpeechText = "";
    private readonly List<SpeechSentenceSpan> _speechSpans = new();
    private readonly Dictionary<int, SentenceView> _sentenceViews = new();
    private SentenceView? _highlightedSentence;
    private ChipWord? _highlightedWord;

    private static readonly char[] TrimChars =
    {
        '.', ',', '!', '?', ';', ':', '"', '\'', '(', ')', '…', '—', '。', '，', '！', '？'
    };

    private static readonly Dictionary<string, SolidColorBrush> InlineBrushes = new()
    {
        ["主语"] = Freeze("#3F6FD1"),
        ["谓语"] = Freeze("#D9477F"),
        ["补语"] = Freeze("#D9477F"),
        ["宾语"] = Freeze("#D17A22"),
        ["表语"] = Freeze("#1F8C99"),
        ["状语"] = Freeze("#8B5CC7"),
        ["定语"] = Freeze("#7A9A2E")
    };

    private static readonly SolidColorBrush ReadingHighlightBrush = Freeze("#C9F26B");
    private static readonly SolidColorBrush ReadingHighlightBorder = Freeze("#6B8D1E");
    private static readonly SolidColorBrush ReadingInkBrush = Freeze("#17181A");
    private static readonly SolidColorBrush FadedReadingInkBrush = Freeze("#B4AEA2");
    private static readonly SolidColorBrush ReadingSentenceTint = Tint(Freeze("#C9F26B"), 18);

    public NewsArticleView(MainWindow shell, NewsArticle article)
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            ArticleScroll.ScrollToTop();
            Dispatcher.BeginInvoke(new Action(() => ArticleScroll.ScrollToTop()),
                DispatcherPriority.Loaded);
        };
        Unloaded += (_, _) =>
        {
            StopArticleSpeech(updateUi: false);
            _articleVoice?.Dispose();
            _articleVoice = null;
        };

        _shell = shell;
        _article = article;

        AnnotationToggle.Content = "拆解中…";
        AnnotationToggle.IsEnabled = false;
        ScopeButton.IsEnabled = false;
        UpdateScopeUi();
        SpeakArticleButton.Content = "解析中…";
        SpeakArticleButton.IsEnabled = false;
        RenderBody();
        RefreshSaveState();
        _ = AnalyzeArticleAsync();
    }

    /// <summary>逐句解析整篇文章；完成之前正文先显示纯原文，避免半截标注闪来闪去。</summary>
    private async Task AnalyzeArticleAsync()
    {
        bool any = false;
        try
        {
            if (!ParserService.Shared.Available)
                throw new InvalidOperationException("本地解析器不可用");

            await ParserService.Shared.WarmUpAsync();

            foreach (string raw in _article.Sentences.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string sentence = raw.Trim();
                if (sentence.Length == 0 || _parserResults.ContainsKey(sentence)) continue;
                try
                {
                    ParserResult result = await ParserService.Shared.ParseAsync(sentence);
                    if (result.Ok && result.Tokens.Count > 0)
                    {
                        _parserResults[sentence] = result;
                        any = true;
                    }
                }
                catch
                {
                    // 单句失败就留成纯文本，不影响整篇阅读
                }
            }
        }
        catch
        {
            // 整个引擎不可用时，正文和词卡仍然可用
        }

        _analysisReady = true;
        if (any)
        {
            AnnotationToggle.IsEnabled = true;
            ScopeButton.IsEnabled = true;
            AnnotationToggle.Content = _annotationsOn ? "隐藏成分" : "显示成分";
            UpdateScopeUi();
            if (_annotationsOn) RenderBody();
        }
        else
        {
            AnnotationToggle.Content = "成分不可用";
            AnnotationToggle.IsEnabled = false;
            ScopeButton.IsEnabled = false;
            LegendText.Visibility = Visibility.Collapsed;
        }

        SpeakArticleButton.Content = "朗读全文";
        SpeakArticleButton.IsEnabled = true;
    }

    private void ToggleAnnotations_Click(object sender, RoutedEventArgs e)
    {
        if (!_analysisReady) return;
        StopArticleSpeech();
        _annotationsOn = !_annotationsOn;
        AnnotationToggle.Content = _annotationsOn ? "隐藏成分" : "显示成分";
        UpdateScopeUi();
        RenderBody();
    }

    private void Scope_Click(object sender, RoutedEventArgs e)
    {
        if (!_analysisReady) return;
        StopArticleSpeech();
        _displayMode = (_displayMode + 1) % 3;
        UpdateScopeUi();
        RenderBody();
    }

    private void UpdateScopeUi()
    {
        ScopeButton.Content = _displayMode switch
        {
            0 => "范围：骨干",
            1 => "范围：标准",
            _ => "范围：完整"
        };
        LegendText.Text = _displayMode switch
        {
            0 => "只保留主干卡片；其余整张词卡被磨砂层盖住，先抓主语、谓语、宾语/表语。",
            1 => "只保留主干卡片；其余整张词卡被磨砂层盖住，但比骨干档透一点。",
            _ => "所有词卡都显示：词性小字、英文词块、中文释义全部清楚。"
        };
        LegendText.Visibility = _annotationsOn ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>点正文或标题空白处收起词卡；点在词卡内部不收起。</summary>
    private void Root_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (WordCardOverlay.Visibility != Visibility.Visible) return;
        if (WordCardOverlay.IsMouseOver) return;
        WordCardOverlay.Visibility = Visibility.Collapsed;
    }

    private void SpeakArticle_Click(object sender, RoutedEventArgs e)
    {
        if (_articleReading)
        {
            if (_articlePaused) ResumeArticleSpeech();
            else PauseArticleSpeech();
            return;
        }

        StartArticleSpeech();
    }

    private void StartArticleSpeech()
    {
        if (!BuildArticleSpeechIndex())
        {
            SpeakArticleButton.Content = "正文为空";
            return;
        }

        StopArticleSpeech(updateUi: false);
        try
        {
            _articleVoice = CreateArticleVoice();
            _articleReading = true;
            _articlePaused = false;
            _articleVoice.SpeakAsync(_articleSpeechText);
            UpdateSpeechButtons();
        }
        catch
        {
            StopArticleSpeech(updateUi: false);
            SpeakArticleButton.Content = "朗读不可用";
            SpeakArticleButton.IsEnabled = false;
            SpeakArticleButton.ToolTip = "系统未安装英文语音包，或语音合成失败。";
        }
    }

    private SpeechSynthesizer CreateArticleVoice()
    {
        var voice = new SpeechSynthesizer();
        voice.SetOutputToDefaultAudioDevice();

        // 系统里通常同时装了中文和英文语音；显式挑一个英文声音，避免英文文章被中文引擎读得断断续续。
        foreach (InstalledVoice installed in voice.GetInstalledVoices())
        {
            if (!installed.Enabled) continue;
            if (installed.VoiceInfo.Culture.TwoLetterISOLanguageName
                .Equals("en", StringComparison.OrdinalIgnoreCase))
            {
                voice.SelectVoice(installed.VoiceInfo.Name);
                break;
            }
        }

        voice.Rate = 0;
        voice.Volume = 100;
        voice.SpeakProgress += ArticleVoice_SpeakProgress;
        voice.SpeakCompleted += ArticleVoice_SpeakCompleted;
        return voice;
    }

    private void ArticleVoice_SpeakProgress(object? sender, SpeakProgressEventArgs e)
    {
        if (!ReferenceEquals(sender, _articleVoice) || !_articleReading) return;
        int position = e.CharacterPosition;
        Dispatcher.BeginInvoke(new Action(() => HighlightSpeechPosition(position)),
            DispatcherPriority.Background);
    }

    private void ArticleVoice_SpeakCompleted(object? sender, SpeakCompletedEventArgs e)
    {
        if (!ReferenceEquals(sender, _articleVoice)) return;
        if (e.Error != null)
        {
            Dispatcher.BeginInvoke(new Action(FailArticleSpeech), DispatcherPriority.Background);
            return;
        }
        Dispatcher.BeginInvoke(new Action(FinishArticleSpeech), DispatcherPriority.Background);
    }

    private void PauseArticleSpeech()
    {
        try
        {
            _articleVoice?.Pause();
            _articlePaused = true;
            UpdateSpeechButtons();
        }
        catch { /* 已经读完时按钮会自然恢复 */ }
    }

    private void ResumeArticleSpeech()
    {
        try
        {
            _articleVoice?.Resume();
            _articlePaused = false;
            UpdateSpeechButtons();
        }
        catch { /* 已经读完时按钮会自然恢复 */ }
    }

    private void StopSpeaking_Click(object sender, RoutedEventArgs e) => StopArticleSpeech();

    private void StopArticleSpeech(bool updateUi = true)
    {
        _articleReading = false;
        _articlePaused = false;

        SpeechSynthesizer? voice = _articleVoice;
        _articleVoice = null;
        if (voice != null)
        {
            try { voice.SpeakAsyncCancelAll(); } catch { }
            try { voice.Dispose(); } catch { }
        }

        ClearReadingHighlights();
        if (updateUi) UpdateSpeechButtons();
    }

    private void FinishArticleSpeech()
    {
        _articleReading = false;
        _articlePaused = false;
        ClearReadingHighlights();
        UpdateSpeechButtons();
    }

    private void FailArticleSpeech()
    {
        StopArticleSpeech(updateUi: false);
        SpeakArticleButton.Content = "朗读不可用";
        SpeakArticleButton.IsEnabled = false;
        SpeakArticleButton.ToolTip = "系统语音合成失败，请检查 Windows 的英文语音包。";
    }

    private void UpdateSpeechButtons()
    {
        if (_articleReading)
        {
            SpeakArticleButton.IsEnabled = true;
            SpeakArticleButton.Content = _articlePaused ? "继续朗读" : "暂停朗读";
            StopSpeakingButton.Visibility = Visibility.Visible;
            ReadingDock.Visibility = Visibility.Visible;
            DockPauseButton.Content = _articlePaused ? "继续" : "暂停";
        }
        else
        {
            SpeakArticleButton.IsEnabled = true;
            SpeakArticleButton.Content = "朗读全文";
            StopSpeakingButton.Visibility = Visibility.Collapsed;
            ReadingDock.Visibility = Visibility.Collapsed;
        }
    }

    private void DockPause_Click(object sender, RoutedEventArgs e)
    {
        if (!_articleReading) return;
        if (_articlePaused) ResumeArticleSpeech();
        else PauseArticleSpeech();
    }

    private void DockStop_Click(object sender, RoutedEventArgs e) => StopArticleSpeech();

    /// <summary>把整篇文章按句拼成朗读文本，并记住每一句/每个词在整段文本里的位置。</summary>
    private bool BuildArticleSpeechIndex()
    {
        _speechSpans.Clear();
        var builder = new StringBuilder();

        for (int index = 0; index < _article.Sentences.Count; index++)
        {
            string sentence = _article.Sentences[index].Trim();
            if (sentence.Length == 0) continue;

            if (builder.Length > 0) builder.Append(' ');
            int start = builder.Length;
            builder.Append(sentence);
            _speechSpans.Add(new SpeechSentenceSpan
            {
                SentenceIndex = index,
                Start = start,
                End = builder.Length
            });
        }

        _articleSpeechText = builder.ToString();
        return _articleSpeechText.Length > 0;
    }

    private void HighlightSpeechPosition(int position)
    {
        if (!_articleReading || _speechSpans.Count == 0) return;

        SpeechSentenceSpan? span = _speechSpans.FirstOrDefault(item =>
            position >= item.Start && position < item.End);
        if (span == null)
        {
            span = _speechSpans.LastOrDefault(item => item.Start <= position)
                   ?? _speechSpans[0];
        }

        SentenceView? view = _sentenceViews.TryGetValue(span.SentenceIndex, out SentenceView? found)
            ? found
            : null;
        if (view == null) return;

        if (!ReferenceEquals(_highlightedSentence, view))
        {
            _highlightedWord?.SetHighlight(false);
            _highlightedWord = null;
            _highlightedSentence?.SetHighlight(false);
            _highlightedSentence = view;
            view.SetHighlight(true);
            ReadingDockText.Text = $"正在读第 {view.Index + 1} 句 · 共 {_article.Sentences.Count} 句";
            view.Block.BringIntoView();
        }

        int sentencePosition = Math.Clamp(position - span.Start, 0, Math.Max(0, view.Text.Length - 1));
        ChipWord? word = FindWordAt(view, sentencePosition);
        if (word != null && !ReferenceEquals(_highlightedWord, word))
        {
            _highlightedWord?.SetHighlight(false);
            _highlightedWord = word;
            word.SetHighlight(true);
        }
    }

    private static ChipWord? FindWordAt(SentenceView view, int position)
    {
        ChipWord? nearest = null;
        int nearestDistance = int.MaxValue;

        foreach (ChipWord word in view.Words)
        {
            if (position >= word.Start && position < word.End) return word;
            int distance = position < word.Start ? word.Start - position : position - word.End;
            if (distance < nearestDistance)
            {
                nearest = word;
                nearestDistance = distance;
            }
        }

        return nearest;
    }

    private void ClearReadingHighlights()
    {
        _highlightedWord?.SetHighlight(false);
        _highlightedWord = null;
        _highlightedSentence?.SetHighlight(false);
        _highlightedSentence = null;
    }

    // ------------------------------------------------------------ 正文

    private void RenderBody()
    {
        if (_articleReading) StopArticleSpeech(updateUi: false);
        _sentenceViews.Clear();
        BodyPanel.Children.Clear();
        LegendText.Visibility = _annotationsOn ? Visibility.Visible : Visibility.Collapsed;

        string body = string.IsNullOrWhiteSpace(_article.Body)
            ? string.Join("\n\n", _article.Sentences)
            : _article.Body;

        if (_annotationsOn)
        {
            for (int index = 0; index < _article.Sentences.Count; index++)
            {
                string sentence = _article.Sentences[index].Trim();
                if (sentence.Length == 0) continue;

                ParserResult? result = _parserResults.TryGetValue(sentence, out ParserResult? parsed)
                    ? parsed
                    : null;
                SentenceView view = result != null
                    ? BuildChipSentence(sentence, result, index, _displayMode)
                    : BuildPlainSentence(sentence, index);
                _sentenceViews[index] = view;
                BodyPanel.Children.Add(view.Block);
            }
            return;
        }

        int sentenceCursor = 0;
        foreach (string rawParagraph in body.Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
        {
            string paragraph = rawParagraph.Trim();
            if (paragraph.Length == 0) continue;

            if (_annotationsOn)
            {
                var paragraphPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 18) };
                bool chipsMatched = RenderParagraphChips(paragraphPanel, paragraph, ref sentenceCursor);
                if (!chipsMatched)
                {
                    paragraphPanel.Children.Clear();
                    var plain = CreateBodyTextBlock();
                    RenderPlainParagraph(plain, paragraph);
                    paragraphPanel.Children.Add(plain);
                }
                BodyPanel.Children.Add(paragraphPanel);
                continue;
            }

            var block = CreateBodyTextBlock();
            block.Margin = new Thickness(0, 0, 0, 18);
            bool matched = RenderParagraphPlain(block, paragraph, ref sentenceCursor);
            if (!matched)
            {
                block.Inlines.Clear();
                RenderPlainParagraph(block, paragraph);
            }
            BodyPanel.Children.Add(block);
        }
    }

    private TextBlock CreateBodyTextBlock() => new()
    {
        FontSize = 17.5,
        LineHeight = 30,
        TextWrapping = TextWrapping.Wrap,
        Foreground = (Brush)FindResource("InkBrush")
    };

    private bool RenderParagraphPlain(TextBlock block, string paragraph, ref int sentenceCursor)
    {
        int position = 0;
        bool matched = false;
        while (sentenceCursor < _article.Sentences.Count)
        {
            string sentence = _article.Sentences[sentenceCursor].Trim();
            if (sentence.Length == 0)
            {
                sentenceCursor++;
                continue;
            }

            int found = paragraph.IndexOf(sentence, position, StringComparison.OrdinalIgnoreCase);
            if (found < 0) break;

            if (found > position) AppendPlain(block, paragraph[position..found]);

            ParserResult? result = _parserResults.TryGetValue(sentence, out ParserResult? parsed)
                ? parsed
                : null;
            RenderSentence(block, sentence, result, false);
            position = found + sentence.Length;
            sentenceCursor++;
            matched = true;
        }

        if (matched && position < paragraph.Length) AppendPlain(block, paragraph[position..]);
        return matched;
    }

    private bool RenderParagraphChips(StackPanel panel, string paragraph, ref int sentenceCursor)
    {
        int position = 0;
        bool matched = false;
        while (sentenceCursor < _article.Sentences.Count)
        {
            string sentence = _article.Sentences[sentenceCursor].Trim();
            if (sentence.Length == 0)
            {
                sentenceCursor++;
                continue;
            }

            int found = paragraph.IndexOf(sentence, position, StringComparison.OrdinalIgnoreCase);
            if (found < 0) break;

            if (found > position)
            {
                var plain = CreateBodyTextBlock();
                RenderPlainParagraph(plain, paragraph[position..found]);
                panel.Children.Add(plain);
            }

            ParserResult? result = _parserResults.TryGetValue(sentence, out ParserResult? parsed)
                ? parsed
                : null;
            if (result != null)
            {
                panel.Children.Add(BuildChipSentence(sentence, result, sentenceCursor, _displayMode).Block);
            }
            else
            {
                var plain = CreateBodyTextBlock();
                RenderPlainParagraph(plain, sentence);
                panel.Children.Add(plain);
            }

            position = found + sentence.Length;
            sentenceCursor++;
            matched = true;
        }

        if (matched && position < paragraph.Length)
        {
            var plain = CreateBodyTextBlock();
            RenderPlainParagraph(plain, paragraph[position..]);
            panel.Children.Add(plain);
        }
        return matched;
    }

    // ------------------------------------------------------------ 参考图样式：逐词色块

    private sealed class ChipWord
    {
        public required string Text { get; set; }
        public required ParserToken Token { get; init; }
        public string Role { get; init; } = "";
        public string Pos { get; init; } = "";
        public bool ShowRole { get; init; }
        public string Prefix { get; init; } = "";
        public string Suffix { get; set; } = "";
        public int Start { get; set; }
        public int End { get; set; }
        public Border? Chip { get; set; }
        public TextBlock? ChipText { get; set; }
        public SolidColorBrush? BaseBackground { get; set; }
        public Brush? BaseForeground { get; set; }
        public double BaseChipOpacity { get; set; } = 1;

        public void SetHighlight(bool on)
        {
            if (Chip == null) return;
            Chip.Background = on ? ReadingHighlightBrush : BaseBackground;
            Chip.BorderBrush = on ? ReadingHighlightBorder : Brushes.Transparent;
            Chip.Opacity = on ? 1 : BaseChipOpacity;
            if (ChipText != null)
                ChipText.Foreground = on ? ReadingInkBrush : BaseForeground;
        }
    }

    private sealed class SentenceView
    {
        public required int Index { get; init; }
        public required string Text { get; init; }
        public required StackPanel Block { get; init; }
        public List<ChipWord> Words { get; init; } = new();

        public void SetHighlight(bool on) =>
            Block.Background = on ? ReadingSentenceTint : Brushes.Transparent;
    }

    private sealed class SpeechSentenceSpan
    {
        public required int SentenceIndex { get; init; }
        public required int Start { get; init; }
        public required int End { get; init; }
    }

    private SentenceView BuildChipSentence(string sentence, ParserResult parser, int index, int displayMode)
    {
        var block = new StackPanel { Margin = new Thickness(0, 0, 0, 16) };
        var view = new SentenceView
        {
            Index = index,
            Text = sentence,
            Block = block
        };

        var words = BuildChipWords(parser);
        if (words.Count == 0)
        {
            var plain = CreateBodyTextBlock();
            RenderPlainParagraph(plain, sentence);
            block.Children.Add(plain);
            return view;
        }

        AssignWordOffsets(sentence, words);
        view.Words.AddRange(words);

        var wrap = new WrapPanel();
        foreach (ChipWord word in words) wrap.Children.Add(BuildWordChip(word, displayMode));
        block.Children.Add(wrap);

        FrameworkElement? structure = BuildStructureRow(parser);
        if (structure != null) block.Children.Add(structure);
        return view;
    }

    private SentenceView BuildInlineSentence(string sentence, ParserResult parser, int index, bool coreOnly)
    {
        var block = new StackPanel { Margin = new Thickness(0, 0, 0, 16) };
        var text = CreateBodyTextBlock();
        RenderSentence(text, sentence, parser, annotate: true, coreOnly: coreOnly, dimUnmarked: coreOnly);
        block.Children.Add(text);

        FrameworkElement? structure = BuildStructureRow(parser, coreOnly);
        if (structure != null) block.Children.Add(structure);

        return new SentenceView
        {
            Index = index,
            Text = sentence,
            Block = block
        };
    }

    private SentenceView BuildPlainSentence(string sentence, int index)
    {
        var block = new StackPanel { Margin = new Thickness(0, 0, 0, 16) };
        var plain = CreateBodyTextBlock();
        RenderPlainParagraph(plain, sentence);
        block.Children.Add(plain);
        return new SentenceView
        {
            Index = index,
            Text = sentence,
            Block = block
        };
    }

    private static void AssignWordOffsets(string sentence, List<ChipWord> words)
    {
        int cursor = 0;
        foreach (ChipWord word in words)
        {
            int found = sentence.IndexOf(word.Text, cursor, StringComparison.OrdinalIgnoreCase);
            if (found < 0) found = cursor;
            word.Start = found;
            word.End = found + word.Text.Length;
            cursor = Math.Max(cursor, word.End);
        }
    }

    private List<ChipWord> BuildChipWords(ParserResult parser)
    {
        (Dictionary<int, string> rolesByToken, Dictionary<int, string> starts) = BuildChipRoles(parser);
        var words = new List<ChipWord>();
        string pendingPrefix = "";

        foreach (ParserToken token in parser.Tokens)
        {
            string raw = token.Text;
            if (string.IsNullOrWhiteSpace(raw)) continue;

            // spaCy 会把 Voyager's / don't 的缩略部分单列成 token；
            // 这类尾巴并回前一个词，别出现「Voyager + 's」两个色块。
            if (words.Count > 0 && IsClitic(raw))
            {
                words[^1].Text += raw;
                continue;
            }

            string text = raw.Trim(TrimChars);
            if (text.Length == 0 || !text.Any(char.IsLetterOrDigit))
            {
                if (IsOpeningPunctuation(raw)) pendingPrefix += raw;
                else if (words.Count > 0) words[^1].Suffix += raw;
                continue;
            }

            int coreIndex = raw.IndexOf(text, StringComparison.Ordinal);
            string prefix = coreIndex > 0 ? raw[..coreIndex] : "";
            string suffix = raw[(coreIndex + text.Length)..];

            string role = rolesByToken.TryGetValue(token.I, out string? mappedRole) ? mappedRole : "";
            string pos = token.PosCn;
            if (pos.Length == 0) pos = SentenceBubbles.PosCn(token.Pos);

            words.Add(new ChipWord
            {
                Text = text,
                Token = token,
                Role = role,
                Pos = pos,
                ShowRole = role.Length > 0 && starts.TryGetValue(token.I, out string? startRole)
                           && string.Equals(role, startRole, StringComparison.Ordinal),
                Prefix = pendingPrefix + prefix,
                Suffix = suffix
            });
            pendingPrefix = "";
        }

        if (pendingPrefix.Length > 0 && words.Count > 0) words[^1].Suffix += pendingPrefix;
        return words;
    }

    private static bool IsOpeningPunctuation(string text)
    {
        string trimmed = text.Trim();
        return trimmed.Length > 0 && "([{“‘".Contains(trimmed[0]);
    }

    private static bool IsClitic(string raw)
    {
        if (raw.StartsWith("n't", StringComparison.OrdinalIgnoreCase)) return true;
        if (raw.Length < 2) return false;
        if (raw[0] is not ('\'' or '’')) return false;
        string tail = raw[1..].ToLowerInvariant();
        return tail is "s" or "re" or "ve" or "ll" or "d" or "m";
    }

    /// <summary>把短语里的每个词都挂上角色，但只在短语首词显示「主语·限定词」这类完整标签。</summary>
    private static (Dictionary<int, string> Roles, Dictionary<int, string> Starts) BuildChipRoles(ParserResult parser)
    {
        var roles = new Dictionary<int, string>();
        var starts = new Dictionary<int, string>();

        foreach (ParserToken token in parser.Tokens)
        {
            string? role = ParserMainRole(token, parser);
            if (role is "主语" or "宾语" or "表语" or "状语")
            {
                List<ParserToken> phrase = ParserPhrase(token, parser);
                foreach (ParserToken part in phrase) roles[part.I] = role;
                int first = phrase.Min(p => p.I);
                starts[first] = role;
            }
        }

        foreach (ParserToken token in parser.Tokens)
        {
            string? role = ParserMainRole(token, parser);
            if (role is not ("谓语" or "补语")) continue;
            roles[token.I] = role;
        }

        // 谓语和补语只在连续块的首词显示角色，避免每个助动词/介词都重复
        string previous = "";
        foreach (ParserToken token in parser.Tokens)
        {
            string role = roles.TryGetValue(token.I, out string? mapped) ? mapped : "";
            if (role is "谓语" or "补语")
            {
                if (!string.Equals(role, previous, StringComparison.Ordinal)) starts[token.I] = role;
            }
            previous = role;
        }

        return (roles, starts);
    }

    private FrameworkElement BuildWordChip(ChipWord word, int displayMode)
    {
        bool isCore = IsCoreRole(word.Role);
        SolidColorBrush roleBrush = word.Role.Length > 0 ? InlineBrush(word.Role) : Freeze("#5F5A50");
        SolidColorBrush mainBrush = word.Role.Length > 0 ? roleBrush : (SolidColorBrush)FindResource("InkBrush");
        SolidColorBrush chipBg = Tint(roleBrush, word.Role.Length > 0 ? (byte)30 : (byte)14);

        string label = word.ShowRole && word.Pos.Length > 0
            ? $"{word.Role}·{word.Pos}"
            : word.Pos;
        if (label.Length == 0) label = word.Role;

        var content = new StackPanel();

        if (label.Length > 0)
        {
            content.Children.Add(BuildDetailLine(
                label,
                10.5,
                FontWeights.Bold,
                word.Role.Length > 0 ? roleBrush : (Brush)FindResource("MutedBrush"),
                minHeight: 14,
                margin: new Thickness(0, 0, 0, 2)));
        }

        var chipText = new TextBlock
        {
            Text = word.Text,
            FontSize = 17.5,
            FontWeight = FontWeights.Bold,
            Foreground = mainBrush,
            TextAlignment = TextAlignment.Center
        };

        var chip = new Border
        {
            Background = chipBg,
            BorderBrush = Brushes.Transparent,
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(9, 3, 9, 3),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = chipText
        };
        word.Chip = chip;
        word.ChipText = chipText;
        word.BaseBackground = chipBg;
        word.BaseForeground = mainBrush;
        word.BaseChipOpacity = 1.0;

        var wordLine = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom
        };
        if (word.Prefix.Length > 0)
        {
            wordLine.Children.Add(new TextBlock
            {
                Text = word.Prefix,
                FontSize = 17.5,
                FontWeight = FontWeights.Bold,
                Foreground = (Brush)FindResource("MutedBrush"),
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 2, 0)
            });
        }
        wordLine.Children.Add(chip);
        if (word.Suffix.Length > 0)
        {
            wordLine.Children.Add(new TextBlock
            {
                Text = word.Suffix,
                FontSize = 17.5,
                Foreground = (Brush)FindResource("MutedBrush"),
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(2, 0, 0, 0)
            });
        }
        content.Children.Add(wordLine);

        string gloss = GlossFor(word.Token);
        content.Children.Add(BuildDetailLine(
            gloss.Length > 0 ? gloss : " ",
            11.5,
            FontWeights.Normal,
            (Brush)FindResource("MutedBrush"),
            minHeight: 16,
            margin: new Thickness(0, 2, 0, 0)));

        var card = new Grid
        {
            Margin = new Thickness(0, 0, 8, 10),
            Cursor = Cursors.Hand,
            ToolTip = "点一下朗读这个词，并查看单词卡"
        };
        card.Children.Add(content);

        // 三档共用一张完整卡：词性小字、英文词块、中文释义同进同出。
        // 完整显示所有卡；标准和骨干都只保留主干卡，其余整张盖住，骨干盖得更厚。
        // 不做“英文清楚、词性和释义单独被遮”的半张卡。
        bool covered = displayMode != 2 && !isCore;
        if (covered)
        {
            content.Opacity = displayMode == 1 ? 0.55 : 0.18;
            content.Effect = new BlurEffect
            {
                Radius = displayMode == 1 ? 3.0 : 6.0,
                KernelType = KernelType.Gaussian
            };
            card.Children.Add(new Border
            {
                Background = FrostCover(displayMode == 1 ? (byte)185 : (byte)236),
                CornerRadius = new CornerRadius(9),
                IsHitTestVisible = false
            });
        }

        card.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            SpeakWordOnly(word.Text);
            ShowWordCard(word.Text, word.Token, chip);
        };
        return card;
    }

    /// <summary>词卡内部的一行小字：显示时和完整档完全一致，不再单独做模糊。</summary>
    private TextBlock BuildDetailLine(string text, double fontSize, FontWeight weight, Brush foreground,
        double minHeight, Thickness margin) => new()
    {
        Text = text,
        FontSize = fontSize,
        FontWeight = weight,
        Foreground = foreground,
        TextAlignment = TextAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center,
        MinHeight = minHeight,
        TextWrapping = TextWrapping.NoWrap,
        Margin = margin
    };

    private SolidColorBrush FrostCover(byte alpha)
    {
        Color baseColor = (FindResource("CardBrush") as SolidColorBrush)?.Color
                          ?? Color.FromRgb(255, 253, 248);
        var brush = new SolidColorBrush(Color.FromArgb(alpha, baseColor.R, baseColor.G, baseColor.B));
        brush.Freeze();
        return brush;
    }

    private string GlossFor(ParserToken token)
    {
        string word = token.Text.Trim(TrimChars);
        if (word.Length == 0) return "";
        string lowerWord = word.ToLowerInvariant();
        if (lowerWord == "the") return "这/该";
        if (lowerWord is "a" or "an") return "一个";

        WordLookupResult lookup = SyntaxAnalyzer.LookupWord(word);
        WordExtra? extra = WordExtras.Get(lookup.Lemma.Length > 0 ? lookup.Lemma : word);
        string meaning = lookup.Meaning;
        if (string.IsNullOrWhiteSpace(meaning) && extra is { Trans.Count: > 0 })
            meaning = extra.Trans[0].Cn;
        if (string.IsNullOrWhiteSpace(meaning))
            meaning = SentenceBubbles.GlossOf(word.ToLowerInvariant());
        if (string.IsNullOrWhiteSpace(meaning) && lookup.Lemma.Length > 0)
            meaning = SentenceBubbles.GlossOf(lookup.Lemma.ToLowerInvariant());
        if (string.IsNullOrWhiteSpace(meaning)) return "";

        int cut = meaning.IndexOfAny(new[] { '；', ';', '，', ',', '、', '\n' });
        return (cut > 0 ? meaning[..cut] : meaning).Trim();
    }

    private static string BuildPattern(ParserResult parser, List<string> roles)
    {
        string raw = parser.Structure ?? "";
        if (raw.Contains("主系表", StringComparison.Ordinal)) return "主系表";
        if (raw.Contains("主谓", StringComparison.Ordinal) && raw.Contains("宾", StringComparison.Ordinal))
            return "主谓宾";
        if (raw.Contains("主谓", StringComparison.Ordinal) && raw.Contains("补", StringComparison.Ordinal))
            return "主谓补";
        if (raw.Contains("主谓", StringComparison.Ordinal)) return "主谓";

        if (roles.Contains("主语") && roles.Contains("谓语") && roles.Contains("宾语")) return "主谓宾";
        if (roles.Contains("主语") && roles.Contains("表语")) return "主系表";
        if (roles.Contains("主语") && roles.Contains("谓语") && roles.Contains("补语")) return "主谓补";
        if (roles.Contains("主语") && roles.Contains("谓语")) return "主谓";
        return raw.Length > 0 ? raw : string.Join(" + ", roles);
    }

    private FrameworkElement? BuildStructureRow(ParserResult parser, bool coreOnly = false)
    {
        List<string> roles = parser.Tokens
            .Select(t => ParserMainRole(t, parser))
            .Where(r => r is not null and not "定语")
            .Select(r => r!)
            .Distinct()
            .ToList();
        if (coreOnly) roles = roles.Where(IsCoreRole).ToList();
        if (roles.Count == 0) return null;

        string[] roleOrder = { "主语", "谓语", "宾语", "补语", "表语", "状语" };
        roles = roles.OrderBy(r =>
        {
            int index = Array.IndexOf(roleOrder, r);
            return index >= 0 ? index : roleOrder.Length;
        }).ToList();

        string pattern = BuildPattern(parser, roles);

        var strip = new WrapPanel();
        strip.Children.Add(new Border
        {
            Background = (Brush)FindResource("InkBrush"),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 3, 10, 3),
            Margin = new Thickness(0, 0, 8, 6),
            Child = new TextBlock
            {
                Text = pattern,
                Foreground = Brushes.White,
                FontSize = 13,
                FontWeight = FontWeights.Bold
            }
        });

        foreach (string role in roles)
        {
            SolidColorBrush brush = InlineBrush(role);
            var pill = new Border
            {
                BorderBrush = brush,
                BorderThickness = new Thickness(1),
                Background = Tint(brush, 18),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(9, 2, 9, 2),
                Margin = new Thickness(0, 0, 8, 6),
                Child = new TextBlock
                {
                    Text = role,
                    Foreground = brush,
                    FontSize = 12,
                    FontWeight = FontWeights.Bold
                }
            };
            strip.Children.Add(pill);
        }

        string explain = pattern switch
        {
            "主谓宾" => "主语 + 及物动词 + 宾语，动作有明确的接受者。",
            "主系表" => "主语 + 系动词 + 表语，说明主语的身份或状态。",
            "主谓补" => "主语 + 谓语 + 补语，补足动作的结果或状态。",
            "主谓" => "主语 + 谓语，动作本身已经完整。",
            _ => coreOnly
                ? "先抓住主干，修饰和状语可以最后再补。"
                : "先看主干，再点词补细节。"
        };

        var stack = new StackPanel { Margin = new Thickness(0, 2, 0, 0) };
        stack.Children.Add(strip);
        stack.Children.Add(new TextBlock
        {
            Text = explain,
            FontSize = 12,
            Foreground = (Brush)FindResource("MutedBrush"),
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 20,
            Margin = new Thickness(2, 0, 0, 0)
        });
        return stack;
    }

    private static SolidColorBrush Tint(SolidColorBrush brush, byte alpha)
    {
        Color c = brush.Color;
        var tint = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));
        tint.Freeze();
        return tint;
    }

    private static void AppendPlain(TextBlock block, string text)
    {
        if (text.Length > 0) block.Inlines.Add(new Run(text));
    }

    /// <summary>正文里没对上句子的残余段落：保持纯文本，但单词仍可点开词卡。</summary>
    private void RenderPlainParagraph(TextBlock block, string paragraph)
    {
        foreach (string piece in Regex.Split(paragraph, @"(\s+)"))
        {
            if (piece.Length == 0) continue;
            var run = new Run(piece);
            string core = piece.Trim(TrimChars);
            if (core.Any(char.IsLetterOrDigit))
            {
                string word = core;
                run.Cursor = Cursors.Hand;
                run.MouseLeftButtonDown += (_, e) =>
                {
                    e.Handled = true;
                    SpeakWordOnly(word);
                    ShowWordCard(word, null);
                };
            }
            block.Inlines.Add(run);
        }
    }

    /// <summary>一句话按原空格切分，尽量把每个屏幕单词对回 spaCy token；对不上就素着。</summary>
    private void RenderSentence(TextBlock block, string sentence, ParserResult? parser, bool annotate, bool coreOnly = false, bool dimUnmarked = false)
    {
        Dictionary<int, InlineAnnotation> annotations = annotate && parser != null
            ? BuildAnnotations(parser, coreOnly)
            : new Dictionary<int, InlineAnnotation>();

        int cursor = 0;
        foreach (string piece in Regex.Split(sentence, @"(\s+)"))
        {
            if (piece.Length == 0) continue;
            if (string.IsNullOrWhiteSpace(piece))
            {
                block.Inlines.Add(new Run(piece));
                continue;
            }

            string core = piece.Trim(TrimChars);
            string low = core.ToLowerInvariant();
            ParserToken? token = null;
            if (low.Length > 0 && parser != null && cursor < parser.Tokens.Count)
            {
                for (int probe = cursor; probe < parser.Tokens.Count && probe <= cursor + 2; probe++)
                {
                    if (!TokenMatches(low, parser.Tokens[probe].Text.ToLowerInvariant())) continue;
                    token = parser.Tokens[probe];
                    cursor = SkipContraction(low, parser.Tokens, probe + 1);
                    break;
                }
                if (token == null) cursor++;
            }

            var run = new Run(piece);
            if (core.Any(char.IsLetterOrDigit))
            {
                run.Cursor = Cursors.Hand;
                ParserToken capturedToken = token!;
                string word = core;
                run.MouseLeftButtonDown += (_, e) =>
                {
                    e.Handled = true;
                    ShowWordCard(word, capturedToken);
                };
            }

            InlineAnnotation? annotation = null;
            if (token != null && annotations.TryGetValue(token.I, out InlineAnnotation? found))
            {
                annotation = found;
                // 文字保持墨色，只给成分加彩色下划线；否则整段会变成彩虹，反而难读。
                run.TextDecorations = BuildUnderline(annotation.Brush);
            }

            if (annotation != null)
            {
                run.Foreground = ReadingInkBrush;
                if (dimUnmarked) run.FontWeight = FontWeights.Bold;
            }
            else if (dimUnmarked)
            {
                run.Foreground = FadedReadingInkBrush;
            }

            block.Inlines.Add(run);

            if (annotation is { LabelAfter: true, Label.Length: > 0 })
            {
                block.Inlines.Add(new Run(" " + annotation.Label)
                {
                    FontSize = 9.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = annotation.Brush,
                    BaselineAlignment = BaselineAlignment.Superscript
                });
            }
        }
    }

    // ------------------------------------------------------------ 成分到 inline 的映射

    private sealed class InlineAnnotation
    {
        public required Brush Brush { get; init; }
        public required string Label { get; init; }
        public required string Role { get; init; }
        public bool LabelAfter { get; set; }
    }

    private Dictionary<int, InlineAnnotation> BuildAnnotations(ParserResult result, bool coreOnly = false)
    {
        var map = new Dictionary<int, InlineAnnotation>();
        var used = new HashSet<int>();
        var groups = new List<(string Role, string Label, List<ParserToken> Tokens)>();

        // 主语、宾语、表语、介词/从句状语：先按完整短语分组
        foreach (ParserToken token in result.Tokens)
        {
            string? role = ParserMainRole(token, result);
            if (role is not ("主语" or "宾语" or "表语" or "状语")) continue;
            if (role == "状语" && token.Dep is not ("prep" or "advcl")) continue;

            List<ParserToken> phrase = ParserPhrase(token, result);
            groups.Add((role, RoleLabel(role), phrase));
        }

        AddRoleGroup(groups, result, "谓语", "谓");
        AddRoleGroup(groups, result, "补语", "补");
        AddRoleGroup(groups, result, "状语", "状");

        foreach ((string role, string label, List<ParserToken> tokens) in groups)
        {
            if (coreOnly && !IsCoreRole(role)) continue;
            List<ParserToken> ordered = tokens.OrderBy(t => t.I).ToList();
            ParserToken? last = null;
            foreach (ParserToken token in ordered)
            {
                if (!used.Add(token.I)) continue;
                map[token.I] = new InlineAnnotation
                {
                    Brush = InlineBrush(role),
                    Label = label,
                    Role = role
                };
                last = token;
            }

            if (last != null && map.TryGetValue(last.I, out InlineAnnotation? annotation))
                annotation.LabelAfter = true;
        }

        return map;
    }

    private static void AddRoleGroup(List<(string Role, string Label, List<ParserToken> Tokens)> groups,
        ParserResult result, string role, string label)
    {
        var tokens = result.Tokens
            .Where(t => ParserMainRole(t, result) == role)
            .ToList();
        if (tokens.Count > 0) groups.Add((role, label, tokens));
    }

    private static bool IsCoreRole(string role) =>
        role is "主语" or "谓语" or "宾语" or "表语" or "补语";

    private static string RoleLabel(string role) => role switch
    {
        "主语" => "主",
        "谓语" => "谓",
        "宾语" => "宾",
        "补语" => "补",
        "表语" => "表",
        "状语" => "状",
        "定语" => "定",
        _ => ""
    };

    private static SolidColorBrush InlineBrush(string role) =>
        InlineBrushes.TryGetValue(role, out SolidColorBrush? brush) ? brush : Freeze("#6F6A60");

    private static TextDecorationCollection BuildUnderline(Brush brush)
    {
        var pen = new Pen(brush, 1.7);
        pen.Freeze();
        var decoration = new TextDecoration(TextDecorationLocation.Underline, pen,
            0, TextDecorationUnit.Pixel, TextDecorationUnit.Pixel);
        decoration.Freeze();
        var collection = new TextDecorationCollection { decoration };
        collection.Freeze();
        return collection;
    }

    private static SolidColorBrush Freeze(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)!);
        brush.Freeze();
        return brush;
    }

    /// <summary>把 spaCy 的细粒度依存关系收敛成中文主干成分。</summary>
    private static string? ParserMainRole(ParserToken token, ParserResult result)
    {
        if (token.Dep is "nsubj" or "nsubjpass" or "csubj" or "csubjpass") return "主语";
        if (token.Dep == "ROOT") return "谓语";
        if (token.Dep is "aux" or "auxpass")
        {
            ParserToken? head = result.Tokens.FirstOrDefault(t => t.I == token.Head);
            return head is { Role: "补语" } ? "补语" : "谓语";
        }
        if (token.Dep is "dobj" or "obj" or "iobj" or "dative") return "宾语";
        if (token.Dep is "acomp" or "attr") return "表语";
        if (token.Dep is "xcomp") return "补语";
        if (token.Dep is "advmod" or "advcl")
        {
            ParserToken? head = result.Tokens.FirstOrDefault(t => t.I == token.Head);
            return head?.Dep is "ROOT" or "xcomp" or "advcl" or "ccomp" ? "状语" : null;
        }
        if (token.Dep == "prep")
        {
            ParserToken? head = result.Tokens.FirstOrDefault(t => t.I == token.Head);
            return head?.Dep is "ROOT" or "xcomp" or "advcl" or "ccomp" ? "状语" : null;
        }
        if (token.Dep is "amod" or "compound" or "nummod" or "det") return "定语";
        return null;
    }

    /// <summary>把主语/宾语的中心词和它的限定词、形容词、复合词拼成一个完整短语。</summary>
    private static List<ParserToken> ParserPhrase(ParserToken head, ParserResult result)
    {
        var ids = new HashSet<int> { head.I };
        bool changed = true;
        while (changed)
        {
            changed = false;
            foreach (ParserToken token in result.Tokens)
            {
                if (ids.Contains(token.I) || !ids.Contains(token.Head)) continue;
                if (token.Dep is "det" or "compound" or "amod" or "nummod" or "poss" or "flat" or "conj"
                    or "pobj" or "prep" or "advmod" or "prt" or "cc" or "aux" or "mark" or "appos" or "expl" or "neg")
                {
                    ids.Add(token.I);
                    changed = true;
                }
            }
        }

        return result.Tokens.Where(t => ids.Contains(t.I)).OrderBy(t => t.I).ToList();
    }

    // ------------------------------------------------------------ 单词卡

    private void ShowWordCard(string rawWord, ParserToken? token, FrameworkElement? anchor = null)
    {
        string word = rawWord.Trim(TrimChars);
        if (word.Length == 0) return;

        WordLookupResult lookup = SyntaxAnalyzer.LookupWord(word);
        WordExtra? extra = WordExtras.Get(lookup.Lemma.Length > 0 ? lookup.Lemma : word);
        string lower = word.ToLowerInvariant();

        var posParts = lookup.Pos
            .Select(SentenceBubbles.PosCn)
            .Where(s => s.Length > 0)
            .Distinct()
            .ToList();
        if (posParts.Count == 0 && extra is { Trans.Count: > 0 })
            posParts.Add(extra.Trans[0].Pos);

        // 变形词优先查它自己的读音；lookup.Phonetic 有时是原形的读音（seas 会读成 sea）。
        string phonetic = "";
        if (!string.IsNullOrWhiteSpace(lookup.Phonetic)
            && (lookup.Lemma.Length == 0 || string.Equals(lookup.Lemma, word, StringComparison.OrdinalIgnoreCase)))
            phonetic = lookup.Phonetic;
        if (string.IsNullOrWhiteSpace(phonetic)) phonetic = Lexicon.GetPhonetic(word);
        if (string.IsNullOrWhiteSpace(phonetic)) phonetic = IpaStore.Get(word);
        if (string.IsNullOrWhiteSpace(phonetic)) phonetic = lookup.Phonetic;
        if (string.IsNullOrWhiteSpace(phonetic)) phonetic = Lexicon.GetPhonetic(lookup.Lemma);
        if (string.IsNullOrWhiteSpace(phonetic)) phonetic = IpaStore.Get(lookup.Lemma);
        if (string.IsNullOrWhiteSpace(phonetic))
        {
            foreach (string lemma in WordForms.Lemmas(word))
            {
                phonetic = Lexicon.GetPhonetic(lemma);
                if (string.IsNullOrWhiteSpace(phonetic)) phonetic = IpaStore.Get(lemma);
                if (!string.IsNullOrWhiteSpace(phonetic)) break;
            }
        }
        if (string.IsNullOrWhiteSpace(phonetic)) phonetic = "音标暂无";

        string meaning = lookup.Meaning;
        if (string.IsNullOrWhiteSpace(meaning) && extra is { Trans.Count: > 0 })
            meaning = extra.Trans[0].Cn;
        if (string.IsNullOrWhiteSpace(meaning)) meaning = SentenceBubbles.GlossOf(lower);
        if (string.IsNullOrWhiteSpace(meaning)) meaning = "本地词典暂未收录这个词的释义";

        string source = lookup.Found ? lookup.Source : "本地词典未收录";

        string forms = BuildWordForms(word, lookup.Lemma, lookup.Pos);

        WordCardWord.Text = word;
        WordCardPhonetic.Text = phonetic;
        WordCardPos.Text = posParts.Count > 0 ? string.Join(" / ", posParts) : "词性暂无";
        WordCardForms.Text = forms;
        WordCardForms.Visibility = forms.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        WordCardMeaning.Text = meaning;
        WordCardRole.Text = token != null && token.Role.Length > 0
            ? $"在句中：{token.Role}"
            : "";
        WordCardSource.Text = $"来源：{source}";
        WordCardOverlay.Visibility = Visibility.Visible;
        WordCardOverlay.UpdateLayout();
        if (anchor != null) PositionWordCard(anchor);
        else SetWordCardFallbackPosition();
    }

    /// <summary>词卡像 tooltip 一样贴着被点的词：优先右侧，放不下换左侧，纵向自动躲开屏幕边缘。</summary>
    private void PositionWordCard(FrameworkElement anchor)
    {
        if (!anchor.IsDescendantOf(RootGrid)) return;
        Point point;
        try
        {
            point = anchor.TransformToAncestor(RootGrid).Transform(new Point(0, 0));
        }
        catch (InvalidOperationException)
        {
            SetWordCardFallbackPosition();
            return;
        }

        double cardWidth = WordCardOverlay.ActualWidth > 0
            ? WordCardOverlay.ActualWidth
            : WordCardOverlay.DesiredSize.Width;
        double cardHeight = WordCardOverlay.ActualHeight > 0
            ? WordCardOverlay.ActualHeight
            : WordCardOverlay.DesiredSize.Height;
        double rootWidth = RootGrid.ActualWidth;
        double rootHeight = RootGrid.ActualHeight;
        const double gap = 10;
        const double edge = 10;

        double anchorWidth = Math.Max(1, anchor.ActualWidth);
        double x = point.X + anchorWidth + gap;
        if (x + cardWidth > rootWidth - edge) x = point.X - cardWidth - gap;
        if (x < edge) x = edge;
        if (x + cardWidth > rootWidth - edge) x = Math.Max(edge, rootWidth - cardWidth - edge);

        double y = point.Y - 4;
        if (y + cardHeight > rootHeight - edge) y = rootHeight - cardHeight - edge;
        if (y < edge) y = edge;

        WordCardOverlay.HorizontalAlignment = HorizontalAlignment.Left;
        WordCardOverlay.VerticalAlignment = VerticalAlignment.Top;
        WordCardOverlay.Margin = new Thickness(x, y, 0, 0);
    }

    private void SetWordCardFallbackPosition()
    {
        WordCardOverlay.HorizontalAlignment = HorizontalAlignment.Right;
        WordCardOverlay.VerticalAlignment = VerticalAlignment.Bottom;
        WordCardOverlay.Margin = new Thickness(0, 0, 24, 24);
    }

    /// <summary>
    /// 词卡里的“原形 / 变形”提示：不规则动词优先反查，规则变形再看词典还原出的 lemma。
    /// 只展示真实存在的形态，不硬造 seaed / seaing 这种不存在的词。
    /// </summary>
    private static string BuildWordForms(string rawWord, string lemma, IReadOnlyList<string> pos)
    {
        string word = rawWord.Trim(TrimChars).ToLowerInvariant();
        if (word.Length == 0) return "";

        string baseWord = "";
        string formType = "";

        foreach ((string candidate, WordForms.Inflection[] forms) in WordForms.Irregular)
        {
            WordForms.Inflection? match = null;
            foreach (WordForms.Inflection form in forms)
            {
                if (!string.Equals(form.Form, word, StringComparison.OrdinalIgnoreCase)) continue;
                match = form;
                break;
            }
            if (match == null) continue;
            baseWord = candidate;
            formType = match.Value.Type;
            break;
        }

        if (baseWord.Length == 0
            && lemma.Length > 0
            && !string.Equals(lemma, word, StringComparison.OrdinalIgnoreCase))
        {
            baseWord = lemma.ToLowerInvariant();
        }

        if (baseWord.Length == 0 || string.Equals(baseWord, word, StringComparison.OrdinalIgnoreCase))
            return "";

        string kind = FormKind(word, formType, pos);
        var parts = new List<string> { $"原形：{baseWord}" };

        if (WordForms.Irregular.TryGetValue(baseWord, out WordForms.Inflection[]? group))
        {
            var forms = new List<string> { baseWord };
            forms.AddRange(group.Select(f => f.Form));
            parts.Add($"变形：{string.Join(" / ", forms.Distinct(StringComparer.OrdinalIgnoreCase))}");
        }
        else if (kind.Length > 0)
        {
            parts.Add($"{kind}：{word}");
        }
        else
        {
            parts.Add($"词形：{word}");
        }

        return string.Join("  ·  ", parts);
    }

    private static string FormKind(string word, string irregularType, IReadOnlyList<string> pos)
    {
        bool noun = pos.Any(p => string.Equals(p, "N", StringComparison.OrdinalIgnoreCase));
        bool verb = pos.Any(p => string.Equals(p, "V", StringComparison.OrdinalIgnoreCase)
                               || string.Equals(p, "AUX", StringComparison.OrdinalIgnoreCase));

        if (irregularType == "s")
        {
            if (noun && !verb) return "复数";
            if (verb && !noun) return "第三人称单数";
            return "复数/第三人称单数";
        }
        if (irregularType == "ed") return "过去式/过去分词";
        if (irregularType == "ing") return "现在分词/动名词";

        if (word.EndsWith("ies", StringComparison.Ordinal))
        {
            if (noun && !verb) return "复数";
            if (verb && !noun) return "第三人称单数";
            return "复数/第三人称单数";
        }
        if (word.EndsWith("es", StringComparison.Ordinal)
            || word.EndsWith("s", StringComparison.Ordinal))
        {
            if (noun && !verb) return "复数";
            if (verb && !noun) return "第三人称单数";
            return "复数/第三人称单数";
        }
        if (word.EndsWith("ed", StringComparison.Ordinal)) return "过去式/过去分词";
        if (word.EndsWith("ing", StringComparison.Ordinal)) return "现在分词/动名词";
        return "";
    }


    private void CloseWordCard_Click(object sender, RoutedEventArgs e)
    {
        WordCardOverlay.Visibility = Visibility.Collapsed;
    }

    private void SpeakWordOnly(string rawWord)
    {
        string word = rawWord.Trim(TrimChars);
        if (word.Length == 0) return;
        StopArticleSpeech();
        SpeechService.TrySpeak(word);
    }

    private void WordSpeak_Click(object sender, RoutedEventArgs e)
    {
        if (WordCardWord.Text.Length > 0)
            SpeakWordOnly(WordCardWord.Text);
    }

    // ------------------------------------------------------------ 操作

    private void RefreshSaveState()
    {
        bool saved = DataStore.IsNewsSaved(_article);
        SaveButton.Content = saved ? "已保存到课程" : "保存到课程";
        SaveButton.IsEnabled = !saved;
        SaveButton.ToolTip = saved
            ? "这篇已经在「我的课程」里；刷新今日新闻不会删除它。"
            : "保存后这篇会归档到「我的课程」；不保存就只在今天的缓存里。";
        SaveHint.Text = saved ? "已归档到「我的课程」。" : "";
        SaveHint.Visibility = saved ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Practice_Click(object sender, RoutedEventArgs e) => _shell.StartNewsArticle(_article);

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        bool saved = DataStore.SaveNewsArticle(_article);
        RefreshSaveState();
        SaveHint.Text = saved
            ? "已归档到「我的课程」。"
            : "这篇已经在「我的课程」里了。";
        SaveHint.Visibility = Visibility.Visible;
    }

    private void OpenOriginal_Click(object sender, RoutedEventArgs e)
    {
        if (!Uri.TryCreate(_article.SourceUrl, UriKind.Absolute, out Uri? uri)) return;
        if (uri.Scheme is not ("http" or "https")) return;
        try
        {
            Process.Start(new ProcessStartInfo(uri.ToString()) { UseShellExecute = true });
        }
        catch { /* 浏览器打不开也不影响阅读 */ }
    }

    private void Back_Click(object sender, RoutedEventArgs e) => _shell.NavigateTo("courses");

    // ------------------------------------------------------------ 对齐小工具

    private static bool TokenMatches(string low, string tok)
    {
        if (low.Length == 0 || tok.Length == 0) return false;
        return low == tok
               || low.Contains(tok, StringComparison.Ordinal)
               || tok.Contains(low, StringComparison.Ordinal);
    }

    private static int SkipContraction(string low, List<ParserToken> tokens, int cursor)
    {
        if (!low.Contains('\'')) return cursor;

        for (int k = 0; k < 2 && cursor < tokens.Count; k++)
        {
            ParserToken next = tokens[cursor];
            bool tail = next.Text.StartsWith("'", StringComparison.Ordinal)
                        || (next.Text.ToLowerInvariant() == "not" && low.Contains("n't", StringComparison.Ordinal));
            if (!tail) break;
            cursor++;
        }
        return cursor;
    }
}
