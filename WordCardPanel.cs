using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SentenceGym.Controls;
using SentenceGym.Services;

namespace SentenceGym;

/// <summary>
/// 全站共用的词卡。新闻页有自己的贴词卡；其他页面统一走这张，
/// 保证同一个词在任何地方点开，读音、词性和释义口径都一致。
/// </summary>
public partial class MainWindow
{
    private static readonly char[] WordCardTrimChars =
    {
        ' ', '.', ',', '!', '?', ';', ':', '"', '\'', '(', ')', '…', '—', '。', '，', '！', '？'
    };

    public void ShowWordCard(string rawWord, SyntaxToken? token = null, FrameworkElement? anchor = null)
    {
        string word = (rawWord ?? "").Trim(WordCardTrimChars);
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
        string forms = BuildWordCardForms(word, lookup.Lemma, lookup.Pos);
        if (forms.Length == 0)
        {
            var baseForms = WordFormHelper.Collect(word, string.Join("/", posParts));
            if (baseForms.Count > 0)
                forms = "词形：" + string.Join("  ·  ",
                    baseForms.Select(item => $"{item.Label} {item.Form}"));
        }

        GlobalWordCardWord.Text = word;
        GlobalWordCardPhonetic.Text = phonetic;
        GlobalWordCardPos.Text = posParts.Count > 0 ? string.Join(" / ", posParts) : "词性暂无";
        GlobalWordCardForms.Text = forms;
        GlobalWordCardForms.Visibility = forms.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        GlobalWordCardMeaning.Text = meaning;
        GlobalWordCardRole.Text = token != null && token.Role.Length > 0 ? $"在句中：{token.Role}" : "";
        GlobalWordCardSource.Text = $"来源：{source}";
        GlobalWordVolumeButton.Content = $"音量 · {SpeechService.VolumeLabel}";
        GlobalWordRateButton.Content = $"速度 · {SpeechService.RateLabel}";

        GlobalWordCard.Visibility = Visibility.Visible;
        GlobalWordCard.UpdateLayout();

        if (anchor != null) PositionWordCard(anchor);
        else PositionWordCardFallback();

        // 点词就出声，和新闻页保持一致；不想听可以直接关掉系统音量或点卡片里的再读一遍。
        SpeechService.TrySpeak(word);
    }

    private void PositionWordCard(FrameworkElement anchor)
    {
        if (!anchor.IsDescendantOf(ShellGrid))
        {
            PositionWordCardFallback();
            return;
        }

        Point point;
        try
        {
            point = anchor.TransformToAncestor(ShellGrid).Transform(new Point(0, 0));
        }
        catch (InvalidOperationException)
        {
            PositionWordCardFallback();
            return;
        }

        double cardWidth = GlobalWordCard.ActualWidth > 0
            ? GlobalWordCard.ActualWidth
            : GlobalWordCard.DesiredSize.Width;
        if (cardWidth <= 0) cardWidth = GlobalWordCard.Width > 0 ? GlobalWordCard.Width : 310;
        double cardHeight = GlobalWordCard.ActualHeight > 0
            ? GlobalWordCard.ActualHeight
            : GlobalWordCard.DesiredSize.Height;

        double rootWidth = ShellGrid.ActualWidth;
        if (rootWidth <= 0) rootWidth = ActualWidth;
        if (rootWidth <= 0) rootWidth = SystemParameters.WorkArea.Width;

        double rootHeight = ShellGrid.ActualHeight;
        if (rootHeight <= 0) rootHeight = ActualHeight;
        if (rootHeight <= 0) rootHeight = SystemParameters.WorkArea.Height;

        const double gap = 10;
        const double edge = 10;

        double x = point.X + Math.Max(1, anchor.ActualWidth) + gap;
        if (x + cardWidth > rootWidth - edge) x = point.X - cardWidth - gap;

        // 卡片永远不要压到左侧导航；锚点在页面里时这条不会触发，尺寸算错时兜底。
        double minX = Math.Max(edge, Sidebar.ActualWidth + 12);
        x = Math.Max(minX, x);
        if (x + cardWidth > rootWidth - edge)
            x = Math.Max(minX, rootWidth - cardWidth - edge);

        // 默认贴着词的上沿；下面放不下就翻到词上面，而不是硬贴屏幕底继续被裁。
        double y = point.Y - 4;
        if (y + cardHeight > rootHeight - edge)
            y = point.Y - cardHeight - gap;
        if (y < edge) y = edge;
        if (y + cardHeight > rootHeight - edge)
            y = Math.Max(edge, rootHeight - cardHeight - edge);

        GlobalWordCard.HorizontalAlignment = HorizontalAlignment.Left;
        GlobalWordCard.VerticalAlignment = VerticalAlignment.Top;
        GlobalWordCard.Margin = new Thickness(x, y, 0, 0);
    }

    private void PositionWordCardFallback()
    {
        GlobalWordCard.HorizontalAlignment = HorizontalAlignment.Right;
        GlobalWordCard.VerticalAlignment = VerticalAlignment.Bottom;
        GlobalWordCard.Margin = new Thickness(0, 0, 24, 24);
    }

    private void CloseGlobalWordCard_Click(object sender, RoutedEventArgs e)
    {
        GlobalWordCard.Visibility = Visibility.Collapsed;
    }

    private void GlobalWordSpeak_Click(object sender, RoutedEventArgs e)
    {
        if (GlobalWordCardWord.Text.Length > 0)
            SpeechService.TrySpeak(GlobalWordCardWord.Text);
    }

    private void GlobalWordVolume_Click(object sender, RoutedEventArgs e)
    {
        string label = SpeechService.CycleVolume();
        UserSettings.Current.SpeechVolume = SpeechService.VolumeKey;
        UserSettings.Current.Save();
        GlobalWordVolumeButton.Content = $"音量 · {label}";
        if (GlobalWordCardWord.Text.Length > 0)
            SpeechService.TrySpeak(GlobalWordCardWord.Text);
    }

    private void GlobalWordRate_Click(object sender, RoutedEventArgs e)
    {
        string label = SpeechService.CycleRate();
        UserSettings.Current.SpeechRate = SpeechService.RateKey;
        UserSettings.Current.Save();
        GlobalWordRateButton.Content = $"速度 · {label}";
        if (GlobalWordCardWord.Text.Length > 0)
            SpeechService.TrySpeak(GlobalWordCardWord.Text);
    }

    private void Shell_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (GlobalWordCard.Visibility != Visibility.Visible) return;
        if (GlobalWordCard.IsMouseOver) return;
        GlobalWordCard.Visibility = Visibility.Collapsed;
    }

    public void HideWordCard() => GlobalWordCard.Visibility = Visibility.Collapsed;

    private static string BuildWordCardForms(string rawWord, string lemma, IReadOnlyList<string> pos)
    {
        string word = rawWord.Trim().ToLowerInvariant();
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
}
