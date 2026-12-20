using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using SentenceGym.Controls;
using SentenceGym.Services;

namespace SentenceGym.Views;

/// <summary>
/// 句子成分分析页：输入一句话，本地跑完「分词 → 词典 → 规则 → 成分」全流程，
/// 并把未匹配 / 歧义 / 缺成分的部分单独列出来，方便补词典和规则。
/// </summary>
public partial class SyntaxView : UserControl
{
    private static readonly string[] Samples =
    {
        "The old man was very tired after the long trip.",
        "She gave me a beautiful gift yesterday.",
        "I think that he is right.",
        "The man who called you is my brother.",
        "I stayed at home because it was raining.",
        "I went there and it was crowded but we stayed anyway.",
        "The report was published after the meeting ended.",
        "People who live in big cities often face higher living costs.",
        "Can you help me with my homework?",
        "Call me when you arrive.",
        "What about you?",
        "Open the window, please."
    };

    private SyntaxReport? _report;
    private string _lastSentence = "";
    private string _parserSentence = "";
    private ParserResult? _parserResult;
    private int _scopeMode; // 0=骨干，1=标准，2=完整
    private bool _parserPath;

    public SyntaxView(MainWindow host)
    {
        InitializeComponent();
        UpdateScopeButton();
        RefreshSourceInfo();
        Analyze();

        if (ParserService.Shared.Available)
            DeepHint.Text = "深度解析：spaCy 依存句法（本地离线），任何一句英文都能跑；首次点击要等引擎启动几秒。";
        else
        {
            BtnDeepParse.IsEnabled = false;
            DeepHint.Text = "深度解析引擎未就绪：" + ParserService.Shared.EngineInfo;
        }
    }

    public string CurrentSentence => InputBox.Text.Trim();

