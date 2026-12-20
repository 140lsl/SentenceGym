using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Effects;
using SentenceGym.Services;

namespace SentenceGym.Controls;

/// <summary>泡泡的档位。整站只有这几档，所有页面共用，不各写一套字号。</summary>
public enum BubbleStyle
{
    /// <summary>词的详情页：一个词占满视线。</summary>
    Hero,

    /// <summary>主例句：最抢眼。</summary>
    Primary,

    /// <summary>补充例句：退一档。</summary>
    Secondary,

    /// <summary>真题句：介于两者之间。</summary>
    Exam,

    /// <summary>列表/卡片里的小句子：还要看得清，但不抢版面。</summary>
    Compact
}

public readonly record struct BubbleMetrics(double Word, double Pos, double Zh, Thickness Pad)
{
    public static BubbleMetrics Of(BubbleStyle style) => style switch
    {
        BubbleStyle.Hero => new BubbleMetrics(30, 15.5, 19, new Thickness(18, 9, 18, 10)),
        BubbleStyle.Primary => new BubbleMetrics(22, 14.5, 18, new Thickness(14, 7, 14, 8)),
        BubbleStyle.Secondary => new BubbleMetrics(18.5, 13.5, 17, new Thickness(12, 6, 12, 7)),
        BubbleStyle.Exam => new BubbleMetrics(19.5, 13.5, 17, new Thickness(12, 6, 12, 6.5)),
        _ => new BubbleMetrics(16, 12, 15, new Thickness(10.5, 5, 10.5, 6))
    };
}

/// <summary>
/// 句子的唯一渲染方式。凡是页面上出现英文句子，都走这里，不再各写一套。
///
/// 一条规则：一个词就是一个泡泡。泡泡里只有词本身，词性是挂在上面的一根触手，
/// 中文是垂在下面的一根——重点永远落在那个词上，辅助信息往外长。
///
/// 三件附加信息跟着句子一起给，任何页面都不例外：
/// 1. 成分色（主语蓝 / 谓语粉 / 宾语橙 / 表语青 / 状语紫）；
/// 2. 从句用括号括住，嵌套时括号自然套起来；
/// 3. 下方跟结构行（句型名 + 成分链）和句型讲解。
/// </summary>
public static class SentenceBubbles
{
    // ------------------------------------------------------------ 配色

    public static readonly SolidColorBrush Ink = Freeze("#17181A");
    public static readonly SolidColorBrush Muted = Freeze("#6F6A60");
    public static readonly SolidColorBrush TargetBrush = Freeze("#FF7A59");
    public static readonly SolidColorBrush TargetBg = Freeze("#FFEDE6");
    public static readonly SolidColorBrush ClauseBrush = Freeze("#8B5CC7");

    private static readonly SolidColorBrush ChipBg = Freeze("#F4F1EA");

    /// <summary>成分色，全站一套。</summary>
    private static readonly Dictionary<string, SolidColorBrush> SlotBrushes = new()
    {
        ["SUBJ"] = Freeze("#3F6FD1"),
        ["V"] = Freeze("#D9477F"),
        ["COP"] = Freeze("#D9477F"),
        ["AUX"] = Freeze("#C4719A"),
        ["OBJ"] = Freeze("#D17A22"),
        ["OBJ2"] = Freeze("#D17A22"),
        ["PRED"] = Freeze("#1F8C99"),
        ["COMP"] = Freeze("#1F8C99"),
        ["ADV"] = Freeze("#8B5CC7"),
        ["QW"] = Freeze("#8A8578")
    };

    private static readonly TextDecorationCollection TargetUnderline = BuildTargetUnderline();

    private static TextDecorationCollection BuildTargetUnderline()
    {
        var pen = new Pen(TargetBrush, 2.4);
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

    private static DropShadowEffect StickerShadow() => new()
    {
        BlurRadius = 12,
        ShadowDepth = 2,
        Direction = 270,
        Color = Color.FromRgb(82, 64, 46),
        Opacity = 0.11,
        RenderingBias = RenderingBias.Performance
    };

    public static SolidColorBrush Tint(SolidColorBrush brush, byte alpha)
    {
        Color c = brush.Color;
        var tinted = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));
        tinted.Freeze();
        return tinted;
    }

    public static SolidColorBrush SlotBrush(string slot) =>
        SlotBrushes.TryGetValue(slot ?? "", out SolidColorBrush? brush) ? brush : Ink;

    public static string SlotName(string slot) => slot switch
    {
        "SUBJ" => "主语",
        "V" => "谓语",
        "COP" => "系动词",
        "AUX" => "助动词",
        "OBJ" => "宾语",
        "OBJ2" => "直接宾语",
        "PRED" => "表语",
        "COMP" => "宾补",
        "ADV" => "状语",
        "QW" => "疑问词",
        "THERE" => "引导词",
        _ => ""
    };

    /// <summary>词性缩写转中文：泡泡上只有两三个字的位置，缩写看不懂等于没标。</summary>
    public static string PosCn(string pos) => pos switch
    {
        "ART" => "冠词",
        "DET" => "限定词",
        "N" => "名词",
        "V" => "动词",
        "BE" => "系动词",
        "MODAL" => "情态动词",
        "AUX" => "助动词",
        "ADJ" => "形容词",
        "ADV" => "副词",
        "PRON" => "代词",
        "PREP" => "介词",
        "CONJ" => "连词",
        "NUM" => "数词",
        "QW" => "疑问词",
        "EX" => "引导词",
        _ => ""
    };

    // ------------------------------------------------------------ 分析缓存

    private static readonly Dictionary<string, SyntaxReport?> SyntaxCache = new(StringComparer.OrdinalIgnoreCase);

    public static SyntaxReport? Analyze(string sentence)
    {
        if (string.IsNullOrWhiteSpace(sentence)) return null;
        if (SyntaxCache.TryGetValue(sentence, out SyntaxReport? cached)) return cached;

        SyntaxReport? report;
        try
        {
            report = SyntaxAnalyzer.Analyze(sentence);
        }
        catch
        {
            // 分析失败不该把整页拖垮：退回纯文本，词还是那个词
            report = null;
        }
        if (SyntaxCache.Count > 600) SyntaxCache.Clear();
        SyntaxCache[sentence] = report;
        return report;
    }

    // ------------------------------------------------------------ 主入口

    /// <summary>只要泡泡那一行。</summary>
    public static WrapPanel Build(string sentence, string? word = null,
        BubbleStyle style = BubbleStyle.Primary, Action<SyntaxToken>? onWordClick = null,
        Action<SyntaxToken, FrameworkElement>? onWordClickWithAnchor = null)
    {
        BubbleMetrics size = BubbleMetrics.Of(style);
        var panel = new WrapPanel();
        if (string.IsNullOrWhiteSpace(sentence)) return panel;

        SyntaxReport? report = Analyze(sentence);
        List<SyntaxToken> tokens = report?.Tokens ?? new List<SyntaxToken>();
        int cursor = 0;
        string? lastSlot = null;

        string key = "";
        if (!string.IsNullOrWhiteSpace(word))
        {
            VocabStore.TryBlank(sentence, word!, out _, out string form, out _);
            key = (form ?? word!).ToLowerInvariant();
        }

        // 括号按「开/关」两边登记：同一个词上可能同时有外层和内层的括号，
        // 所以不能只记「这个词属于哪个从句」——那样嵌套时外层的括号就丢了
        var opens = new Dictionary<int, List<SyntaxClause>>();
        var closes = new Dictionary<int, List<SyntaxClause>>();
        if (report != null)
            foreach (SyntaxClause clause in report.Clauses)
            {
                if (clause.Kind is "主句" or "口语碎片") continue;
                if (clause.TokenIndices.Count < 2) continue;

                int head = clause.TokenIndices[0];
                int tail = clause.TokenIndices[^1];
                if (!opens.TryGetValue(head, out List<SyntaxClause>? openList))
                    opens[head] = openList = new List<SyntaxClause>();
                openList.Add(clause);
                if (!closes.TryGetValue(tail, out List<SyntaxClause>? closeList))
                    closes[tail] = closeList = new List<SyntaxClause>();
                closeList.Add(clause);
            }

        // 外层先开、内层先关，括号才会好好套起来而不是交叉
        foreach (List<SyntaxClause> list in opens.Values)
            list.Sort((a, b) => b.TokenIndices.Count.CompareTo(a.TokenIndices.Count));
        foreach (List<SyntaxClause> list in closes.Values)
            list.Sort((a, b) => a.TokenIndices.Count.CompareTo(b.TokenIndices.Count));

        foreach (string piece in Regex.Split(sentence, @"(\s+)"))
        {
            if (piece.Length == 0 || string.IsNullOrWhiteSpace(piece)) continue;

            string core = piece.Trim(TrimChars);
            string low = core.ToLowerInvariant();

            // 对齐 token 要容错：句子里常出现省略号、破折号这类不成词的片段，
            // 死盯 cursor 会一路错位；往前多探两个 token，能对上就对上，
            // 对不上就让这个泡泡素着——宁缺一个标签，也不要整句都标歪。
            SyntaxToken? token = null;
            if (low.Length > 0 && cursor < tokens.Count)
            {
                for (int probe = cursor; probe < tokens.Count && probe <= cursor + 2; probe++)
                {
                    if (!TokenMatches(low, tokens[probe].Lower)) continue;
                    token = tokens[probe];
                    cursor = SkipContraction(low, tokens, probe + 1);
                    break;
                }
                if (token == null) cursor++;
            }

            bool inClause = token != null && opens.ContainsKey(token.Index);
            if (!inClause && token != null && report != null)
                inClause = report.Clauses.Any(c => c.Index > 0
                    && c.Kind is not ("主句" or "口语碎片")
                    && c.TokenIndices.Contains(token.Index));

            bool isTarget = key.Length > 0 && low.Length > 0
                            && string.Equals(core, key, StringComparison.OrdinalIgnoreCase);
            bool firstInSlot = token != null && token.Slot.Length > 0 && token.Slot != lastSlot;

            // 括号套在泡泡外面，不并进泡泡里——换行拆开也不影响括号成对
            if (token != null && opens.TryGetValue(token.Index, out List<SyntaxClause>? openHere))
                foreach (SyntaxClause _ in openHere) panel.Children.Add(Paren("(", size));

            FrameworkElement bubble = BuildBubble(piece, token, isTarget, size, inClause, firstInSlot);
            if (token != null && (onWordClick != null || onWordClickWithAnchor != null))
            {
                SyntaxToken captured = token;
                FrameworkElement clickedBubble = bubble;
                bubble.Cursor = System.Windows.Input.Cursors.Hand;
                bubble.ToolTip = BuildTokenTooltip(captured);
                bubble.MouseLeftButtonUp += (_, e) =>
                {
                    e.Handled = true;
                    if (onWordClickWithAnchor != null) onWordClickWithAnchor(captured, clickedBubble);
                    else onWordClick?.Invoke(captured);
                };
            }
            panel.Children.Add(bubble);
            if (token != null && token.Slot.Length > 0) lastSlot = token.Slot;

            if (token != null && closes.TryGetValue(token.Index, out List<SyntaxClause>? closeHere))
                foreach (SyntaxClause _ in closeHere) panel.Children.Add(Paren(")", size));
        }

        return panel;
    }

    /// <summary>
    /// 窄行专用的轻量版：不做泡泡，只把每个词按成分上色，从句用紫色括号标出来。
    /// 表格行、列表行高度固定，塞不下泡泡，但「主谓宾」的着色一条都不能少。
    /// </summary>
    public static void FillInline(TextBlock target, string sentence, string? word = null)
    {
        target.Inlines.Clear();
        if (string.IsNullOrWhiteSpace(sentence)) return;

        SyntaxReport? report = Analyze(sentence);
        List<SyntaxToken> tokens = report?.Tokens ?? new List<SyntaxToken>();
        int cursor = 0;

        string key = "";
        if (!string.IsNullOrWhiteSpace(word))
        {
            VocabStore.TryBlank(sentence, word!, out _, out string form, out _);
            key = (form ?? word!).ToLowerInvariant();
        }

        var clauseOf = new HashSet<int>();
        if (report != null)
            foreach (SyntaxClause clause in report.Clauses)
            {
                if (clause.Kind is "主句" or "口语碎片") continue;
                if (clause.TokenIndices.Count < 2) continue;
                foreach (int index in clause.TokenIndices) clauseOf.Add(index);
            }

        foreach (string piece in Regex.Split(sentence, @"(\s+)"))
        {
            if (piece.Length == 0) continue;
            string core = piece.Trim(TrimChars);
            string low = core.ToLowerInvariant();

            SyntaxToken? token = null;
            if (low.Length > 0 && cursor < tokens.Count)
            {
                for (int probe = cursor; probe < tokens.Count && probe <= cursor + 2; probe++)
                {
                    if (!TokenMatches(low, tokens[probe].Lower)) continue;
                    token = tokens[probe];
                    cursor = SkipContraction(low, tokens, probe + 1);
                    break;
                }
                if (token == null) cursor++;
            }

            var run = new Run(piece);
            if (token != null && token.Slot.Length > 0)
            {
                run.Foreground = SlotBrush(token.Slot);
                if (token.Slot is "V" or "COP") run.FontWeight = FontWeights.SemiBold;
                if (clauseOf.Contains(token.Index)) run.Foreground = Tint(SlotBrush(token.Slot), 235);
            }
            if (key.Length > 0 && low.Length > 0
                && string.Equals(core, key, StringComparison.OrdinalIgnoreCase))
            {
                run.FontWeight = FontWeights.Bold;
                run.Background = TargetBg;
                run.TextDecorations = TargetUnderline;
            }
            target.Inlines.Add(run);
        }
    }

    /// <summary>
    /// 一整块「句子区」：泡泡行 + 结构行（句型名 + 成分链 + 讲解）+ 从句清单。
    /// 任何页面要展示一个句子，用它，不要再自己拼。
    /// </summary>
    public static StackPanel BuildBlock(string sentence, string? word = null,
        BubbleStyle style = BubbleStyle.Primary, bool bare = false,
        Action<SyntaxToken>? onWordClick = null, bool center = false,
        Action<SyntaxToken, FrameworkElement>? onWordClickWithAnchor = null)
    {
        var stack = new StackPanel();
        WrapPanel line = Build(sentence, word, style, onWordClick, onWordClickWithAnchor);
        if (line.Children.Count == 0) return stack;
        if (center) line.HorizontalAlignment = HorizontalAlignment.Center;
        stack.Children.Add(line);

        if (bare) return stack;

        SyntaxReport? report = Analyze(sentence);
        double size = style switch
        {
            BubbleStyle.Hero => 16,
            BubbleStyle.Primary => 15,
            BubbleStyle.Secondary => 13.5,
            BubbleStyle.Exam => 14,
            _ => 13
        };

        FrameworkElement? structure = BuildStructure(report, size, showGrammar: style != BubbleStyle.Compact);
        if (structure != null)
        {
            structure.Margin = new Thickness(0, style == BubbleStyle.Compact ? 2 : 9, 0, 0);
            if (center) structure.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(structure);
        }

        FrameworkElement? notes = BuildClauseNotes(report, style);
        if (notes != null) stack.Children.Add(notes);

        return stack;
    }

    // ------------------------------------------------------------ 零件

    private static FrameworkElement BuildBubble(string text, SyntaxToken? token, bool isTarget,
        BubbleMetrics size, bool inClause, bool showSlot = true)
    {
        bool known = token != null && token.Slot.Length > 0;
        SolidColorBrush color = known ? SlotBrush(token!.Slot) : Ink;

        var stack = new StackPanel
        {
            Margin = new Thickness(0, 0, 5, 7),
            VerticalAlignment = VerticalAlignment.Top,
            MaxWidth = 170
        };

        // 上触手：成分 + 词性。
        // 成分是「主谓宾」这一层，比词性更要紧——所以放前面、加粗、用成分色；
        // 词性跟在后面当补充。要练的词同样要标，它也是句子里的一个成分，
        // 不能只剩一圈珊瑚色、说不清自己站哪一格。
        string pos = PosCn(token?.Pos ?? "");
        string slot = token != null && showSlot ? SlotName(token.Slot) : "";
        if (slot.Length > 0 || pos.Length > 0)
        {
            var label = new TextBlock
            {
                FontSize = size.Pos,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 150,
                Margin = new Thickness(0, 0, 0, 2)
            };
            if (slot.Length > 0)
                label.Inlines.Add(new Run(slot)
                {
                    FontWeight = FontWeights.Bold,
                    Foreground = Tint(color, 235),
                    FontSize = size.Pos + 0.5
                });
            if (pos.Length > 0)
            {
                if (slot.Length > 0) label.Inlines.Add(new Run(" · ") { Foreground = Muted });
                label.Inlines.Add(new Run(pos)
                {
                    Foreground = Tint(color, 165)
                });
            }
            stack.Children.Add(label);
        }

        var bubble = new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = size.Pad,
            HorizontalAlignment = HorizontalAlignment.Center,
            Background = Tint(color, known ? (byte)30 : (byte)18),
            BorderBrush = inClause ? Tint(ClauseBrush, 185) : Tint(color, known ? (byte)160 : (byte)95),
            BorderThickness = new Thickness(inClause ? 1.4 : 0),
            Effect = StickerShadow()
        };

        var wordBlock = new TextBlock
        {
            Text = text,
            FontSize = size.Word,
            FontWeight = FontWeights.Bold,
            Foreground = color,
            TextWrapping = TextWrapping.NoWrap
        };

        if (isTarget)
        {
            bubble.Background = TargetBg;
            bubble.BorderBrush = TargetBrush;
            bubble.BorderThickness = new Thickness(1.6);
            wordBlock.Foreground = Freeze("#BF4418");
            wordBlock.FontWeight = FontWeights.Bold;
            wordBlock.TextDecorations = TargetUnderline;
        }

        bubble.Child = wordBlock;
        stack.Children.Add(bubble);

        // 下触手：中文。只取第一个义项——放在泡泡下面是为了让你看懂这句话，
        // 完整义项由词条页那个大泡泡负责。
        // 缩写要按屏幕上的原词查（Don't），不能按拆分 token（do）查，否则会显示“做”。
        string pieceLower = text.Trim(TrimChars).ToLowerInvariant();
        string zh = ShortZhFor(pieceLower, token?.Meaning, token?.Lemma ?? "", pos);
        if (zh.Length > 0)
            stack.Children.Add(new TextBlock
            {
                Text = zh,
                FontSize = size.Zh,
                Foreground = isTarget ? Freeze("#C0562F") : Muted,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 130,
                Margin = new Thickness(0, 3, 0, 0)
            });

        return stack;
    }

    private static TextBlock Paren(string symbol, BubbleMetrics size) => new()
    {
        Text = symbol,
        FontSize = size.Word * 1.7,
        FontWeight = FontWeights.Light,
        Foreground = Tint(ClauseBrush, 150),
        VerticalAlignment = VerticalAlignment.Top,
        Margin = new Thickness(0, size.Pos + 4, 0, 0)
    };

    private static string BuildTokenTooltip(SyntaxToken token)
    {
        var lines = new List<string> { token.Text };
        if (token.Phonetic.Length > 0) lines.Add(token.Phonetic);
        string pos = PosCn(token.Pos);
        string slot = SlotName(token.Slot);
        if (pos.Length > 0 || slot.Length > 0)
            lines.Add(string.Join("　", new[] { pos, slot }.Where(s => s.Length > 0)));
        string zh = ShortZh(token, pos);
        if (zh.Length > 0) lines.Add(zh);
        return string.Join("\n", lines);
    }

    /// <summary>句型名 + 成分链（+ 一句句型讲解）。成分链按出现顺序排，相邻同成分只报一次。</summary>
    public static void FillStructure(WrapPanel panel, SyntaxReport? report, double size)
    {
        panel.Children.Clear();
        if (report == null) return;

        string type = report.StructureType ?? "";
        bool typeOk = type.Length > 0 && !type.StartsWith("未命中") && type != "未能判断";
        if (typeOk)
            panel.Children.Add(new Border
            {
                Background = Freeze("#EDEAE2"), BorderBrush = Freeze("#4A463D"), BorderThickness = new Thickness(1.8), CornerRadius = new CornerRadius(4),
                Padding = new Thickness(7, 1, 7, 2), Margin = new Thickness(0, 0, 7, 0),
                Child = new TextBlock
                {
                    Text = type, FontSize = size, FontWeight = FontWeights.Bold,
                    Foreground = Freeze("#4A463D")
                }
            });

        var chain = new List<string>();
        foreach (SyntaxToken token in report.Tokens)
        {
            if (token.Slot.Length == 0 || token.Slot == "FRAG") continue;
            if (SlotName(token.Slot).Length == 0) continue;
            if (chain.Count > 0 && chain[^1] == token.Slot) continue;
            chain.Add(token.Slot);
        }

        for (int i = 0; i < chain.Count; i++)
        {
            if (i > 0)
                panel.Children.Add(new TextBlock
                {
                    Text = "+", FontSize = size, Margin = new Thickness(4, 0, 4, 0),
                    VerticalAlignment = VerticalAlignment.Center, Foreground = Freeze("#B0A99A")
                });

            SolidColorBrush color = SlotBrush(chain[i]);
            panel.Children.Add(new Border
            {
                Background = Tint(color, 32), BorderBrush = Tint(color, 160), BorderThickness = new Thickness(1.8), CornerRadius = new CornerRadius(4),
                Padding = new Thickness(7, 1, 7, 2), VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = SlotName(chain[i]), FontSize = size,
                    FontWeight = FontWeights.SemiBold, Foreground = color
                }
            });
        }

    }

    /// <summary>
    /// 结构块：第一行是指纹（句型名 + 成分链），讲解另起一行。
    ///
    /// 讲解绝不能塞进 WrapPanel——WrapPanel 是横着排的，会把一整段话挤成
    /// 右边一条细长带子。这里用 StackPanel 竖着放，讲解才是一段正经的话。
    /// </summary>
    public static FrameworkElement? BuildStructure(SyntaxReport? report, double size,
        bool showGrammar = true)
    {
        if (report == null) return null;

        var stack = new StackPanel();
        var row = new WrapPanel();
        FillStructure(row, report, size);
        if (row.Children.Count > 0) stack.Children.Add(row);

        string note = report.StructureNote ?? "";
        if (showGrammar && note.Length > 0 && !note.StartsWith("槽位序列不在"))
            stack.Children.Add(new TextBlock
            {
                Text = note,
                FontSize = size,
                LineHeight = size * 1.55,
                Foreground = Freeze("#5F5A50"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 5, 0, 0)
            });

        return stack.Children.Count > 0 ? stack : null;
    }

    private static string Circled(int n) => n switch
    {
        1 => "①", 2 => "②", 3 => "③", 4 => "④", 5 => "⑤", 6 => "⑥",
        _ => $"({n})"
    };

    /// <summary>从句清单：把「哪几个词是一伙的、这一伙顶什么成分」摊在句子下面。</summary>
    public static FrameworkElement? BuildClauseNotes(SyntaxReport? report, BubbleStyle style = BubbleStyle.Primary)
    {
        if (report == null) return null;

        List<SyntaxClause> clauses = report.Clauses
            .Where(c => c.Index > 0 && c.Kind is not ("主句" or "口语碎片"))
            .ToList();
        if (clauses.Count == 0) return null;

        double size = style switch
        {
            BubbleStyle.Hero => 13,
            BubbleStyle.Primary => 12.5,
            BubbleStyle.Secondary => 11.5,
            BubbleStyle.Exam => 12,
            _ => 11
        };

        var panel = new StackPanel { Margin = new Thickness(0, 7, 0, 0) };
        foreach (SyntaxClause clause in clauses)
        {
            var line = new TextBlock
            {
                FontSize = size,
                LineHeight = size * 1.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 2)
            };
            line.Inlines.Add(new Run($"{Circled(clause.Index)} ")
            {
                FontWeight = FontWeights.Bold,
                Foreground = Tint(ClauseBrush, 210)
            });
            line.Inlines.Add(new Run(clause.Kind)
            {
                FontWeight = FontWeights.Bold,
                Foreground = Freeze("#6D46B8")
            });
            if (clause.Introducer.Length > 0 && clause.Introducer != "—")
                line.Inlines.Add(new Run($"（{clause.Introducer}）")
                {
                    Foreground = Freeze("#8A82A8")
                });
            line.Inlines.Add(new Run($"  {clause.Text}")
            {
                Foreground = Freeze("#55504A")
            });
            line.Inlines.Add(new Run($"  → {clause.StructureType}")
            {
                Foreground = Freeze("#8A82A8"),
                FontSize = size - 1
            });
            panel.Children.Add(line);
        }
        return panel;
    }

    // ------------------------------------------------------------ 词义

    /// <summary>
    /// 功能词小词典：who / the / will 这类词四级词书根本不收，
    /// 可它们在一句话里出现得最多，泡泡下面空着最扎眼。
    /// 只覆盖那些「基本只有功能用法」的词，实词一律走词表。
    /// </summary>
    private static readonly Dictionary<string, string> FunctionGloss = new(StringComparer.OrdinalIgnoreCase)
    {
        ["the"] = "这/那", ["a"] = "一个", ["an"] = "一个",
        ["who"] = "谁", ["whom"] = "谁", ["whose"] = "谁的", ["which"] = "哪一个",
        ["that"] = "那", ["what"] = "什么", ["when"] = "什么时候",
        ["where"] = "哪里", ["why"] = "为什么", ["how"] = "怎么",
        ["this"] = "这", ["these"] = "这些", ["those"] = "那些", ["it"] = "它",
        ["them"] = "他们", ["us"] = "我们", ["there"] = "那里",
        ["not"] = "不", ["no"] = "不",
        ["don't"] = "不", ["doesn't"] = "不", ["didn't"] = "没有",
        ["can't"] = "不能", ["won't"] = "不会", ["isn't"] = "不是", ["aren't"] = "不是",
        ["I'm"] = "我是", ["I've"] = "我已经", ["I'll"] = "我会", ["let's"] = "让我们",
        ["you're"] = "你是", ["we're"] = "我们是", ["they're"] = "他们是", ["it's"] = "它是",
        ["will"] = "将要", ["would"] = "将会", ["shall"] = "将",
        ["can"] = "能", ["could"] = "能", ["may"] = "也许", ["might"] = "也许",
        ["should"] = "应该", ["must"] = "必须",
        ["do"] = "做", ["does"] = "做", ["did"] = "做",
        ["be"] = "是", ["is"] = "是", ["am"] = "是", ["are"] = "是",
        ["was"] = "是", ["were"] = "是", ["been"] = "是",
        ["have"] = "有", ["has"] = "有", ["had"] = "有",
        ["to"] = "到", ["of"] = "…的", ["in"] = "在…里", ["on"] = "在…上",
        ["at"] = "在", ["for"] = "为了", ["with"] = "和…一起", ["by"] = "被",
        ["from"] = "从", ["about"] = "关于", ["as"] = "作为", ["than"] = "比",
        ["and"] = "和", ["or"] = "或者", ["but"] = "但是",
        ["if"] = "如果", ["because"] = "因为", ["so"] = "所以",
        ["very"] = "很", ["more"] = "更", ["most"] = "最",
        ["some"] = "一些", ["any"] = "任何", ["all"] = "全部", ["one"] = "一个"
    };

    /// <summary>功能词小词典的查询口：非 SyntaxToken 场景（练习页的词卡）也要用同一套。</summary>
    public static string GlossOf(string lower) =>
        !string.IsNullOrEmpty(lower) && FunctionGloss.TryGetValue(lower, out string? gloss) ? gloss : "";

    /// <summary>三段回退拿短释义：功能词表 → 词表释义 → 词书。所有页面共用，顺序不许变。</summary>
    public static string ShortZhFor(string lower, string? meaning, string lemma = "", string pos = "")
    {
        string raw = GlossOf(lower);
        // 缩写（wasn't / I'm …）在分析器里会被拆开，这里补一次整词释义，
        // 避免泡泡下面显示成拆开后的 do / be。
        if (raw.Length == 0 && lower.Contains('\''))
            raw = Lexicon.GetDetail(lower).Meaning;
        if (raw.Length == 0) raw = meaning ?? "";
        if (string.IsNullOrWhiteSpace(raw)) raw = LookupZh(lower, lemma);
        return ShortenZh(raw, pos);
    }

    /// <summary>泡泡下面只放一个短中文：去掉括号里的小注，只取第一个义项。</summary>
    public static string ShortZh(SyntaxToken? token, string pos = "")
    {
        if (token == null) return "";
        return ShortZhFor(token.Lower, token.Meaning, token.Lemma, pos);
    }

    /// <summary>
    /// 把一个长释义压成泡泡下面那一行：去括号小注、只取第一个义项、去掉与词性重复的前缀。
    /// 所有页面的短释义都走这里，避免同一句话在不同页面显示成两个样子。
    /// </summary>
    public static string ShortenZh(string raw, string pos = "")
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";

        string s = Regex.Replace(raw, @"[（(][^）)]*[）)]", "");
        int cut = s.IndexOfAny(new[] { '；', ';', '，', ',', '、' });
        if (cut > 0) s = s[..cut];
        s = s.Trim().Trim('。', ' ', '…');

        // 词性已经挂在泡泡上面了，释义里不再重复一遍（助动词 / 做 → 做）
        if (pos.Length > 0 && s.StartsWith(pos, StringComparison.Ordinal))
            s = s[pos.Length..];
        s = s.Replace(" / ", "·").Replace("/", "·").Trim('·', ' ', '、');

        if (s.Length > 7) s = s[..7];
        return s;
    }

    /// <summary>核心词表 / 词书都没给这个 token 释义时，退回词书按 lemma 查一次。</summary>
    public static string LookupZh(string lower, string lemma)
    {
        WordExtra? extra = WordExtras.Get(lemma.Length > 0 ? lemma : lower);
        if (extra == null || extra.Trans.Count == 0) return "";
        return extra.Trans[0].Cn;
    }

    /// <summary>中文整句：句子给注释用，和泡泡同处出现，任何页面都不缺。</summary>
    public static TextBlock BuildZhLine(string chinese, double size = 13.5) => new()
    {
        Text = chinese,
        FontSize = size,
        LineHeight = size * 1.6,
        Foreground = Muted,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 6, 0, 0)
    };

    // ------------------------------------------------------------ 小工具

    /// <summary>句子片段和 token 是否指同一个词：互相包含即算命中（don't ↔ don）。</summary>
    private static bool TokenMatches(string low, string tok)
    {
        if (low.Length == 0 || tok.Length == 0) return false;
        return low == tok
               || low.Contains(tok, StringComparison.Ordinal)
               || tok.Contains(low, StringComparison.Ordinal);
    }

    /// <summary>
    /// 缩写读成一个词：屏幕上是 doesn't，分析器里拆成 does + n't 两个 token。
    /// 不把尾巴一起吃掉，那个 n't 就成了没人认领的散 token，后面整句对齐都会错一格。
    /// </summary>
    private static int SkipContraction(string low, List<SyntaxToken> tokens, int cursor)
    {
        if (!low.Contains('\'')) return cursor;

        for (int k = 0; k < 2 && cursor < tokens.Count; k++)
        {
            SyntaxToken next = tokens[cursor];
            bool tail = next.Text.StartsWith("'", StringComparison.Ordinal)
                        || (next.Lower == "not" && low.Contains("n't", StringComparison.Ordinal));
            if (!tail) break;
            cursor++;
        }
        return cursor;
    }

    private static readonly char[] TrimChars =
    {
        '.', ',', '!', '?', ';', ':', '"', '\'', '(', ')', '…', '—', '。', '，', '！', '？'
    };
}