    /// <summary>切换模式时把同一句带进来，并立即跑一遍规则分析。</summary>
    public void UseSentence(string sentence)
    {
        if (string.IsNullOrWhiteSpace(sentence)) return;
        InputBox.Text = sentence.Trim();
        Dispatcher.BeginInvoke(new Action(Analyze), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private Brush Res(string key) => (Brush)FindResource(key);

    private void RefreshSourceInfo()
    {
        SourceText.Text = "规则集：" + SyntaxAnalyzer.RuleSetName
                          + $"　·　功能词 {SyntaxAnalyzer.FunctionWordCount}"
                          + $"　·　句型 {SyntaxAnalyzer.PatternCount}"
                          + (SyntaxAnalyzer.UserWordCount > 0 ? $"　·　用户词 {SyntaxAnalyzer.UserWordCount}" : "")
                          + "　·　数据目录：" + SyntaxAnalyzer.UserGrammarDirectory;
    }

    // ------------------------------------------------------------ 交互

    private void Analyze_Click(object sender, RoutedEventArgs e) => Analyze();

    private void Scope_Click(object sender, RoutedEventArgs e)
    {
        _scopeMode = (_scopeMode + 1) % 3;
        UpdateScopeButton();
        ApplyScopeVisibility();
    }

    private void UpdateScopeButton()
    {
        ScopeButton.Content = _scopeMode switch
        {
            0 => "范围：骨干",
            1 => "范围：标准",
            _ => "范围：完整"
        };
    }

    private void ApplyScopeVisibility()
    {
        if (_parserPath)
        {
            ResultCard.Visibility = Visibility.Collapsed;
            ClauseSection.Visibility = Visibility.Collapsed;
            TokenSection.Visibility = Visibility.Collapsed;
            DetailSection.Visibility = Visibility.Collapsed;
            RuleSection.Visibility = Visibility.Collapsed;
            IssueSection.Visibility = Visibility.Collapsed;
            ParserSection.Visibility = Visibility.Visible;
            ParserWordsBlock.Visibility = _scopeMode >= 1 ? Visibility.Visible : Visibility.Collapsed;
            ParserClausesBlock.Visibility = _scopeMode >= 2 ? Visibility.Visible : Visibility.Collapsed;
            return;
        }

        bool hasReport = _report is { Tokens.Count: > 0 };
        ResultCard.Visibility = hasReport ? Visibility.Visible : Visibility.Collapsed;
        TokenSection.Visibility = _scopeMode >= 1 && hasReport ? Visibility.Visible : Visibility.Collapsed;
        ClauseSection.Visibility = _scopeMode >= 2 && hasReport && _report!.Clauses.Count > 0
            ? Visibility.Visible
            : Visibility.Collapsed;
        DetailSection.Visibility = _scopeMode >= 2 && hasReport ? Visibility.Visible : Visibility.Collapsed;
        RuleSection.Visibility = _scopeMode >= 2 && hasReport ? Visibility.Visible : Visibility.Collapsed;
        IssueSection.Visibility = _scopeMode >= 2 && hasReport && _report!.ProblemCount > 0
            ? Visibility.Visible
            : Visibility.Collapsed;
        ParserSection.Visibility = Visibility.Collapsed;
    }

    private void FillSkeleton(WrapPanel strip, IEnumerable<(string Role, string Text)> chunks)
    {
        strip.Children.Clear();
        var items = chunks.Where(item => item.Text.Length > 0).ToList();
        if (items.Count == 0)
        {
            strip.Children.Add(new TextBlock
            {
                Text = "没识别出明确主干，先看下面的句型结论。",
                FontSize = 12,
                Foreground = new SolidColorBrush(Color.FromRgb(201, 196, 185))
            });
            return;
        }

        foreach ((string role, string text) in items)
        {
            Brush brush = role switch
            {
                "主语" => Res("SkyBrush"),
                "谓语" => Res("CoralBrush"),
                "宾语" => Res("YellowBrush"),
                "表语" => Res("SuccessBrush"),
                _ => Res("CoralBrush")
            };

            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(new TextBlock
            {
                Text = role,
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = brush,
                VerticalAlignment = VerticalAlignment.Center
            });
            line.Children.Add(new TextBlock
            {
                Text = text,
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            });

            strip.Children.Add(new Border
            {
                BorderBrush = brush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(9, 3, 9, 3),
                Margin = new Thickness(0, 0, 7, 6),
                Child = line
            });
        }
    }

    private static string SkeletonRole(string role) => role switch
    {
        "主语" or "主语从句" => "主语",
        "谓语" or "系动词" or "系动词（谓语）" or "助动词" or "助动词（被动）" or "短语动词" => "谓语",
        "宾语" or "间接宾语" or "宾语从句" or "介词宾语" => "宾语",
        "表语" => "表语",
        "补语" or "宾语补足语" => "补语",
        _ => ""
    };

    private static string SkeletonSlot(string slot) => slot switch
    {
        "SUBJ" => "主语",
        "V" or "COP" => "谓语",
        "OBJ" or "OBJ2" => "宾语",
        "PRED" => "表语",
        "COMP" => "补语",
        _ => ""
    };

    private static List<(string Role, string Text)> BuildParserSkeleton(ParserResult result)
    {
        var order = new List<string>();
        var words = new Dictionary<string, List<string>>();
        var used = new HashSet<int>();
        foreach (ParserToken token in result.Tokens)
        {
            string role = SkeletonRole(token.Role);
            if (role.Length == 0 || used.Contains(token.I) || token.Dep == "punct") continue;
            // 介词后的名词是介词宾语，属于状语，不要混进主干的宾语。
            if (role == "宾语" && token.Dep is "pobj" or "obl") continue;

            List<ParserToken> phrase = SkeletonPhrase(token, result);
            foreach (ParserToken item in phrase) used.Add(item.I);

            if (!words.TryGetValue(role, out List<string>? bucket))
            {
                bucket = new List<string>();
                words[role] = bucket;
                order.Add(role);
            }
            bucket.Add(string.Join(" ", phrase.Select(item => item.Text)));
        }

        return order.Select(role => (role, string.Join(" ", words[role]))).ToList();
    }

    private static List<ParserToken> SkeletonPhrase(ParserToken head, ParserResult result)
    {
        var ids = new HashSet<int> { head.I };
        string role = SkeletonRole(head.Role);
        bool changed = true;
        while (changed)
        {
            changed = false;
            foreach (ParserToken token in result.Tokens)
            {
                if (ids.Contains(token.I) || !ids.Contains(token.Head)) continue;
                if (!IncludeInSkeletonPhrase(token.Dep, role)) continue;
                ids.Add(token.I);
                changed = true;
            }
        }

        return result.Tokens.Where(token => ids.Contains(token.I) && token.Dep != "punct")
            .OrderBy(token => token.I).ToList();
    }

    private static bool IncludeInSkeletonPhrase(string dep, string role) => role == "谓语"
        ? dep is "aux" or "prt" or "neg" or "advmod"
        : dep is "det" or "compound" or "amod" or "nummod" or "poss" or "flat"
            or "conj" or "pobj" or "prep" or "advmod" or "prt" or "cc" or "aux"
            or "mark" or "appos" or "expl" or "neg";

    private static List<(string Role, string Text)> BuildRuleSkeleton(SyntaxReport report)
    {
        var order = new List<string>();
        var words = new Dictionary<string, List<string>>();
        foreach (SyntaxToken token in report.Tokens)
        {
            string role = SkeletonSlot(token.Slot);
            if (role.Length == 0) role = SkeletonRole(token.Role);
            if (role.Length == 0) continue;
            if (!words.TryGetValue(role, out List<string>? bucket))
            {
                bucket = new List<string>();
                words[role] = bucket;
                order.Add(role);
            }
            bucket.Add(token.Text);
        }

        return order.Select(role => (role, string.Join(" ", words[role]))).ToList();
    }


    private async void DeepParse_Click(object sender, RoutedEventArgs e)
    {
        string sentence = InputBox.Text.Trim();
        if (sentence.Length == 0) return;

        BtnDeepParse.IsEnabled = false;
        DeepHint.Text = "解析中……首次启动引擎要几秒。";
        try
        {
            ParserResult result = await ParserService.Shared.ParseAsync(sentence);
            _parserSentence = sentence;
            _parserResult = result;
            RenderParser(result);
            DeepHint.Text = $"引擎：{result.Model}　·　{result.Tokens.Count} 个词　·　"
                            + $"{result.Ms:0.0} ms　·　完全本地，不联网";
        }
        catch (Exception ex)
        {
            DeepHint.Text = "深度解析失败：" + ex.Message;
            Analyze();
        }
        finally
        {
            BtnDeepParse.IsEnabled = true;
        }
    }

    private string StructureFromRoles(IEnumerable<ParserToken> tokens)
    {
        var roles = tokens.Select(t => t.Role).ToHashSet();
        if (roles.Contains("表语")) return "主系表";
        if (roles.Contains("宾语补足语")) return "主谓宾补";
        if (roles.Contains("间接宾语") && roles.Contains("宾语")) return "主谓双宾";
        if (roles.Contains("补语")) return "主谓（+补语）";
        if (roles.Contains("宾语")) return "主谓宾";
        if (roles.Contains("状语从句") || roles.Contains("定语从句")) return "主谓（带从句）";
        if (roles.Contains("谓语")) return "主谓";
        return "其他";
    }

    private void OpenRoleMenu(Button card, ParserToken token, ParserResult result)
    {
        var menu = new ContextMenu
        {
            Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint,
            PlacementTarget = card,
            Background = Res("CardBrush"),
            Foreground = Res("InkBrush"),
            BorderBrush = Res("SoftBorderBrush"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4)
        };

        void AddRoles(params string[] roles)
        {
            foreach (string role in roles)
            {
                var item = new MenuItem
                {
                    Header = role,
                    IsCheckable = true,
                    IsChecked = token.Role == role
                };
                item.Click += (_, _) =>
                {
                    CorrectionStore.Shared.Set(_parserSentence, token, role);
                    RenderParser(result);
                };
                menu.Items.Add(item);
            }
        }

        AddRoles("主语", "谓语", "宾语", "间接宾语", "表语", "定语", "状语", "补语", "宾语补足语");
        menu.Items.Add(new Separator());
        AddRoles("主语从句", "宾语从句", "定语从句", "状语从句");
        menu.Items.Add(new Separator());
        AddRoles("介词", "从句引导词", "助动词", "限定词", "连词", "短语动词", "其他");

        if (token.Corrected)
        {
            menu.Items.Add(new Separator());
            var reset = new MenuItem { Header = "恢复机器判断（" + token.MachineRole + "）" };
            reset.Click += (_, _) =>
            {
                CorrectionStore.Shared.Clear(_parserSentence, token);
                RenderParser(result);
            };
            menu.Items.Add(reset);
        }

        card.ContextMenu = menu;
        menu.IsOpen = true;
    }

    private Brush ParserRoleBrush(ParserToken token)
    {
        return token.Role switch
        {
            "主语" or "主语从句" => Res("SkyBrush"),
            "谓语" or "系动词" or "助动词" or "助动词（被动）" or "不定式标记" => Res("CoralBrush"),
            "宾语" or "间接宾语" or "宾语从句" or "介词宾语" => Res("YellowBrush"),
            "表语" => Res("SuccessBrush"),
            "状语" or "状语从句" or "状语（介词短语）" or "状语（时间）" or "否定词" => Res("PurpleBrush"),
            "定语" or "定语从句" or "限定词" or "定语（数量）" or "定语（所属）" or "复合词" or "专名" => Res("LimeDarkBrush"),
            "补语" or "宾语补足语" or "补语（介词）" => Res("CoralBrush"),
            _ => Res("MutedBrush")
        };
    }

    private void RenderParser(ParserResult result)
    {
        _parserPath = true;
        ResultCard.Visibility = Visibility.Collapsed;
        ClauseSection.Visibility = Visibility.Collapsed;
        TokenSection.Visibility = Visibility.Collapsed;
        DetailSection.Visibility = Visibility.Collapsed;
        RuleSection.Visibility = Visibility.Collapsed;
        IssueSection.Visibility = Visibility.Collapsed;
        ParserSection.Visibility = Visibility.Visible;

        int corrected = CorrectionStore.Shared.Apply(_parserSentence, result);
        string structure = corrected > 0 ? StructureFromRoles(result.Tokens) : result.Structure;
        ParserStructure.Text = structure.Length > 0 ? structure : "已解析";
        ParserMeta.Text = $"{result.Tokens.Count} 个词 · {result.Clauses.Count} 处从句/补语 · "
                          + (corrected > 0 ? $"已校正 {corrected} 处 · " : "")
                          + "机器解析，长难句可能标错；点词可以改成分，点「分析成分」看规则结论。";
        ParserMs.Text = $"{result.Ms:0.0} ms";
        FillSkeleton(ParserSkeletonStrip, BuildParserSkeleton(result));
        ParserHint.Text = "每个词下方是成分，小字是依存关系 → 中心词。点击词卡可改判成分，改完会记住。"
                          + "颜色：主语=蓝 / 谓语=粉 / 宾语=橙 / 表语=绿 / 状语=紫 / 定语=黄绿 / 补语=粉";

        if (result.Notes.Count > 0)
        {
            ParserNotes.Visibility = Visibility.Visible;
            ParserNotes.Text = "提示：" + string.Join("；", result.Notes);
        }
        else
        {
            ParserNotes.Visibility = Visibility.Collapsed;
        }

        ParserStrip.Children.Clear();
        foreach (ParserToken token in result.Tokens)
        {
            if (token.Dep == "punct") continue;

            Brush color = ParserRoleBrush(token);
            var card = new Button
            {
                Style = (Style)FindResource("TokenCardButton"),
                Background = Res("CardBrush"),
                BorderBrush = color,
                BorderThickness = new Thickness(2),
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(0, 0, 8, 8),
                MinWidth = 82,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                VerticalContentAlignment = VerticalAlignment.Top,
                Cursor = System.Windows.Input.Cursors.Hand
            };

            var stack = new StackPanel();
            stack.Children.Add(new TextBlock
            {
                Text = token.Text,
                FontSize = 16.5,
                FontWeight = FontWeights.Bold,
                Foreground = Res("InkBrush")
            });
            stack.Children.Add(new TextBlock
            {
                Text = token.Role,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = color,
                Margin = new Thickness(0, 3, 0, 0),
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 160
            });
            stack.Children.Add(new TextBlock
            {
                Text = $"{token.Dep} → {token.HeadText}",
                FontSize = 9.5,
                Foreground = Res("MutedBrush"),
                Margin = new Thickness(0, 2, 0, 0),
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 160
            });
            stack.Children.Add(new TextBlock
            {
                Text = token.PosCn,
                FontSize = 10,
                Foreground = Res("MutedBrush"),
                Margin = new Thickness(0, 1, 0, 0)
            });

            if (token.Uncertain)
                stack.Children.Add(new TextBlock
                {
                    Text = "待确认",
                    FontSize = 9.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Res("CoralBrush"),
                    Margin = new Thickness(0, 2, 0, 0)
                });

            if (token.Corrected)
                stack.Children.Add(new TextBlock
                {
                    Text = "已校正",
                    FontSize = 9.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Res("SuccessBrush"),
                    Margin = new Thickness(0, 2, 0, 0)
                });

            card.Cursor = System.Windows.Input.Cursors.Hand;
            card.Click += (_, _) => OpenRoleMenu(card, token, result);

            card.Content = stack;
            System.Windows.Automation.AutomationProperties.SetName(card, $"{token.Text} {token.Role}");
            card.ToolTip = $"原文：{token.Text}\n词元：{token.Lemma}\n词性：{token.Pos}（{token.PosCn}）"
                           + $"\n依存：{token.Dep} → {token.HeadText}\n成分：{token.Role}"
                           + (token.Corrected ? $"\n机器原判：{token.MachineRole}" : "")
                           + (token.Phrase.Length > 0 ? $"\n短语：{token.Phrase}" : "")
                           + (token.Uncertain ? "\n状态：机器没把握，建议对照规则结论" : "");
            ParserStrip.Children.Add(card);
        }

        ParserClauseList.Children.Clear();
        if (result.Clauses.Count == 0)
        {
            ParserClauseList.Children.Add(new TextBlock
            {
                Text = "没有识别到从句或补语结构——这句话是简单句。",
                Foreground = Res("MutedBrush"),
                TextWrapping = TextWrapping.Wrap
            });
            ApplyScopeVisibility();
            return;
        }

        foreach (ParserClause clause in result.Clauses)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            Brush accent = clause.Kind switch
            {
                "定语从句" => Res("LimeDarkBrush"),
                "宾语从句" => Res("YellowBrush"),
                "状语从句" => Res("PurpleBrush"),
                _ => Res("CoralBrush")
            };
            row.Children.Add(new Border
            {
                Background = accent,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 3, 8, 3),
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 1, 10, 0),
                Child = new TextBlock
                {
                    Text = clause.Kind,
                    FontSize = 10,
                    Foreground = Brushes.White,
                    FontWeight = FontWeights.Bold
                }
            });

            var text = new StackPanel();
            text.Children.Add(new TextBlock
            {
                Text = clause.Span,
                FontSize = 12.5,
                FontWeight = FontWeights.Bold,
                Foreground = Res("InkBrush"),
                TextWrapping = TextWrapping.Wrap
            });
            if (clause.Introducer != "—")
                text.Children.Add(new TextBlock
                {
                    Text = "引导 / 中心词：" + clause.Introducer,
                    FontSize = 10.5,
                    Foreground = Res("MutedBrush"),
                    Margin = new Thickness(0, 2, 0, 0)
                });
            row.Children.Add(text);
            ParserClauseList.Children.Add(row);
        }
        ApplyScopeVisibility();
    }

    private void Sample_Click(object sender, RoutedEventArgs e)
    {
        string current = InputBox.Text;
        string next = Samples.FirstOrDefault(s => s != current) ?? Samples[0];
        InputBox.Text = next;
        Analyze();
    }

    private void Import_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "导入词典或语法规则（JSON）",
            Filter = "JSON 文件 (*.json)|*.json|所有文件 (*.*)|*.*",
            Multiselect = false
        };
        if (dialog.ShowDialog() != true) return;

        try
        {
            string text = File.ReadAllText(dialog.FileName);
            // 含 patterns 视为规则集，否则按补充词典处理
            bool isRules = text.Contains("\"patterns\"", StringComparison.OrdinalIgnoreCase);
            if (isRules) SyntaxAnalyzer.ImportRules(dialog.FileName);
            else SyntaxAnalyzer.ImportLexicon(dialog.FileName);

            RefreshSourceInfo();
            Analyze();
            MessageBox.Show(
                (isRules ? "规则集已导入：" : "词典已导入：") + Path.GetFileName(dialog.FileName)
                + "\n\n存放位置：" + SyntaxAnalyzer.UserGrammarDirectory,
                "导入完成", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show("导入失败：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = SyntaxAnalyzer.UserGrammarDirectory,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show("无法打开目录：" + ex.Message, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ExportTemplate_Click(object sender, RoutedEventArgs e)
    {
        if (_report == null) return;
        string json = SyntaxAnalyzer.BuildLexiconTemplate(_report.Tokens);
        var dialog = new SaveFileDialog
        {
            Title = "保存词典模板",
            Filter = "JSON 文件 (*.json)|*.json",
            FileName = "user_lexicon.json"
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, json);
            TemplateHint.Text = "已保存到 " + dialog.FileName + "　补完释义后用「导入词典 / 规则」加载。";
        }
        catch (Exception ex)
        {
            MessageBox.Show("保存失败：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void CopyTemplate_Click(object sender, RoutedEventArgs e)
    {
        if (_report == null) return;
        try
        {
            Clipboard.SetText(SyntaxAnalyzer.BuildLexiconTemplate(_report.Tokens));
            TemplateHint.Text = "模板已复制到剪贴板。";
        }
        catch
        {
            TemplateHint.Text = "复制失败，可以改用「导出词典模板」。";
        }
    }

    // ------------------------------------------------------------ 渲染

    private void Analyze()
    {
        string sentence = InputBox.Text;
        _lastSentence = sentence;
        _parserPath = false;
        ParserSection.Visibility = Visibility.Collapsed;
        SyntaxReport report = SyntaxAnalyzer.Analyze(sentence);
        _report = report;

        if (report.Tokens.Count == 0)
        {
            RuleSkeletonStrip.Children.Clear();
            ApplyScopeVisibility();
            return;
        }

        RenderConclusion(report);
        RenderClauses(report);
        RenderTokens(report);
        RenderDetail(report);
        RenderRules(report);
        RenderIssues(report);
        ApplyScopeVisibility();
    }

    private void RenderConclusion(SyntaxReport report)
    {
        ResultCard.Visibility = Visibility.Visible;
        StructureText.Text = report.StructureType;
        StructureNoteText.Text = report.StructureNote;
        FillSkeleton(RuleSkeletonStrip, BuildRuleSkeleton(report));
        ConfidenceText.Text = report.Confidence + "%";
        ConfidenceText.Foreground = report.Confidence >= 75 ? Res("LimeBrush")
            : report.Confidence >= 45 ? Res("YellowBrush")
            : Res("CoralBrush");
    }

    private void RenderClauses(SyntaxReport report)
    {
        ClauseList.Children.Clear();
        if (report.Clauses.Count == 0)
        {
            ClauseSection.Visibility = Visibility.Collapsed;
            return;
        }
        ClauseSection.Visibility = Visibility.Visible;

        foreach (SyntaxClause clause in report.Clauses)
        {
            Brush accent = clause.Kind switch
            {
                "主句" => Res("SkyBrush"),
                "并列分句" => Res("PurpleBrush"),
                "宾语从句" or "定语从句" or "状语从句" => Res("LimeDarkBrush"),
                "口语碎片" => Res("YellowBrush"),
                _ => Res("MutedBrush")
            };

            var row = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            if (clause.Index > 0)
                row.Margin = new Thickness(14, 0, 0, 12);

            // 第一行：编号 + 类型徽章 + 引导词 + 句型结论
            var head = new StackPanel { Orientation = Orientation.Horizontal };
            head.Children.Add(new Border
            {
                Background = accent,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 3, 8, 3),
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 1, 10, 0),
                Child = new TextBlock
                {
                    Text = $"{clause.Index} · {clause.Kind}",
                    FontSize = 10.5,
                    Foreground = Brushes.White,
                    FontWeight = FontWeights.Bold
                }
            });
            if (clause.Introducer != "—")
                head.Children.Add(new TextBlock
                {
                    Text = "引导词 " + clause.Introducer,
                    FontSize = 11,
                    Foreground = Res("MutedBrush"),
                    Margin = new Thickness(0, 3, 10, 0)
                });
            head.Children.Add(new TextBlock
            {
                Text = clause.StructureType,
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                Foreground = Res("InkBrush"),
                TextWrapping = TextWrapping.Wrap
            });
            row.Children.Add(head);

            // 第二行：分句原文
            row.Children.Add(new TextBlock
            {
                Text = clause.Text,
                FontSize = 11.5,
                Foreground = Res("MutedBrush"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            });
            // 第三行：槽位序列
            if (!string.IsNullOrWhiteSpace(clause.Slots))
                row.Children.Add(new TextBlock
                {
                    Text = "槽位：" + clause.Slots,
                    FontSize = 10.5,
                    Foreground = accent,
                    Margin = new Thickness(0, 3, 0, 0)
                });

            ClauseList.Children.Add(row);
        }
    }

    private Brush SlotBrush(SyntaxToken token)
    {
        if (token.Status == TokenStatus.Unmatched) return Res("CoralBrush");
        if (token.Status == TokenStatus.Ambiguous) return Res("YellowBrush");
        if (token.Status == TokenStatus.UnknownRole) return Res("MutedBrush");
        return token.Slot switch
        {
            "SUBJ" => Res("SkyBrush"),
            "V" or "COP" => Res("LimeDarkBrush"),
            "OBJ" or "OBJ2" => Res("PurpleBrush"),
            "PRED" => Res("LimeDarkBrush"),
            "COMP" => Res("CoralBrush"),
            "QW" => Res("SkyBrush"),
            "FRAG" => Res("CoralBrush"),
            _ => Res("MutedBrush")
        };
    }

    private void RenderTokens(SyntaxReport report)
    {
        TokenSection.Visibility = Visibility.Visible;
        TokenStrip.Children.Clear();

        // 整句先用和练习页、学习卡同一套词泡泡画一遍：
        // 每个词一个泡泡（上词性 / 下中文），从句自动加括号
        BubbleStrip.Children.Clear();
        BubbleClauses.Children.Clear();
        if (!string.IsNullOrWhiteSpace(_lastSentence))
        {
            WrapPanel line = SentenceBubbles.Build(_lastSentence, null, BubbleStyle.Primary);
            foreach (UIElement child in line.Children.Cast<UIElement>().ToList())
            {
                line.Children.Remove(child);
                BubbleStrip.Children.Add(child);
            }
            FrameworkElement? notes = SentenceBubbles.BuildClauseNotes(report, BubbleStyle.Primary);
            if (notes != null) BubbleClauses.Children.Add(notes);
        }

        TokenHint.Text = $"{report.Tokens.Count} 个词　·　{report.SummaryLine}"
                         + "　·　颜色：主语=蓝 / 谓语=粉 / 宾语=橙 / 表语=青 / 状语=紫 / 引导词=紫（括号）";

        foreach (SyntaxToken token in report.Tokens)
        {
            Brush color = SlotBrush(token);
            var card = new Border
            {
                BorderBrush = color,
                BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(10),
                Background = Res("CardBrush"),
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(0, 0, 8, 8),
                MinWidth = 72
            };

            var stack = new StackPanel();
            stack.Children.Add(new TextBlock
            {
                Text = token.Text,
                FontSize = 16.5,
                FontWeight = FontWeights.Bold,
                Foreground = Res("InkBrush")
            });
            stack.Children.Add(new TextBlock
            {
                Text = token.Role,
                FontSize = 11,
                Foreground = color,
                Margin = new Thickness(0, 3, 0, 0),
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 150
            });
            stack.Children.Add(new TextBlock
            {
                Text = (SentenceBubbles.PosCn(token.Pos) is { Length: > 0 } cn ? cn : token.Pos)
                       + (token.Status == TokenStatus.Matched ? "" : " · " + token.StatusText),
                FontSize = 10,
                Foreground = Res("MutedBrush"),
                Margin = new Thickness(0, 2, 0, 0),
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 150
            });

            string zh = SentenceBubbles.ShortZh(token);
            if (zh.Length > 0)
                stack.Children.Add(new TextBlock
                {
                    Text = zh,
                    FontSize = 12.5,
                    Foreground = Res("InkBrush"),
                    Margin = new Thickness(0, 2, 0, 0),
                    TextWrapping = TextWrapping.Wrap,
                    MaxWidth = 150
                });

            card.Child = stack;
            card.ToolTip = BuildTooltip(token);
            TokenStrip.Children.Add(card);
        }
    }

    private static string BuildTooltip(SyntaxToken token)
    {
        var lines = new List<string>
        {
            $"原文：{token.Text}",
            $"词元：{token.Lemma}",
            $"词性：{token.Pos}（候选 {string.Join(" / ", token.Candidates)}）",
            $"成分：{token.Role}",
            $"来源：{token.Source}"
        };
        if (!string.IsNullOrWhiteSpace(token.Phonetic)) lines.Add($"音标：{token.Phonetic}");
        if (!string.IsNullOrWhiteSpace(token.Meaning)) lines.Add($"释义：{token.Meaning}");
        return string.Join("\n", lines);
    }

    private void RenderDetail(SyntaxReport report)
    {
        DetailSection.Visibility = Visibility.Visible;
        DetailList.Children.Clear();
        DetailList.Children.Add(BuildDetailRow("词", "词典条目", "句法成分", "状态", isHeader: true));

        foreach (SyntaxToken token in report.Tokens)
        {
            string entry = token.Source == "推断（未收录）"
                ? "（未收录）"
                : $"{token.Lemma}{(string.IsNullOrWhiteSpace(token.Phonetic) ? "" : "  " + token.Phonetic)}"
                  + (string.IsNullOrWhiteSpace(token.Meaning) ? "" : "　" + token.Meaning);
            DetailList.Children.Add(BuildDetailRow(token.Text, entry, token.Role, token.StatusText));
        }
    }

    private UIElement BuildDetailRow(string word, string entry, string role, string status, bool isHeader = false)
    {
        var grid = new Grid { Margin = new Thickness(16, 0, 16, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });

        void Add(string text, int column, Brush brush, bool bold = false)
        {
            var block = new TextBlock
            {
                Text = text,
                Foreground = brush,
                FontSize = isHeader ? 11 : 12.5,
                FontWeight = bold || isHeader ? FontWeights.Bold : FontWeights.Normal,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, isHeader ? 12 : 9, 12, isHeader ? 6 : 9),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(block, column);
            grid.Children.Add(block);
        }

        Brush main = isHeader ? Res("MutedBrush") : Res("InkBrush");
        Brush statusBrush = status switch
        {
            "已匹配" => Res("SuccessBrush"),
            "词典未收录" => Res("CoralBrush"),
            "词性歧义" => Res("YellowBrush"),
            _ => Res("MutedBrush")
        };

        Add(word, 0, main, bold: true);
        Add(entry, 1, isHeader ? main : Res("MutedBrush"));
        Add(role, 2, isHeader ? main : Res("LimeDarkBrush"));
        Add(status, 3, isHeader ? main : statusBrush);

        var wrapper = new StackPanel();
        wrapper.Children.Add(grid);
        if (!isHeader)
            wrapper.Children.Add(new Border
            {
                Height = 1,
                Background = Res("SoftBrush"),
                Margin = new Thickness(16, 0, 16, 0)
            });
        return wrapper;
    }

    private void RenderRules(SyntaxReport report)
    {
        RuleSection.Visibility = Visibility.Visible;
        RuleList.Children.Clear();

        if (report.RuleHits.Count == 0)
        {
            RuleList.Children.Add(new TextBlock
            {
                Text = "没有规则被触发——这句话超出了当前规则库的覆盖范围。",
                Foreground = Res("MutedBrush"),
                TextWrapping = TextWrapping.Wrap
            });
            return;
        }

        foreach (RuleHit hit in report.RuleHits)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 9) };

            Brush badge = hit.Kind switch
            {
                "结构匹配" => Res("LimeDarkBrush"),
                "词性标注" => Res("SkyBrush"),
                _ => Res("MutedBrush")
            };

            row.Children.Add(new Border
            {
                Background = badge,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 3, 8, 3),
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 1, 10, 0),
                Child = new TextBlock
                {
                    Text = hit.Kind,
                    FontSize = 10,
                    Foreground = Brushes.White,
                    FontWeight = FontWeights.Bold
                }
            });

            var text = new StackPanel();
            text.Children.Add(new TextBlock
            {
                Text = hit.Name + (hit.Span.Length > 0 ? "　" + hit.Span : ""),
                FontSize = 12.5,
                FontWeight = FontWeights.Bold,
                Foreground = Res("InkBrush"),
                TextWrapping = TextWrapping.Wrap
            });
            if (hit.Detail.Length > 0)
                text.Children.Add(new TextBlock
                {
                    Text = hit.Detail + "　[" + hit.Id + "]",
                    FontSize = 11,
                    Foreground = Res("MutedBrush"),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 0, 0)
                });
            row.Children.Add(text);
            RuleList.Children.Add(row);
        }
    }

    private void RenderIssues(SyntaxReport report)
    {
        IssueList.Children.Clear();
        var realIssues = report.Issues
            .Where(i => i.Kind != "句型未命中" || report.PatternId.Length == 0 || report.PatternId.StartsWith("no-"))
            .ToList();

        if (realIssues.Count == 0)
        {
            IssueSection.Visibility = Visibility.Collapsed;
            return;
        }

        IssueSection.Visibility = Visibility.Visible;
        IssueCountText.Text = $"{realIssues.Count} 处";

        foreach (SyntaxIssue issue in report.Issues)
        {
            Brush color = issue.Kind switch
            {
                "未匹配" => Res("CoralBrush"),
                "歧义" => Res("YellowBrush"),
                _ => Res("MutedBrush")
            };

            var box = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            var head = new StackPanel { Orientation = Orientation.Horizontal };
            head.Children.Add(new Border
            {
                Background = color,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 3, 8, 3),
                Margin = new Thickness(0, 0, 10, 0),
                Child = new TextBlock
                {
                    Text = issue.Kind,
                    FontSize = 10,
                    Foreground = Brushes.White,
                    FontWeight = FontWeights.Bold
                }
            });
            head.Children.Add(new TextBlock
            {
                Text = issue.Text,
                FontSize = 12.5,
                FontWeight = FontWeights.Bold,
                Foreground = Res("InkBrush"),
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            });
            box.Children.Add(head);
            box.Children.Add(new TextBlock
            {
                Text = issue.Advice,
                FontSize = 11.5,
                Foreground = Res("MutedBrush"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            });
            IssueList.Children.Add(box);
        }

        bool hasUnmatched = report.Tokens.Any(t => t.Status == TokenStatus.Unmatched);
        TemplateHint.Text = hasUnmatched
            ? "导出的模板只包含未收录的词，补上词性（p）和释义（z）后导入即可精确匹配。"
            : "当前没有未收录的词。若想改句型判定，请编辑 rules.json 的 patterns。";
    }
}
