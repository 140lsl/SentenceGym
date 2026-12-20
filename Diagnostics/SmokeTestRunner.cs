using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SentenceGym.Services;
using SentenceGym.Views;

namespace SentenceGym.Diagnostics;

/// <summary>
/// Debug-only in-process smoke runner. It drives the real WPF window through
/// real routed click events, writes a pass/fail report and captures screenshots.
/// The runner refuses to touch a data directory that was not supplied through
/// SENTENCEGYM_DATA_DIR, so an ordinary app launch can never become a test run.
/// </summary>
internal sealed class SmokeTestRunner
{
    private readonly MainWindow _shell;
    private readonly List<CheckResult> _results = new();
    private readonly string _outDir;
    private readonly string _logPath;
    private readonly string _reportPath;
    private readonly DateTime _startedAt = DateTime.Now;
    private string _dataRoot = "";
    private int _passed;
    private int _failed;
    private int _skipped;

    private enum Outcome { Pass, Fail, Skip }

    private sealed record CheckResult(string Name, Outcome Outcome, string Detail);

    private sealed class SmokeAssertException : Exception
    {
        public SmokeAssertException(string message) : base(message) { }
    }

    private sealed class SmokeSkipException : Exception
    {
        public SmokeSkipException(string message) : base(message) { }
    }

    public SmokeTestRunner(MainWindow shell)
    {
        _shell = shell;
        string? configuredOut = Environment.GetEnvironmentVariable("SENTENCEGYM_SMOKE_OUT");
        if (string.IsNullOrWhiteSpace(configuredOut))
        {
            configuredOut = Path.Combine(
                Path.GetTempPath(), "SentenceGym-Smoke", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        }
        _outDir = Path.GetFullPath(configuredOut);
        _logPath = Path.Combine(_outDir, "run.log");
        _reportPath = Path.Combine(_outDir, "report.md");
    }

    public async Task<int> RunAsync()
    {
        Directory.CreateDirectory(_outDir);
        File.WriteAllText(_logPath,
            $"SentenceGym smoke test{Environment.NewLine}" +
            $"started: {_startedAt:yyyy-MM-dd HH:mm:ss}{Environment.NewLine}" +
            $"output: {_outDir}{Environment.NewLine}{Environment.NewLine}",
            Encoding.UTF8);

        try
        {
            if (!await Step("测试数据隔离", CheckIsolationAsync))
                return Complete();

            await Wait(800);
            await Step("窗口与侧栏", CheckShellAsync);
            await Step("内容 · 聊天课与聊天线", CheckChatContentAsync);
            await Step("内容 · 全部课程 300 句", CheckDeckVolumeAsync);
            await Step("内容 · 语法微课 12 节", CheckGrammarContentAsync);
            await TestAllPagesAsync();
            await TestPronunciationAsync();
            await TestGrammarAsync();
            await TestGrammarGymAsync();
            await TestGrammarGymReviewAsync();
            await TestGrammarSpeakAsync();
            await TestGrammarEntryAsync();
            await TestPairGroupsAsync();
            await TestCourseSearchAsync();
            await TestPriorityCourseAsync();
            await TestTopEdgeAsync();
            await TestPracticeAsync();
            await TestLearningModesAsync();
            await TestCourseEntryAsync();
            await TestChatEntryAsync();
            await TestSyntaxAsync();
            await TestNewsAsync();
            await TestVocabAsync();
            await TestWordListAsync();
            await TestStatsAsync();
            await TestSettingsAsync();
            await TestImportAsync();
            await TestWorkspaceExtrasAsync();
            await TestAiTutorAsync();
            await Step("状态持久化", CheckPersistenceAsync);
        }
        catch (Exception ex)
        {
            Fail("冒烟测试整体异常", Describe(ex));
            TryCapture("FATAL");
        }

        return Complete();
    }

    // ------------------------------------------------------------ 总流程

    private Task CheckIsolationAsync()
    {
        string? configuredRoot = Environment.GetEnvironmentVariable("SENTENCEGYM_DATA_DIR");
        Require(!string.IsNullOrWhiteSpace(configuredRoot),
            "没有设置 SENTENCEGYM_DATA_DIR，拒绝运行，避免写入正式学习数据。");

        _dataRoot = Path.GetFullPath(configuredRoot!)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string statePath = Path.GetFullPath(DataStore.DataFilePath);
        string rootWithSeparator = _dataRoot + Path.DirectorySeparatorChar;
        Require(statePath.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase),
            $"实际 state.json 不在测试目录：{statePath}（测试根：{_dataRoot}）");

        Log($"隔离目录：{_dataRoot}");
        Log($"状态文件：{statePath}");
        return Task.CompletedTask;
    }

    private Task CheckShellAsync()
    {
        _shell.UpdateLayout();
        Require(_shell.IsVisible, "主窗口不可见。");
        Require(_shell.ActualWidth > 800 && _shell.ActualHeight > 500,
            $"主窗口尺寸异常：{_shell.ActualWidth:0}x{_shell.ActualHeight:0}。");

        FrameworkElement? navPanel = Find<Panel>("NavPanel");
        Require(navPanel != null, "找不到侧栏 NavPanel。");
        List<string> tags = Descendants(navPanel!)
            .OfType<RadioButton>()
            .Select(radio => radio.Tag)
            .OfType<string>()
            .Where(tag => tag.Length > 0)
            .ToList();
        Require(tags.Count == 12, $"侧栏应有 12 项，实际 {tags.Count} 项：{string.Join(", ", tags)}。");
        foreach (string expected in new[]
                 {
                     "home", "course", "pronunciation", "courses", "vocab", "wordlist", "review",
                     "stats", "ai", "syntax", "grammar", "settings"
                 })
        {
            Require(tags.Contains(expected), $"侧栏缺少导航项 {expected}。");
        }

        string title = Find<TextBlock>("PageTitleText")?.Text.Trim() ?? "";
        Require(title.Length > 0, "页头标题为空。");

        TextBlock xpRule = Find<TextBlock>("SidebarXpRule")
                           ?? throw new SmokeAssertException("找不到 SidebarXpRule。");
        Require(xpRule.Text.Contains("升 Lv."), $"经验条没有显示升级差额：{xpRule.Text}");
        ProgressBar xpBar = Find<ProgressBar>("SidebarXpBar")
                            ?? throw new SmokeAssertException("找不到 SidebarXpBar。");
        Require(xpBar.Value >= 0, "经验条数值异常。");

        ContentControl pageCard = Find<ContentControl>("PageCard")
                                  ?? throw new SmokeAssertException("找不到页面卡片 PageCard。");
        Require(pageCard.Style == (Style)_shell.FindResource("CardShadow"),
            "普通模块没有装进卡片外框。");
        Capture("01-shell");
        return Task.CompletedTask;
    }

    private Task CheckChatContentAsync()
    {
        string[] ids =
        {
            "chat-01-hello", "chat-02-needs", "chat-03-smalltalk", "chat-04-repair", "chat-05-life"
        };
        foreach (string id in ids)
        {
            Deck? deck = DataStore.AllDecks.FirstOrDefault(d => d.Id == id);
            Require(deck != null, $"找不到聊天课 {id}。");
            Require(deck!.Sentences.Count == 300, $"{deck.Title} 应有 300 句，实际 {deck.Sentences.Count} 句。");
            Require(deck.Sentences.All(s => s.Words.Count > 0), $"{deck.Title} 有句子缺少词卡。");
            Require(deck.Sentences.All(s => s.Words.All(w =>
                !string.IsNullOrWhiteSpace(w.Text) &&
                !string.IsNullOrWhiteSpace(w.Phonetic) &&
                !string.IsNullOrWhiteSpace(w.Meaning))),
                $"{deck.Title} 有词卡缺音标、词性或释义。");
        }

        Deck? path = DataStore.AllDecks.FirstOrDefault(d => d.Id == "chat-path");
        Require(path != null, "没有生成聊天主线 chat-path。");
        Require(path!.Sentences.Count == 300, $"聊天主线应有 300 句，实际 {path.Sentences.Count} 句。");
        Deck? chat01 = DataStore.AllDecks.FirstOrDefault(d => d.Id == "chat-01-hello");
        Require(chat01 != null, "找不到聊天 01。");
        // 句子 Id 已按英文文本统一，不能再靠 Id 前缀判断；改为核对开头两句是否来自聊天 01。
        Require(path.Sentences.Take(2).Select(s => s.English)
                .SequenceEqual(chat01!.Sentences.Take(2).Select(s => s.English), StringComparer.Ordinal),
            "聊天主线开头应来自聊天 01。");
        return Task.CompletedTask;
    }

    private Task CheckDeckVolumeAsync()
    {
        List<Deck> decks = DataStore.AllDecks.Where(d => !d.IsCustom).ToList();
        Require(decks.Count >= 50, $"课程与主线只剩 {decks.Count} 门，预期至少 50 门。");

        var shortDecks = decks.Where(d => d.Sentences.Count < 300)
            .Select(d => $"{d.Title}({d.Sentences.Count})")
            .ToList();
        Require(shortDecks.Count == 0,
            $"还有 {shortDecks.Count} 门课不足 300 句：{string.Join("、", shortDecks)}。");

        foreach (Deck deck in decks)
        {
            var duplicate = deck.Sentences
                .GroupBy(s => s.English.Trim().ToLowerInvariant())
                .FirstOrDefault(g => g.Count() > 1);
            Require(duplicate == null,
                $"{deck.Title} 有重复句：{duplicate?.Key}");
            Require(deck.Sentences.All(s => s.Words.Count > 0),
                $"{deck.Title} 有句子没有词卡。");
            SentenceItem? missing = deck.Sentences.FirstOrDefault(s => s.Words.Any(w =>
                string.IsNullOrWhiteSpace(w.Text) ||
                string.IsNullOrWhiteSpace(w.Phonetic) ||
                string.IsNullOrWhiteSpace(w.Meaning)));
            Require(missing == null,
                $"{deck.Title} 的词卡不完整：{missing?.English}");
        }
        return Task.CompletedTask;
    }

    private Task CheckGrammarContentAsync()
    {
        IReadOnlyList<GrammarLesson> lessons = GrammarStore.Lessons;
        Require(lessons.Count == 12, $"语法微课应有 12 节，实际 {lessons.Count}。");
        Require(lessons.Sum(lesson => lesson.Examples.Count) == 36,
            $"语法微课例句应有 36 个，实际 {lessons.Sum(lesson => lesson.Examples.Count)}。");
        Require(lessons.Sum(lesson => lesson.Checks.Count) == 36,
            $"语法微课检查应有 36 道，实际 {lessons.Sum(lesson => lesson.Checks.Count)}。");
        Require(lessons.Select(lesson => lesson.Id).Distinct().Count() == 12, "语法微课 Id 有重复。");
        Require(lessons.Select(lesson => lesson.Number).Distinct().Count() == 12, "语法微课编号有重复。");
        foreach (GrammarLesson lesson in lessons)
        {
            Require(lesson.Title.Length > 0 && lesson.Focus.Length > 0 && lesson.Rule.Length > 0,
                $"语法微课 {lesson.Id} 标题 / 重点 / 规则不完整。");
            Require(lesson.Hook.Length > 0 && lesson.Outcome.Length > 0 && lesson.Mnemonic.Length > 0,
                $"{lesson.Title} 缺场景钩子 / 学完能做到 / 记忆句。");
            Require(lesson.Steps.Count == 3, $"{lesson.Title} 应有 3 步拆解，实际 {lesson.Steps.Count}。");
            Require(lesson.Contrast is { Wrong.Length: > 0, Right.Length: > 0, Why.Length: > 0 },
                $"{lesson.Title} 的正误对比不完整。");
            Require(lesson.DrillPrompt.Length > 0 && lesson.DrillModel.Length > 0,
                $"{lesson.Title} 缺造句挑战。");
            Require(lesson.Examples.Count == 3, $"{lesson.Title} 应有 3 个例句，实际 {lesson.Examples.Count}。");
            Require(lesson.Checks.Count == 3, $"{lesson.Title} 应有 3 道检查，实际 {lesson.Checks.Count}。");
            foreach (GrammarExample example in lesson.Examples)
            {
                Require(example.English.Length > 0 && example.Chinese.Length > 0,
                    $"{lesson.Title} 有例句缺英文或中文。");
                Require(example.Note.Length > 0, $"{lesson.Title} 有例句缺拆句提示。");
                Require(example.Parts.Count >= 2, $"{lesson.Title} 的例句成分不足 2 个。");
            }
            foreach (GrammarCheck check in lesson.Checks)
            {
                Require(check.Options.Count == 3, $"{lesson.Title} 有一道检查不是 3 个选项。");
                Require(check.AnswerIndex >= 0 && check.AnswerIndex < check.Options.Count,
                    $"{lesson.Title} 有一道检查答案越界。");
                Require(check.Explain.Length > 0, $"{lesson.Title} 有一道检查没有解释。");
            }
        }

        Require(GrammarDrillBank.Count >= 300,
            $"语法刷题题库应有 300+ 道，实际 {GrammarDrillBank.Count}。");
        Require(GrammarDrillBank.GentleCount >= 60,
            $"语法刷题无痛题应有 60+ 道，实际 {GrammarDrillBank.GentleCount}。");
        foreach (GrammarDrillItem item in GrammarDrillBank.Items)
        {
            Require(item.Options.Count == 3, $"语法刷题 {item.Id} 不是 3 个选项。");
            Require(item.AnswerIndex >= 0 && item.AnswerIndex < item.Options.Count,
                $"语法刷题 {item.Id} 答案越界。");
            Require(item.Options.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 3,
                $"语法刷题 {item.Id} 选项重复。");
            Require(item.Prompt.Length > 0 && item.Explain.Length > 0,
                $"语法刷题 {item.Id} 缺题干或解释。");
            Require(item.Sentence.Length > 0 || item.Prompt.Length >= 8,
                $"语法刷题 {item.Id} 既没有句子也没有完整题干。");
        }
        return Task.CompletedTask;
    }

    private async Task TestCourseSearchAsync()
    {
        await Step("课程库 · 搜索课程与句子", async () =>
        {
            Go("courses");
            await Wait(500);

            TextBox search = FindInPage<TextBox>("SearchBox")
                             ?? throw new SmokeAssertException("课程库没有 SearchBox。");
            ItemsControl systemList = FindInPage<ItemsControl>("SystemDeckList")
                                      ?? throw new SmokeAssertException("找不到 SystemDeckList。");
            int before = systemList.Items.Count;

            RadioButton filterAll = FindInPage<RadioButton>("FilterAll")
                                    ?? throw new SmokeAssertException("课程库没有 FilterAll。");
            RadioButton filterDone = FindInPage<RadioButton>("FilterDone")
                                     ?? throw new SmokeAssertException("课程库没有 FilterDone。");
            Require(filterAll.IsChecked == true, "课程库默认筛选不是「全部」。");
            Require(TextOf(filterAll.Content).Contains("全部"),
                $"全部筛选没有显示数量：{TextOf(filterAll.Content)}");
            int expectedDone = DataStore.AllDecks
                .Where(deck => !deck.IsCustom)
                .Count(deck =>
                {
                    var progress = DataStore.GetDeckProgress(deck);
                    return progress.Total > 0 && progress.Learned >= progress.Total;
                });
            ClickRadio(filterDone);
            await Wait(450);
            Require(systemList.Items.Count == expectedDone,
                $"「已完成」筛选数量不对：{systemList.Items.Count} / {expectedDone}。");
            ClickRadio(filterAll);
            await Wait(450);
            Require(systemList.Items.Count == before,
                $"回到「全部」后课程数量没有恢复：{systemList.Items.Count} / {before}。");

            search.Text = "轻松入门 01";
            await Wait(450);
            Require(systemList.Items.Count == 1,
                $"搜索「轻松入门 01」应只剩 1 门课，实际 {systemList.Items.Count}。");

            Deck easy = DataStore.AllDecks.First(deck => deck.Id == "easy-01");
            SentenceItem hitSentence = easy.Sentences[0];
            search.Text = hitSentence.English;
            await Wait(450);
            DeckCardItem? hitCard = systemList.Items.OfType<DeckCardItem>()
                .FirstOrDefault(card => card.Deck.Id == easy.Id);
            Require(hitCard != null, $"搜句子「{hitSentence.English}」时没有找到 easy-01 卡片。");
            Require(hitCard!.MatchedSentence?.Id == hitSentence.Id,
                "搜句子后卡片没有记录命中的句子。");
            Require(hitCard.ActionLabel == "练这一句",
                $"搜到句子后按钮应变成「练这一句」，实际是「{hitCard.ActionLabel}」。");
            Require(hitCard.MatchPreview.Contains("命中"),
                $"命中句预览格式不对：{hitCard.MatchPreview}");
            Capture("04b-course-search-hit");

            Button hitButton = FindVisibleButton("练这一句")
                               ?? throw new SmokeAssertException("搜索结果里没有「练这一句」按钮。");
            Click(hitButton);
            await Wait(700);
            Require(Host.Content is PracticeView,
                $"点「练这一句」后是 {TypeName(Host.Content)}，不是练习页。");

            Go("courses");
            await Wait(450);
            search = FindInPage<TextBox>("SearchBox")
                     ?? throw new SmokeAssertException("返回课程库后没有 SearchBox。");
            systemList = FindInPage<ItemsControl>("SystemDeckList")
                         ?? throw new SmokeAssertException("返回课程库后找不到 SystemDeckList。");

            search.Text = "zzzz-no-such-course";
            await Wait(450);
            TextBlock empty = FindInPage<TextBlock>("SearchEmptyText")
                              ?? throw new SmokeAssertException("找不到 SearchEmptyText。");
            Require(empty.Visibility == Visibility.Visible, "没有匹配结果时没有显示空状态。");

            search.Text = "";
            await Wait(450);
            Require(systemList.Items.Count == before,
                $"清空搜索后课程数量没有恢复：{systemList.Items.Count} / {before}。");
        });
    }

    private async Task TestPriorityCourseAsync()
    {
        await Step("首页 · 1000 词优先推荐", async () =>
        {
            Go("home");
            await Wait(500);
            Require(Host.Content is DashboardView, $"首页类型错误：{TypeName(Host.Content)}。");
            TextBlock title = FindInPage<TextBlock>("PriorityCourseTitle")
                              ?? throw new SmokeAssertException("首页没有 1000 词推荐标题。");
            Require(title.Text.Contains("1000 词"), $"推荐标题里没有 1000 词：{title.Text}");
            TextBlock progress = FindInPage<TextBlock>("PriorityCourseProgressText")
                                 ?? throw new SmokeAssertException("首页没有 1000 词进度。");
            Require(progress.Text.Contains("课") && progress.Text.Contains("词"),
                $"1000 词进度格式不对：{progress.Text}");
            Capture("02b-home-priority");

            Button button = FindVisibleButton("去学 1000 词")
                            ?? FindVisibleButton("继续 1000 词")
                            ?? FindVisibleButton("复习 1000 词")
                            ?? throw new SmokeAssertException("首页没有 1000 词入口按钮。");
            Click(button);
            await Wait(700);
            Require(Host.Content is CourseView,
                $"点 1000 词推荐后是 {TypeName(Host.Content)}，不是课程页。");
            Require(_shell.CourseTrack == SentenceGym.CourseTrack.Starter,
                $"1000 词入口没有切到入门轨道，当前是 {_shell.CourseTrack}。");
            Capture("03b-course-1000");

            Go("home");
            await Wait(400);
        });
    }

    private async Task TestAllPagesAsync()
    {
        var pages = new (string Page, Type Type, string Title, string Shot)[]
        {
            ("home", typeof(DashboardView), "今日练习", "02-home"),
            ("course", typeof(CourseView), "课程", "03-course"),
            ("pronunciation", typeof(PronunciationView), "发音专项", "21-pronunciation"),
            ("courses", typeof(CoursesView), "课程库", "04-courses"),
            ("vocab", typeof(VocabView), "背单词", "05-vocab"),
            ("wordlist", typeof(WordListView), "词表", "06-wordlist"),
            ("review", typeof(ReviewView), "间隔复习", "07-review"),
            ("import", typeof(ImportView), "自定义内容", "08-import"),
            ("stats", typeof(StatsView), "学习数据", "09-stats"),
            ("syntax", typeof(SyntaxView), "成分分析", "10-syntax"),
            ("grammar", typeof(GrammarView), "语法微课", "22-grammar"),
            ("chunks", typeof(ChunkView), "句块拆解", "11-chunks"),
            ("lab", typeof(WordLabView), "自由练习", "12-lab"),
            ("settings", typeof(SettingsView), "设置", "13-settings"),
            ("ai", typeof(AiTutorView), "AI 语法老师", "14-ai"),
        };

        foreach ((string page, Type type, string title, string shot) in pages)
        {
            await Step($"页面 · {title}", async () =>
            {
                Go(page);
                await Wait(550);
                Require(Host.Content != null, $"{title} 页面内容为空。");
                Require(Host.Content!.GetType() == type,
                    $"{title} 页面类型是 {Host.Content.GetType().Name}，预期 {type.Name}。");
                string actualTitle = Find<TextBlock>("PageTitleText")?.Text.Trim() ?? "";
                Require(actualTitle == title, $"页头是「{actualTitle}」，预期「{title}」。");
                Capture(shot);
            });
        }
    }

    private async Task TestTopEdgeAsync()
    {
        await Step("首页 · 顶部模糊过渡", async () =>
        {
            Go("home");
            await Wait(500);
            Require(Host.Content is DashboardView, $"首页类型错误：{TypeName(Host.Content)}。");
            ScrollViewer? scroll = Descendants((DependencyObject)Host.Content!)
                .OfType<ScrollViewer>()
                .Where(view => view.IsVisible && view.VerticalScrollBarVisibility != ScrollBarVisibility.Disabled)
                .OrderByDescending(view => view.ViewportHeight * Math.Max(1.0, view.ScrollableHeight))
                .FirstOrDefault();
            Require(scroll != null, "首页没有可滚动的主 ScrollViewer。");
            if (scroll!.ScrollableHeight < 40)
                throw new SmokeSkipException("首页当前内容不足一屏，无法制造滚动。");

            scroll.ScrollToVerticalOffset(Math.Min(280, scroll.ScrollableHeight));
            await Wait(500);
            Border blur = Find<Border>("PageTopBlur")
                          ?? throw new SmokeAssertException("找不到 PageTopBlur。");
            Border fade = Find<Border>("PageTopFade")
                          ?? throw new SmokeAssertException("找不到 PageTopFade。");
            Require(blur.Opacity > 0.5,
                $"滚动后顶部虚化层没有出现，Opacity={blur.Opacity:0.00}。");
            Require(fade.Opacity > 0.5,
                $"滚动后顶部纸色过渡层没有出现，Opacity={fade.Opacity:0.00}。");
            Capture("02b-home-scroll-blur");

            scroll.ScrollToTop();
            await Wait(400);
            Require(blur.Opacity < 0.05 && fade.Opacity < 0.05,
                $"回到顶部后过渡层没有收起，Blur={blur.Opacity:0.00}，Fade={fade.Opacity:0.00}。");
        });
    }

    private async Task TestPronunciationAsync()
    {
        await Step("发音专项 · 课程卡与筛选", async () =>
        {
            Go("pronunciation");
            await Wait(650);
            Require(Host.Content is PronunciationView,
                $"发音专项页面类型错误：{TypeName(Host.Content)}。");
            ItemsControl lessons = FindInPage<ItemsControl>("LessonList")
                ?? throw new SmokeAssertException("发音专项没有 LessonList。");
            Require(lessons.Items.Count == 20, $"发音专项应有 20 节课，实际 {lessons.Items.Count}。");
            TextBlock hero = FindInPage<TextBlock>("HeroCompletedText")
                ?? throw new SmokeAssertException("发音专项没有完成数。");
            Require(hero.Text.Trim() == "0", $"隔离数据里发音完成数应为 0，实际 {hero.Text}。");
            RadioButton vowel = FindInPage<RadioButton>("FilterVowel")
                ?? throw new SmokeAssertException("发音专项没有元音筛选。");
            ClickRadio(vowel);
            await Wait(350);
            Require(lessons.Items.Count == 4, $"元音筛选应有 4 节，实际 {lessons.Items.Count}。");
            ClickRadio(FindInPage<RadioButton>("FilterAll")!);
            await Wait(350);
            Capture("21-pronunciation");
        });

        await Step("发音专项 · 听辨与跟读", async () =>
        {
            ItemsControl lessons = FindInPage<ItemsControl>("LessonList")
                ?? throw new SmokeAssertException("发音专项列表不存在。");
            Button first = Descendants(lessons).OfType<Button>()
                .FirstOrDefault(button => button.IsVisible && button.IsEnabled)
                ?? throw new SmokeAssertException("发音专项没有可点的第一节按钮。");
            Click(first);
            await Wait(500);
            Border practice = FindInPage<Border>("PracticePanel")
                ?? throw new SmokeAssertException("发音专项没有 PracticePanel。");
            Require(practice.Visibility == Visibility.Visible, "点课后没有进入发音练习。");
            StackPanel quiz = FindInPage<StackPanel>("QuizPanel")
                ?? throw new SmokeAssertException("发音专项没有听辨面板。");
            Require(quiz.Visibility == Visibility.Visible, "第一节应先进听辨。");
            Capture("21b-pronunciation-quiz");

            Button? play = FindInPage<Button>("QuizPlayButton");
            if (play != null) Click(play);
            await Wait(300);
            Button optionA = FindInPage<Button>("OptionAButton")
                ?? throw new SmokeAssertException("发音专项没有 A 选项。");
            Click(optionA);
            await Wait(300);
            TextBlock feedback = FindInPage<TextBlock>("QuizFeedback")
                ?? throw new SmokeAssertException("发音专项没有答题反馈。");
            Require(feedback.Text.Length > 0, "选了 A 之后没有答题反馈。");
            Capture("21c-pronunciation-feedback");

            for (int i = 0; i < 4; i++)
            {
                Button? next = FindInPage<Button>("QuizNextButton");
                if (next == null || next.Visibility != Visibility.Visible)
                    throw new SmokeAssertException($"第 {i + 1} 次听辨后没有继续按钮。");
                Click(next);
                await Wait(280);
                if (i < 3)
                {
                    if (FindInPage<StackPanel>("QuizPanel")?.Visibility != Visibility.Visible)
                        throw new SmokeAssertException($"第 {i + 2} 次听辨没有显示。");
                    Click(FindInPage<Button>("OptionAButton")!);
                    await Wait(250);
                }
            }
            Require(FindInPage<StackPanel>("RepeatPanel")?.Visibility == Visibility.Visible,
                "四组听辨之后没有进入跟读。");
            Capture("21d-pronunciation-repeat");

            for (int i = 0; i < 4; i++)
            {
                Button? repeatDone = FindInPage<Button>("RepeatDoneButton");
                if (repeatDone == null || repeatDone.Visibility != Visibility.Visible)
                    throw new SmokeAssertException($"第 {i + 1} 组跟读没有完成按钮。");
                Click(repeatDone);
                await Wait(220);
            }

            Require(FindInPage<StackPanel>("SentencePanel")?.Visibility == Visibility.Visible,
                "四组跟读之后没有进入句子。");
            Capture("21e-pronunciation-sentence");
            Button? normal = FindInPage<Button>("SentencePlayButton");
            if (normal != null) Click(normal);
            await Wait(200);
            Button? slow = FindInPage<Button>("SentenceSlowButton");
            if (slow != null) Click(slow);
            await Wait(250);

            for (int i = 0; i < 2; i++)
            {
                Button? sentenceDone = FindInPage<Button>("SentenceDoneButton");
                if (sentenceDone == null || sentenceDone.Visibility != Visibility.Visible)
                    throw new SmokeAssertException($"第 {i + 1} 句没有跟读完成按钮。");
                Click(sentenceDone);
                await Wait(250);
            }

            Require(FindInPage<StackPanel>("FinishPanel")?.Visibility == Visibility.Visible,
                "句练完之后没有进入完成结算。");
            TextBlock summary = FindInPage<TextBlock>("FinishSummary")
                ?? throw new SmokeAssertException("发音完成页没有结算文案。");
            Require(summary.Text.Contains("跟读和句子都完成"), $"发音结算文案不完整：{summary.Text}");
            Capture("21f-pronunciation-finish");

            Button back = FindVisibleButton("← 返回发音专项")
                ?? throw new SmokeAssertException("发音专项没有返回按钮。");
            Click(back);
            await Wait(400);
            Require(FindInPage<StackPanel>("BrowserPanel")?.Visibility == Visibility.Visible,
                "返回后没有回到发音专项列表。");
            Require(FindInPage<Border>("PracticePanel")?.Visibility == Visibility.Collapsed,
                "返回后练习面板没有收起。");
            TextBlock hero = FindInPage<TextBlock>("HeroCompletedText")
                ?? throw new SmokeAssertException("返回列表后没有完成数。");
            Require(hero.Text.Trim() == "1", $"完成一节后完成数应为 1，实际 {hero.Text}。");
        });
    }
    private async Task TestPracticeAsync()
    {
        await Step("练习 · 首页进入并退出", async () =>
        {
            Go("home");
            await Wait(450);
            Button start = FindVisibleButton("继续主线") ?? FindVisibleButton("开始练习")
                           ?? throw new SmokeAssertException("首页没有可用的「开始练习」。");
            Click(start);
            await Wait(900);
            Require(Host.Content is PracticeView,
                $"点击首页开始练习后是 {TypeName(Host.Content)}，不是练习页。");
            PracticeView practice = (PracticeView)Host.Content!;
            string progress = FindInPage<TextBlock>("ProgressLabel")?.Text ?? "";
            Require(progress.Contains("1/"), $"练习进度没有从第一题开始：{progress}");
            Capture("15-practice-input");

            Button exit = FindVisibleButtonByToolTip("退出练习")
                          ?? throw new SmokeAssertException("练习页没有「退出练习」按钮。");
            Click(exit);
            await Wait(800);
            Require(Host.Content is DashboardView,
                $"未答题退出后没有回到首页，实际是 {TypeName(Host.Content)}。");
        });

        await Step("练习 · 答案与下一题", async () =>
        {
            Go("home");
            await Wait(450);
            Button start = FindVisibleButton("继续主线") ?? FindVisibleButton("开始练习")
                           ?? throw new SmokeAssertException("首页没有可用的「开始练习」。");
            Click(start);
            await Wait(900);
            Require(Host.Content is PracticeView, "第二遍没有进入练习页。");
            PracticeView practice = (PracticeView)Host.Content!;

            Button answer = FindVisibleButton("答案")
                            ?? throw new SmokeAssertException("练习输入区没有「答案」按钮。");
            Click(answer);
            await Wait(500);
            StackPanel answerPhase = FindInPage<StackPanel>("AnswerPhase")
                                     ?? throw new SmokeAssertException("练习页缺少 AnswerPhase。");
            Require(answerPhase.Visibility == Visibility.Visible, "点「答案」后答案区没有出现。");
            Capture("16-practice-answer");

            Button next = FindVisibleButton("下一题 ↵")
                          ?? FindVisibleButton("下一题")
                          ?? throw new SmokeAssertException("答案区没有「下一题」按钮。");
            Click(next);
            await Wait(600);
            Require(answerPhase.Visibility == Visibility.Collapsed, "点「下一题」后没有回到输入区。");
            string progress = FindInPage<TextBlock>("ProgressLabel")?.Text ?? "";
            Require(progress.Contains("2/"), $"点下一题后进度不是第 2 题：{progress}");

            // 答题后点退出会弹「要继续练吗？」确认框；测试直接切页，避免卡在原生对话框。
            _shell.NavigateTo("home");
            await Wait(500);
        });

        await Step("练习 · 结算页快捷键", async () =>
        {
            Go("home");
            await Wait(450);
            Button start = FindVisibleButton("继续主线") ?? FindVisibleButton("开始练习")
                           ?? throw new SmokeAssertException("首页没有可用的「开始练习」。");
            Click(start);
            await Wait(900);
            Require(Host.Content is PracticeView, "结算测试没有进入练习页。");

            // 用真实按钮把这一组答完，直到出现结算页。
            for (int i = 0; i < 20; i++)
            {
                StackPanel? summary = FindInPage<StackPanel>("SummaryPanel");
                if (summary?.Visibility == Visibility.Visible) break;

                Button? answer = FindVisibleButton("答案");
                if (answer != null)
                {
                    Click(answer);
                    await Wait(350);
                }

                Button? next = FindVisibleButton("下一题 ↵") ?? FindVisibleButton("下一题");
                if (next == null) break;
                Click(next);
                await Wait(400);
            }

            StackPanel? summaryPanel = FindInPage<StackPanel>("SummaryPanel");
            Require(summaryPanel?.Visibility == Visibility.Visible, "完成练习后没有出现结算页。");
            TextBlock? shortcutHint = FindInPage<TextBlock>("SummaryShortcutHint");
            Require(shortcutHint != null && shortcutHint.Text.Contains("Enter")
                    && (shortcutHint.Text.Contains("再来一组") || shortcutHint.Text.Contains("继续主线")),
                $"结算页没有显示 Enter 再来一组/继续主线：{shortcutHint?.Text ?? "无"}");
            Capture("16b-practice-summary");

            PracticeView practice = (PracticeView)Host.Content!;
            PressKey(practice, Key.Enter);
            await Wait(900);
            Require(Host.Content is PracticeView, $"结算页按 Enter 后没有进入下一组：{TypeName(Host.Content)}。");
            StackPanel? nextSummary = FindInPage<StackPanel>("SummaryPanel");
            Require(nextSummary == null || nextSummary.Visibility == Visibility.Collapsed,
                "结算页按 Enter 后仍停在结算页。");

            _shell.NavigateTo("home");
            await Wait(450);
        });
    }

    private async Task TestLearningModesAsync()
    {
        await Step("练习 · 简单挖空与普通分词", async () =>
        {
            Go("home");
            await Wait(450);
            Button start = FindVisibleButton("继续主线") ?? FindVisibleButton("开始练习")
                           ?? throw new SmokeAssertException("首页没有可用的「开始练习」。");
            Click(start);
            await Wait(900);
            Require(Host.Content is PracticeView, "挖空测试没有进入练习页。");

            RadioButton easy = FindInPage<RadioButton>("DiffEasy")
                               ?? throw new SmokeAssertException("找不到 DiffEasy。");
            ClickRadio(easy);
            await Wait(500);
            StackPanel cloze = FindInPage<StackPanel>("ClozeInputPanel")
                               ?? throw new SmokeAssertException("找不到 ClozeInputPanel。");
            Require(cloze.Visibility == Visibility.Visible, "简单档没有显示整句挖空输入。");
            TextBlock prompt = FindInPage<TextBlock>("ClozePrompt")
                               ?? throw new SmokeAssertException("找不到 ClozePrompt。");
            Require(prompt.Text.Contains("____"), $"简单档没有被挖空的空位：{prompt.Text}");
            WrapPanel slots = FindInPage<WrapPanel>("WordSlotsPanel")
                              ?? throw new SmokeAssertException("找不到 WordSlotsPanel。");
            Require(slots.Visibility == Visibility.Collapsed, "简单档还在显示字母/单词格。");
            Capture("16c-practice-easy-cloze");

            RadioButton normal = FindInPage<RadioButton>("DiffNormal")
                                 ?? throw new SmokeAssertException("找不到 DiffNormal。");
            ClickRadio(normal);
            await Wait(500);
            Require(cloze.Visibility == Visibility.Collapsed, "普通档仍在显示挖空输入。");
            Require(slots.Visibility == Visibility.Visible, "普通档没有显示按词分格。");
            int boxes = Descendants(slots).OfType<TextBox>().Count();
            Require(boxes > 0, $"普通档没有生成单词输入格，TextBox={boxes}。");

            _shell.NavigateTo("home");
            await Wait(500);
        });

        await Step("练习 · 句题单词卡", async () =>
        {
            Go("home");
            await Wait(450);
            Button start = FindVisibleButton("继续主线") ?? FindVisibleButton("开始练习")
                           ?? throw new SmokeAssertException("首页没有可用的「开始练习」。");
            Click(start);
            await Wait(900);
            Require(Host.Content is PracticeView, "单词卡测试没有进入练习页。");

            Button answer = FindVisibleButton("答案")
                            ?? throw new SmokeAssertException("练习输入区没有「答案」按钮。");
            Click(answer);
            await Wait(500);
            Button cardButton = FindVisibleButton("单词卡")
                                ?? throw new SmokeAssertException("答案页没有「单词卡」按钮。");
            Click(cardButton);
            await Wait(350);
            Grid overlay = FindInPage<Grid>("WordCardOverlay")
                           ?? throw new SmokeAssertException("找不到 WordCardOverlay。");
            Require(overlay.Visibility == Visibility.Visible, "点「单词卡」后没有弹出词卡。");
            TextBlock cardWord = FindInPage<TextBlock>("CardWord")
                                 ?? throw new SmokeAssertException("找不到 CardWord。");
            Require(!string.IsNullOrWhiteSpace(cardWord.Text), "词卡没有选中任何单词。");
            TextBlock cardForms = FindInPage<TextBlock>("CardForms")
                                  ?? throw new SmokeAssertException("找不到 CardForms。");
            Require(!cardForms.Text.Contains("规则变化示例", StringComparison.Ordinal),
                $"练习页词卡仍在使用规则兜底词形：{cardForms.Text}");
            Capture("16d-practice-sentence-wordcard");

            _shell.NavigateTo("home");
            await Wait(500);
        });

        await Step("练习 · AI 打开 DeepSeek 网页版", async () =>
        {
            Go("home");
            await Wait(450);
            Button start = FindVisibleButton("继续主线") ?? FindVisibleButton("开始练习")
                           ?? throw new SmokeAssertException("首页没有可用的「开始练习」。");
            Click(start);
            await Wait(900);
            Require(Host.Content is PracticeView, "AI 入口测试没有进入练习页。");

            Button answer = FindVisibleButton("答案")
                            ?? throw new SmokeAssertException("练习输入区没有「答案」按钮。");
            Click(answer);
            await Wait(500);
            Button ai = FindInPage<Button>("AnswerAiButton")
                        ?? throw new SmokeAssertException("答案页缺少 AnswerAiButton。");
            Click(ai);
            await Wait(500);
            Require(Host.Content is AiTutorView,
                $"点练习页 AI 后进入的是 {TypeName(Host.Content)}，不是 DeepSeek 网页版。");
            Capture("16e-practice-ai-web");

            _shell.NavigateTo("home");
            await Wait(500);
        });

        await Step("课程 · 跳过词卡与默认方式", async () =>
        {
            UserSettings settings = UserSettings.Current;
            string oldKind = settings.DefaultPracticeKind;
            string oldDifficulty = settings.DefaultDifficulty;
            string oldFlow = settings.LessonFlowMode;
            settings.DefaultPracticeKind = "cloze";
            settings.DefaultDifficulty = "easy";
            settings.LessonFlowMode = "practice";
            settings.Save();

            try
            {
                Go("course");
                await Wait(500);
                Button continueButton = FindInPage<Button>("ContinueButton")
                                        ?? throw new SmokeAssertException("课程页缺少 ContinueButton。");
                Click(continueButton);
                await Wait(900);
                Require(Host.Content is PracticeView,
                    $"跳过词卡后进入的是 {TypeName(Host.Content)}，不是练习页。");

                RadioButton clozeMode = FindInPage<RadioButton>("ModeCloze")
                                        ?? throw new SmokeAssertException("找不到 ModeCloze。");
                Require(clozeMode.IsChecked == true, "默认题型没有落到「填空」。");
                RadioButton easy = FindInPage<RadioButton>("DiffEasy")
                                   ?? throw new SmokeAssertException("找不到 DiffEasy。");
                Require(easy.IsChecked == true, "默认难度没有落到「简单 · 挖空」。");
                StackPanel clozePanel = FindInPage<StackPanel>("ClozeInputPanel")
                                       ?? throw new SmokeAssertException("找不到 ClozeInputPanel。");
                Require(clozePanel.Visibility == Visibility.Visible, "课程入口没有显示挖空输入。");
                Capture("17b-course-skip-intro");
            }
            finally
            {
                settings.DefaultPracticeKind = oldKind;
                settings.DefaultDifficulty = oldDifficulty;
                settings.LessonFlowMode = oldFlow;
                settings.Save();
                _shell.NavigateTo("home");
                await Wait(400);
            }
        });

        await Step("课程 · 看完就练", async () =>
        {
            UserSettings.Current.LessonFlowMode = "viewThenPractice";
            UserSettings.Current.Save();
            CourseTrack track = _shell.CourseTrack;
            int lesson = CourseStore.CurrentLesson(track);

            Go("course");
            await Wait(500);
            Button continueButton = FindInPage<Button>("ContinueButton")
                                    ?? throw new SmokeAssertException("课程页缺少 ContinueButton。");
            Click(continueButton);
            await Wait(800);
            Require(Host.Content is LearnView,
                $"看完就练模式进入的是 {TypeName(Host.Content)}，不是词卡页。");

            Button? autoButton = null;
            for (int guard = 0; guard < 14; guard++)
            {
                Button know = FindInPage<Button>("KnowButton")
                              ?? throw new SmokeAssertException("词卡页缺少 KnowButton。");
                if (know.Visibility != Visibility.Visible)
                    throw new SmokeAssertException("最后一张没有出现「看完就练」。");
                if (TextOf(know.Content).Contains("看完就练"))
                {
                    autoButton = know;
                    break;
                }
                Click(know);
                await Wait(160);
                await CompleteRecallIfOpenAsync();
            }
            Require(autoButton != null, "翻到最后一张后没有出现「看完就练」。");
            Button? testButton = FindInPage<Button>("TestButton");
            Require(testButton is { Visibility: Visibility.Collapsed },
                "看完就练模式下最后一张仍要求点「开始测试」。");
            Capture("17d-course-view-then-practice");

            Click(autoButton!);
            await Wait(160);
            await CompleteRecallIfOpenAsync();
            await Wait(900);
            Require(Host.Content is PracticeView,
                $"点「看完就练」后进入的是 {TypeName(Host.Content)}，不是练习页。");
            IReadOnlyList<CoreWord> lessonWords = CourseStore.WordsOf(lesson, track);
            Require(VocabStore.IsIntroducedAll(lessonWords),
                "点「看完就练」后最后一张词卡没有被标记为已看过。");

            // 同一课已经全部看过：切回「没学过才看」后应该直接练，而不是再拉一遍整课词卡。
            UserSettings.Current.LessonFlowMode = "smart";
            UserSettings.Current.Save();
            Go("course");
            await Wait(500);
            Button continueAgain = FindInPage<Button>("ContinueButton")
                                   ?? throw new SmokeAssertException("课程页缺少 ContinueButton。");
            Click(continueAgain);
            await Wait(800);
            Require(Host.Content is PracticeView,
                $"整课都看过时「没学过才看」仍进入 {TypeName(Host.Content)}，没有直接练。");
            UserSettings.Current.LessonFlowMode = "viewThenPractice";
            UserSettings.Current.Save();

            Go("settings");
            await Wait(400);
        });

        await Step("设置 · 默认学习方式与快捷键目录", async () =>
        {
            Go("settings");
            await Wait(500);
            WrapPanel flowPanel = FindInPage<WrapPanel>("LessonFlowPanel")
                                  ?? throw new SmokeAssertException("设置页缺少 LessonFlowPanel。");
            Require(flowPanel.Children.Count == 4,
                $"课程入口模式不是 4 个：{flowPanel.Children.Count}");
            Button directPractice = FindVisibleButton("直接练")
                                    ?? throw new SmokeAssertException("设置页缺少「直接练」。");
            Click(directPractice);
            await Wait(250);
            Require(UserSettings.Current.LessonFlowMode == "practice",
                "点「直接练」后课程入口模式没有保存。");
            Button viewThenPractice = FindVisibleButton("看完就练")
                                      ?? throw new SmokeAssertException("设置页缺少「看完就练」。");
            Click(viewThenPractice);
            await Wait(200);
            Require(UserSettings.Current.LessonFlowMode == "viewThenPractice",
                "点「看完就练」后课程入口模式没有保存。");

            WrapPanel kindPanel = FindInPage<WrapPanel>("DefaultKindPanel")
                                  ?? throw new SmokeAssertException("设置页缺少 DefaultKindPanel。");
            WrapPanel difficultyPanel = FindInPage<WrapPanel>("DefaultDifficultyPanel")
                                        ?? throw new SmokeAssertException("设置页缺少 DefaultDifficultyPanel。");
            Require(kindPanel.Children.Count == 5, $"默认题型按钮数不是 5：{kindPanel.Children.Count}");
            Require(difficultyPanel.Children.Count == 4, $"默认难度按钮数不是 4：{difficultyPanel.Children.Count}");
            WrapPanel speechPanel = FindInPage<WrapPanel>("SpeechVolumePanel")
                                    ?? throw new SmokeAssertException("设置页缺少 SpeechVolumePanel。");
            Require(speechPanel.Children.Count == 4, $"朗读音量档位不是 4 个：{speechPanel.Children.Count}");
            Button maxVolume = FindVisibleButton("最大")
                               ?? throw new SmokeAssertException("设置页缺少「最大」朗读档。");
            Click(maxVolume);
            await Wait(250);
            Require(UserSettings.Current.SpeechVolume == "max", "点最大朗读档后没有保存。");
            Require(SpeechService.VolumeKey == "max", "朗读服务没有切到最大档。");
            Button loudVolume = FindVisibleButton("大声")
                                ?? throw new SmokeAssertException("设置页缺少「大声」朗读档。");
            Click(loudVolume);
            await Wait(200);
            WrapPanel ratePanel = FindInPage<WrapPanel>("SpeechRatePanel")
                                  ?? throw new SmokeAssertException("设置页缺少 SpeechRatePanel。");
            Require(ratePanel.Children.Count == 2, $"朗读速度档位不是 2 个：{ratePanel.Children.Count}");
            Button slowRate = FindVisibleButton("慢速 · 0.8x")
                              ?? throw new SmokeAssertException("设置页缺少「慢速 · 0.8x」。");
            Click(slowRate);
            await Wait(200);
            Require(UserSettings.Current.SpeechRate == "slow", "点慢速朗读后没有保存。");
            Require(SpeechService.RateKey == "slow", "朗读服务没有切到慢速。");
            Button normalRate = FindVisibleButton("正常")
                                ?? throw new SmokeAssertException("设置页缺少「正常」朗读速度。");
            Click(normalRate);
            await Wait(200);
            Require(UserSettings.Current.SpeechRate == "normal", "点正常朗读速度后没有恢复。");

            Button easyButton = FindVisibleButton("简单 · 挖空")
                                ?? throw new SmokeAssertException("设置页缺少「简单 · 挖空」。");
            Click(easyButton);
            await Wait(250);
            Require(UserSettings.Current.DefaultDifficulty == "easy", "点默认难度后没有保存。");
            Capture("13b-settings-learning");

            Button autoButton = FindVisibleButton("自动")
                                ?? throw new SmokeAssertException("设置页缺少「自动」。");
            Click(autoButton);
            await Wait(200);
            Require(UserSettings.Current.DefaultDifficulty == "auto", "默认难度没有恢复自动。");

            // 结算页的三个键位必须出现在设置页目录中，并且都能被重新绑定。
            Require(UserSettings.Actions.Any(action => action.Id == "summaryReview")
                    && UserSettings.Actions.Any(action => action.Id == "summaryRetry")
                    && UserSettings.Actions.Any(action => action.Id == "summaryNext"),
                "设置页快捷键目录缺少结算页动作。");
            Require(UserSettings.Current.DisplayFor("summaryNext") == "Enter",
                $"结算页再来一组的默认键不是 Enter：{UserSettings.Current.DisplayFor("summaryNext")}");
        });
    }

    private async Task TestCourseEntryAsync()
    {
        await Step("课程页 · 日常生活轨道", async () =>
        {
            Go("course");
            await Wait(450);
            RadioButton daily = FindInPage<RadioButton>("DailyTrackButton")
                                ?? throw new SmokeAssertException("课程页缺少 DailyTrackButton。");
            Require(TextOf(daily.Content).Contains("日常生活"),
                $"生活轨按钮文案不对：{TextOf(daily.Content)}");
            ClickRadio(daily);
            await Wait(500);
            Require(daily.IsChecked == true, "点「日常生活」后轨道按钮没有选中。");
            TextBlock gridTitle = FindInPage<TextBlock>("GridTitle")
                                  ?? throw new SmokeAssertException("找不到 GridTitle。");
            Require(gridTitle.Text.Contains("日常生活"),
                $"切到生活轨后标题没有变：{gridTitle.Text}");
            TextBlock summary = FindInPage<TextBlock>("CourseSummary")
                                ?? throw new SmokeAssertException("找不到 CourseSummary。");
            Require(summary.Text.Contains("生活"), $"生活轨摘要没有生活说明：{summary.Text}");
            Capture("16f-course-daily");

            RadioButton starter = FindInPage<RadioButton>("StarterTrackButton")
                                  ?? throw new SmokeAssertException("找不到 StarterTrackButton。");
            ClickRadio(starter);
            await Wait(450);
            Require(starter.IsChecked == true, "没有切回基础入门。");
        });

        await Step("课程页 · 继续下一课入口", async () =>
        {
            Go("course");
            await Wait(450);
            Button continueButton = FindInPage<Button>("ContinueButton")
                                    ?? throw new SmokeAssertException("课程页缺少 ContinueButton。");
            Require(continueButton.IsEnabled, "「继续下一课」不可用。");
            Click(continueButton);
            await Wait(900);
            Require(Host.Content is not CourseView,
                "点「继续下一课」后页面没有离开课程页。");
            Require(Host.Content is LearnView or PracticeView,
                $"「继续下一课」进入了 {TypeName(Host.Content)}，不是学习/练习页。");
            Capture("17-course-entry");
            Border? wordBubble = FindInPage<Border>("WordBubble");
            Require(wordBubble != null, "课程学习页缺少左侧词卡泡泡。");
            Require(wordBubble!.Cursor == Cursors.Hand, "课程词卡没有提示可点击发音。");
            Button? volumeButton = FindInPage<Button>("VolumeButton");
            Require(volumeButton != null && TextOf(volumeButton.Content).Contains("音量"),
                "课程词卡页缺少朗读音量快捷按钮。");
            string beforeVolume = TextOf(volumeButton!.Content);
            Click(volumeButton);
            await Wait(200);
            Require(TextOf(volumeButton.Content) != beforeVolume, "点课程词卡音量按钮后档位没有变化。");
            Click(volumeButton);
            Click(volumeButton);
            Click(volumeButton);
            await Wait(200);
            Button? rateButton = FindInPage<Button>("RateButton");
            Require(rateButton != null && TextOf(rateButton.Content).Contains("速度"),
                "课程词卡页缺少朗读速度按钮。");
            Button rate = rateButton!;
            Click(rate);
            await Wait(200);
            Require(TextOf(rate.Content).Contains("慢速"), "课程词卡速度按钮没有切到慢速。");
            Click(rate);
            await Wait(200);
            Require(TextOf(rate.Content).Contains("正常"), "课程词卡速度按钮没有切回正常。");

            Button? focusButton = FindInPage<Button>("FocusButton");
            Require(focusButton != null, "课程词卡页缺少「专注背词」按钮。");
            Button focus = focusButton!;
            Click(focus);
            await Wait(500);
            ScrollViewer? middleForFocus = FindInPage<ScrollViewer>("MiddleScroll");
            Require(middleForFocus != null && middleForFocus.Visibility == Visibility.Collapsed,
                "进入专注背词后例句栏没有收起。");
            Capture("17c-course-focus");
            Click(focus);
            await Wait(500);
            Require(middleForFocus!.Visibility == Visibility.Visible,
                "退出专注背词后例句栏没有恢复。");

            if (Host.Content is LearnView)
            {
                StackPanel? sentencePanel = FindInPage<StackPanel>("SentencePanel");
                Log($"课程学习页 SentencePanel：{(sentencePanel == null ? "未找到" : $"子项 {sentencePanel.Children.Count} 个")}");
                if (sentencePanel != null && sentencePanel.Children.Count > 0)
                {
                    DependencyObject firstCard = sentencePanel.Children[0];
                    List<DependencyObject> firstCardTree = Descendants(firstCard).ToList();
                    Log($"第一张例句卡：{firstCard.GetType().Name} · 节点 {firstCardTree.Count} · Border {firstCardTree.OfType<Border>().Count()} · ToolTip {firstCardTree.OfType<Border>().Count(border => border.ToolTip != null)}");
                }
                List<FrameworkElement> clickableBubbles = sentencePanel == null
                    ? new List<FrameworkElement>()
                    : Descendants(sentencePanel).OfType<FrameworkElement>()
                        .Where(bubble => bubble.ToolTip != null)
                        .ToList();
                Log($"课程学习页可点词泡泡：{clickableBubbles.Count} 个");
                Require(clickableBubbles.Count > 0, "课程学习页的例句单词没有绑定点击事件。");
                FrameworkElement? firstWord = clickableBubbles
                    .FirstOrDefault(bubble => Descendants(bubble).OfType<TextBlock>()
                        .Any(text => text.Text.Trim().Equals("The", StringComparison.OrdinalIgnoreCase)));
                Require(firstWord != null, "课程学习页找不到主例句里的 “The” 词泡泡。");
                if (firstWord != null)
                {
                    var args = new System.Windows.Input.MouseButtonEventArgs(
                        System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount,
                        System.Windows.Input.MouseButton.Left)
                    {
                        RoutedEvent = UIElement.MouseLeftButtonUpEvent,
                        Source = firstWord
                    };
                    firstWord.RaiseEvent(args);
                    await Wait(350);
                    Border? card = Find<Border>("GlobalWordCard");
                    Require(card != null && card.Visibility == Visibility.Visible,
                        "课程学习页点例句单词后没有弹出词卡。");
                    Require(Descendants(card!).OfType<Button>()
                            .Any(button => TextOf(button.Content).Contains("音量")),
                        "全局词卡里没有朗读音量快捷按钮。");
                    Require(Descendants(card!).OfType<Button>()
                            .Any(button => TextOf(button.Content).Contains("速度")),
                        "全局词卡里没有朗读速度快捷按钮。");
                    Capture("17a-course-wordcard");
                    _shell.HideWordCard();
                }

                ScrollViewer? middleScroll = FindInPage<ScrollViewer>("MiddleScroll");
                Require(middleScroll != null, "课程学习页缺少 MiddleScroll。");
                middleScroll!.ScrollToVerticalOffset(420);
                await Wait(180);
                Button? knowButton = FindInPage<Button>("KnowButton");
                Require(knowButton != null, "课程学习页缺少「认识」按钮。");
                Click(knowButton!);
                await Wait(160);
                await CompleteRecallIfOpenAsync();
                await Wait(320);
                Require(middleScroll.VerticalOffset < 1,
                    $"翻到下一张词卡后没有回到顶部：{middleScroll.VerticalOffset:F0}px");

                Button? exit = FindInPage<Button>("ExitButton");
                Require(exit != null, "课程学习页缺少可见的退出按钮。");
                Click(exit!);
                await Wait(500);
                Require(Host.Content is CourseView,
                    $"点「退出学习」后回到了 {TypeName(Host.Content)}，不是课程页。");
            }

            _shell.NavigateTo("courses");
            await Wait(450);
            Button? cancel = FindVisibleButton("取消在学");
            Require(cancel != null,
                "已在学的课程卡上没有「取消在学」，无法从课程库退出。");
            Capture("04c-course-cancel");
        });
    }

    private async Task TestChatEntryAsync()
    {
        await Step("聊天课 · 从课程库进入", async () =>
        {
            Go("courses");
            await Wait(600);
            ItemsControl list = FindInPage<ItemsControl>("SystemDeckList")
                                ?? throw new SmokeAssertException("找不到课程库列表 SystemDeckList。");
            Button? start = Descendants(list)
                .OfType<Button>()
                .FirstOrDefault(button => button.Tag is Deck deck
                                          && deck.Id == "chat-01-hello"
                                          && TextOf(button.Content).Contains("开始练习"));
            if (start == null)
                throw new SmokeSkipException("课程库没有渲染出聊天 01 的开始按钮。");

            Click(start);
            await Wait(900);
            Require(Host.Content is PracticeView or LearnView,
                $"从聊天 01 开始后进入了 {TypeName(Host.Content)}，不是学习/练习页。");
            Capture("44-chat-practice");
            _shell.NavigateTo("courses");
            await Wait(350);
        });
    }

    private async Task TestSyntaxAsync()
    {
        await Step("句子工作台 · 规则分析", async () =>
        {
            Go("syntax");
            await Wait(500);
            Require(Host.Content is SyntaxView, $"成分分析页类型错误：{TypeName(Host.Content)}。");
            Button analyze = FindVisibleButton("分析成分")
                             ?? throw new SmokeAssertException("找不到「分析成分」。");
            Click(analyze);
            await Wait(450);
            TextBlock structure = FindInPage<TextBlock>("StructureText")
                                  ?? throw new SmokeAssertException("找不到 StructureText。");
            Require(structure.Text.Trim().Length > 0 && structure.Text.Trim() != "—",
                $"规则分析没有结论：{structure.Text}");
            Capture("18-syntax-rule-backbone");
        });

        await Step("句子工作台 · 三档切换", async () =>
        {
            Button scope = FindInPage<Button>("ScopeButton")
                           ?? throw new SmokeAssertException("找不到 ScopeButton。");
            string first = TextOf(scope.Content);
            Require(first.Contains("骨干"), $"初始范围不是骨干：{first}");
            Click(scope);
            await Wait(350);
            Require(TextOf(scope.Content).Contains("标准"), $"第一次切换不是标准：{TextOf(scope.Content)}");
            Capture("19-syntax-rule-standard");
            Click(scope);
            await Wait(350);
            Require(TextOf(scope.Content).Contains("完整"), $"第二次切换不是完整：{TextOf(scope.Content)}");
            Capture("20-syntax-rule-complete");
            Click(scope);
            await Wait(350);
            Require(TextOf(scope.Content).Contains("骨干"), $"第三次切换没有回到骨干：{TextOf(scope.Content)}");
        });

        await Step("句子工作台 · 深度解析", async () =>
        {
            Button deep = FindInPage<Button>("BtnDeepParse")
                          ?? throw new SmokeAssertException("找不到 BtnDeepParse。");
            if (!deep.IsEnabled || !ParserService.Shared.Available)
                throw new SmokeSkipException("本地 spaCy 深度解析引擎不可用，跳过此项。");

            Click(deep);
            StackPanel parserSection = FindInPage<StackPanel>("ParserSection")
                                       ?? throw new SmokeAssertException("找不到 ParserSection。");
            for (int attempt = 0; attempt < 60; attempt++)
            {
                await Wait(500);
                if (parserSection.Visibility == Visibility.Visible) break;
                string hint = FindInPage<TextBlock>("DeepHint")?.Text ?? "";
                if (hint.Contains("失败")) throw new SmokeAssertException("深度解析失败：" + hint);
            }
            Require(parserSection.Visibility == Visibility.Visible, "深度解析结束后 ParserSection 仍不可见。");
            TextBlock parserStructure = FindInPage<TextBlock>("ParserStructure")
                                        ?? throw new SmokeAssertException("找不到 ParserStructure。");
            Require(parserStructure.Text.Trim().Length > 0 && parserStructure.Text.Trim() != "—",
                "深度解析没有给出结构结论。");
            Capture("21-syntax-deep-parse");
        });
    }

    private async Task TestNewsAsync()
    {
        await Step("课程库 · 新闻区", async () =>
        {
            Go("courses");
            await Wait(2000);
            Require(Host.Content is CoursesView, $"课程库页面类型错误：{TypeName(Host.Content)}。");
            FrameworkElement newsSection = FindInPage<FrameworkElement>("NewsSection")
                                           ?? throw new SmokeAssertException("找不到 NewsSection。");
            Require(newsSection.Visibility == Visibility.Visible, "课程库没有显示今日新闻区。");
            Button read = FindVisibleButton("全文阅读")
                          ?? throw new SmokeSkipException("课程库没有可点开的新闻卡。");
            Click(read);
            await Wait(1500);
            Require(Host.Content is NewsArticleView,
                $"点「全文阅读」后是 {TypeName(Host.Content)}，不是新闻文章页。");
            Capture("22-news-backbone");
        });

        await Step("新闻文章页 · 三档与总开关", async () =>
        {
            if (Host.Content is not NewsArticleView)
                throw new SmokeSkipException("课程库没有可打开的新闻文章，跳过新闻页三档。");
            Button scope = FindInPage<Button>("ScopeButton")
                           ?? throw new SmokeAssertException("新闻页找不到 ScopeButton。");
            Button toggle = FindInPage<Button>("AnnotationToggle")
                            ?? throw new SmokeAssertException("新闻页找不到 AnnotationToggle。");
            for (int attempt = 0; attempt < 40; attempt++)
            {
                if (!TextOf(toggle.Content).Contains("拆解中") && scope.IsEnabled) break;
                await Wait(500);
            }
            Require(!TextOf(toggle.Content).Contains("拆解中") && scope.IsEnabled,
                "新闻页成分解析没有在 20 秒内完成，三档切换不可用。");
            Require(TextOf(scope.Content).Contains("骨干"), $"新闻页初始范围不是骨干：{TextOf(scope.Content)}");
            Click(scope);
            await Wait(500);
            Require(TextOf(scope.Content).Contains("标准"), $"新闻页第一次切换不是标准：{TextOf(scope.Content)}");
            Capture("23-news-standard");
            Click(scope);
            await Wait(500);
            Require(TextOf(scope.Content).Contains("完整"), $"新闻页第二次切换不是完整：{TextOf(scope.Content)}");
            Capture("24-news-complete");
            Click(scope);
            await Wait(500);
            Require(TextOf(scope.Content).Contains("骨干"), $"新闻页第三次切换没有回到骨干：{TextOf(scope.Content)}");

            for (int attempt = 0; attempt < 30; attempt++)
            {
                if (!TextOf(toggle.Content).Contains("拆解中")) break;
                await Wait(500);
            }
            Require(!TextOf(toggle.Content).Contains("拆解中"), "新闻页成分解析一直没有完成。");
            string before = TextOf(toggle.Content);
            Click(toggle);
            await Wait(400);
            Require(TextOf(toggle.Content) != before,
                $"成分总开关点击后文案没有变化：{before}");
            Capture("25-news-annotations-off");
            Click(toggle);
            await Wait(400);
            Require(TextOf(toggle.Content) == before,
                $"成分总开关第二次点击没有恢复：{TextOf(toggle.Content)}");
        });

        await Step("新闻文章页 · 保存到课程", async () =>
        {
            if (Host.Content is not NewsArticleView)
                throw new SmokeSkipException("新闻页没有打开，跳过保存测试。");
            Button save = FindInPage<Button>("SaveButton")
                          ?? throw new SmokeAssertException("新闻页找不到 SaveButton。");
            Click(save);
            await Wait(500);
            TextBlock hint = FindInPage<TextBlock>("SaveHint")
                             ?? throw new SmokeAssertException("新闻页找不到 SaveHint。");
            Require(hint.Text.Contains("归档") || hint.Text.Contains("已经在"),
                $"保存后没有提示：{hint.Text}");
            Capture("26-news-saved");
        });

        await Step("新闻文章页 · 跟打全文", async () =>
        {
            if (Host.Content is not NewsArticleView)
                throw new SmokeSkipException("新闻页没有打开，跳过跟打测试。");
            Button practice = FindInPage<Button>("PracticeButton")
                              ?? throw new SmokeAssertException("新闻页找不到 PracticeButton。");
            Require(practice.IsEnabled, "「跟打全文」不可用。");
            Click(practice);
            await Wait(900);
            Require(Host.Content is PracticeView,
                $"点「跟打全文」后是 {TypeName(Host.Content)}，不是练习页。");
            Capture("27-news-practice");
            _shell.NavigateTo("home");
            await Wait(500);
        });
    }

    private async Task TestGrammarAsync()
    {
        await Step("语法微课 · 课卡与筛选", async () =>
        {
            Go("grammar");
            await Wait(650);
            Require(Host.Content is GrammarView,
                $"语法微课页面类型错误：{TypeName(Host.Content)}。");
            ItemsControl lessons = FindInPage<ItemsControl>("LessonList")
                ?? throw new SmokeAssertException("语法微课没有 LessonList。");
            Require(lessons.Items.Count == 3,
                $"语法微课首屏应先只放 3 节，实际 {lessons.Items.Count}。");
            TextBlock hero = FindInPage<TextBlock>("HeroCompletedText")
                ?? throw new SmokeAssertException("语法微课没有完成数。");
            Require(hero.Text.Trim() == "0", $"隔离数据里语法完成数应为 0，实际 {hero.Text}。");
            TextBlock heroRun = FindInPage<TextBlock>("HeroRunText")
                ?? throw new SmokeAssertException("语法微课没有今日三步进度。");
            Require(heroRun.Text.Contains("0/3"), $"新数据今日三步进度应从 0/3 开始：{heroRun.Text}");
            Capture("22-grammar");

            Button showAll = FindInPage<Button>("ShowAllLessonsButton")
                ?? throw new SmokeAssertException("语法微课没有展开全部课程入口。");
            Require(showAll.Visibility == Visibility.Visible, "首屏 3 节时没有展开全部课程入口。");
            Click(showAll);
            await Wait(350);
            Require(lessons.Items.Count == 12, $"展开后应有 12 节，实际 {lessons.Items.Count}。");
            Capture("22a-grammar-all");

            RadioButton clause = FindInPage<RadioButton>("FilterClause")
                ?? throw new SmokeAssertException("语法微课没有从句筛选。");
            ClickRadio(clause);
            await Wait(300);
            Require(lessons.Items.Count == 2, $"从句筛选应有 2 节，实际 {lessons.Items.Count}。");
            ClickRadio(FindInPage<RadioButton>("FilterAll")!);
            await Wait(300);
            Require(lessons.Items.Count == 12, $"切回全部后应保持展开 12 节，实际 {lessons.Items.Count}。");
            Click(showAll);
            await Wait(350);
            Require(lessons.Items.Count == 3, $"收起后应回到首屏 3 节，实际 {lessons.Items.Count}。");
        });

        await Step("语法微课 · 规则、拆句与三道检查", async () =>
        {
            ItemsControl lessons = FindInPage<ItemsControl>("LessonList")
                ?? throw new SmokeAssertException("语法微课列表不存在。");
            Button first = Descendants(lessons).OfType<Button>()
                .FirstOrDefault(button => button.IsVisible && button.IsEnabled)
                ?? throw new SmokeAssertException("语法微课没有可点的第一节按钮。");
            Click(first);
            await Wait(400);
            Require(FindInPage<Border>("LessonPanel")?.Visibility == Visibility.Visible,
                "点课后没有进入语法微课单节页。");
            string title = FindInPage<TextBlock>("LessonTitle")?.Text ?? "";
            Require(title.Contains("主语"), $"第一节标题异常：{title}");
            TextBlock hook = FindInPage<TextBlock>("HookText")
                ?? throw new SmokeAssertException("语法微课没有场景钩子。");
            Require(hook.Text.Contains("The old man"), $"场景钩子没有带入本课例句：{hook.Text}");
            ItemsControl steps = FindInPage<ItemsControl>("StepsList")
                ?? throw new SmokeAssertException("语法微课没有三步拆解。");
            Require(steps.Items.Count == 3, $"第一节应有 3 步拆解，实际 {steps.Items.Count}。");
            ItemsControl examples = FindInPage<ItemsControl>("ExampleList")
                ?? throw new SmokeAssertException("语法微课没有例句列表。");
            Require(examples.Items.Count == 3, $"第一节应有 3 个例句，实际 {examples.Items.Count}。");
            Capture("22b-grammar-lesson");

            Border contrast = FindInPage<Border>("ContrastPanel")
                ?? throw new SmokeAssertException("语法微课没有正误对比。");
            Require(contrast.Visibility == Visibility.Visible, "正误对比没有显示。");
            contrast.BringIntoView();
            await Wait(350);
            Capture("22b2-grammar-contrast");

            for (int i = 0; i < 3; i++)
            {
                ItemsControl options = FindInPage<ItemsControl>("CheckOptions")
                    ?? throw new SmokeAssertException("语法微课没有检查选项。");
                options.BringIntoView();
                await Wait(220);
                _shell.UpdateLayout();
                List<Button> optionButtons = Descendants(options).OfType<Button>()
                    .Where(button => button.IsVisible)
                    .ToList();
                Require(optionButtons.Count == 3,
                    $"第 {i + 1} 道检查应有 3 个可见选项，实际 {optionButtons.Count}。");
                int answerIndex = GrammarStore.Lessons[0].Checks[i].AnswerIndex;
                Click(optionButtons[answerIndex]);
                await Wait(250);
                TextBlock feedback = FindInPage<TextBlock>("CheckFeedback")
                    ?? throw new SmokeAssertException("语法微课没有检查反馈。");
                Require(feedback.Text.Contains("对了"), $"答对第 {i + 1} 道检查后没有正确反馈：{feedback.Text}");
                if (i == 0) Capture("22c-grammar-feedback");
                Button next = FindInPage<Button>("CheckNextButton")
                    ?? throw new SmokeAssertException("语法微课没有下一题按钮。");
                Require(next.Visibility == Visibility.Visible, $"第 {i + 1} 道检查答完后没有下一题按钮。");
                Click(next);
                await Wait(250);
            }

            Require(FindInPage<StackPanel>("FinishPanel")?.Visibility == Visibility.Visible,
                "三道检查之后没有进入完成结算。");
            TextBlock summary = FindInPage<TextBlock>("FinishSummary")
                ?? throw new SmokeAssertException("语法完成页没有结算文案。");
            Require(summary.Text.Contains("检查 3 / 3"), $"语法结算文案不完整：{summary.Text}");
            Require(GrammarStore.ProgressOf("g01").Completed, "完成第一节后进度没有写入 GrammarStore。");
            Capture("22d-grammar-finish");

            Button drill = FindInPage<Button>("FinishDrillButton")
                ?? throw new SmokeAssertException("语法完成页没有造句挑战。");
            TextBox drillInput = FindInPage<TextBox>("FinishDrillInput")
                ?? throw new SmokeAssertException("语法完成页没有主动造句输入框。");
            drillInput.Text = "My mother reads a newspaper every morning.";
            await Wait(200);
            TextBlock drillHint = FindInPage<TextBlock>("FinishDrillHint")
                ?? throw new SmokeAssertException("主动造句没有字数提示。");
            Require(drillHint.Text.Contains("已写"), $"主动造句输入后没有提示：{drillHint.Text}");
            Click(drill);
            await Wait(300);
            StackPanel drillModel = FindInPage<StackPanel>("FinishDrillModelPanel")
                ?? throw new SmokeAssertException("造句挑战没有示范面板。");
            Require(drillModel.Visibility == Visibility.Visible, "点看示范后没有展开示范句。");
            TextBlock model = FindInPage<TextBlock>("FinishDrillModel")
                ?? throw new SmokeAssertException("造句挑战没有示范文本。");
            Require(model.Text.Contains("mother"), $"造句示范没有带入预期句子：{model.Text}");
            GrammarLessonStat? savedStat = DataStore.Data.GrammarDrill.LessonStats?
                .GetValueOrDefault("g01");
            Require(savedStat != null && savedStat.LastSentence.Contains("My mother"),
                "课末主动写的句子没有留在该课统计里。");
            Capture("22d2-grammar-drill");

            Button nextLesson = FindInPage<Button>("FinishNextButton")
                ?? throw new SmokeAssertException("语法完成页没有下一节按钮。");
            Click(nextLesson);
            await Wait(350);
            string secondTitle = FindInPage<TextBlock>("LessonTitle")?.Text ?? "";
            Require(secondTitle.Contains("主系表"), $"完成第一节后没有进入第二节：{secondTitle}");
            Button back = FindVisibleButton("← 返回语法微课")
                ?? throw new SmokeAssertException("语法微课没有返回按钮。");
            Click(back);
            await Wait(400);
            Require(FindInPage<StackPanel>("BrowserPanel")?.Visibility == Visibility.Visible,
                "返回后没有回到语法微课列表。");
            Require(FindInPage<Border>("LessonPanel")?.Visibility == Visibility.Collapsed,
                "返回后单节页没有收起。");
            TextBlock heroRunAfter = FindInPage<TextBlock>("HeroRunText")
                ?? throw new SmokeAssertException("返回列表后没有今日三步进度。");
            Require(heroRunAfter.Text.Contains("2/3"),
                $"看完一节并留句后应走完 2/3 步：{heroRunAfter.Text}");
            Capture("22e-grammar-after");
        });
    }


    private async Task TestGrammarGymAsync()
    {
        await Step("语法刷题 · 无痛五题", async () =>
        {
            Go("grammar");
            await Wait(500);
            TextBlock bank = FindInPage<TextBlock>("GymBankText")
                ?? throw new SmokeAssertException("语法刷题没有题库数量。");
            Require(bank.Text.Contains("核心判断"), $"语法刷题题库文案异常：{bank.Text}");
            Button gentle = FindInPage<Button>("GymGentleButton")
                ?? throw new SmokeAssertException("语法刷题没有无痛入口。");
            Click(gentle);
            await Wait(450);

            Border panel = FindInPage<Border>("GymPanel")
                ?? throw new SmokeAssertException("语法刷题没有练习面板。");
            Require(panel.Visibility == Visibility.Visible, "点无痛入口后没有进入刷题。");
            TextBlock counter = FindInPage<TextBlock>("GymCounterText")
                ?? throw new SmokeAssertException("语法刷题没有题号。");
            Require(counter.Text.Contains("/ 5"), $"无痛模式题号不是 5 题：{counter.Text}");
            Capture("22g-grammar-gym-question");

            for (int i = 0; i < 5; i++)
            {
                ItemsControl options = FindInPage<ItemsControl>("GymOptions")
                    ?? throw new SmokeAssertException("语法刷题没有选项。");
                options.BringIntoView();
                await Wait(180);
                _shell.UpdateLayout();
                List<Button> optionButtons = Descendants(options).OfType<Button>()
                    .Where(button => button.IsVisible)
                    .ToList();
                Require(optionButtons.Count == 3,
                    $"语法刷题第 {i + 1} 题应有 3 个可见选项，实际 {optionButtons.Count}。");
                Click(optionButtons[0]);
                await Wait(260);
                TextBlock feedback = FindInPage<TextBlock>("GymFeedback")
                    ?? throw new SmokeAssertException("语法刷题没有反馈。");
                Require(feedback.Text.Contains("XP") && feedback.Text.Length > 8,
                    $"语法刷题第 {i + 1} 题反馈不完整：{feedback.Text}");
                Button next = FindInPage<Button>("GymNextButton")
                    ?? throw new SmokeAssertException("语法刷题没有下一题。");
                Require(next.Visibility == Visibility.Visible,
                    $"语法刷题第 {i + 1} 题答完后没有下一题。");
                Click(next);
                await Wait(240);
            }

            Border finish = FindInPage<Border>("GymFinishPanel")
                ?? throw new SmokeAssertException("语法刷题没有完成页。");
            Require(finish.Visibility == Visibility.Visible, "刷完 5 题后没有进入完成页。");
            TextBlock score = FindInPage<TextBlock>("GymFinishScore")
                ?? throw new SmokeAssertException("语法刷题完成页没有分数。");
            Require(score.Text.Contains("/ 5"), $"语法刷题完成页分数不是 5 题：{score.Text}");
            Require(DataStore.Data.GrammarDrill.TodayCount >= 5,
                $"语法刷题后今日题数没有写入：{DataStore.Data.GrammarDrill.TodayCount}");
            Require(DataStore.Data.GrammarDrill.LessonStats.Count > 0,
                "语法刷题后没有按课记录正确率。");
            int lessonAttempts = DataStore.Data.GrammarDrill.LessonStats.Values.Sum(stat => stat.Attempts);
            Require(lessonAttempts == DataStore.Data.GrammarDrill.Total,
                $"按课统计总题数与刷题总数不一致：{lessonAttempts} / {DataStore.Data.GrammarDrill.Total}");
            Capture("22g-grammar-gym-finish");

            Button change = FindVisibleButton("换一档")
                ?? throw new SmokeAssertException("语法刷题完成页没有换一档。");
            Click(change);
            await Wait(400);
            Require(FindInPage<StackPanel>("BrowserPanel")?.Visibility == Visibility.Visible,
                "刷题后没有回到语法微课列表。");
            Require(FindInPage<Border>("GymPanel")?.Visibility == Visibility.Collapsed,
                "刷题后练习面板没有收起。");
        });
    }

    private async Task TestGrammarGymReviewAsync()
    {
        await Step("语法刷题 · 每日目标与错题回炉", async () =>
        {
            GrammarDrillProgress progress = DataStore.Data.GrammarDrill;
            string id = GrammarDrillBank.Items[0].Id;

            progress.Mistakes.Remove(id);
            DataStore.RecordGrammarDrill(id, false, 0);
            Require(progress.Mistakes.TryGetValue(id, out GrammarDrillMistake? mistake)
                    && mistake.Misses >= 1,
                $"答错后没有进入错题队列：{id}");
            DataStore.RecordGrammarDrill(id, true, 1);
            Require(progress.Mistakes.TryGetValue(id, out mistake) && mistake.Clears == 1,
                $"错题第一次回炉答对后应记 1 次清账，实际 {mistake?.Clears ?? 0}。");
            DataStore.RecordGrammarDrill(id, true, 2);
            Require(!progress.Mistakes.ContainsKey(id),
                "错题连续回炉答对两次后没有移出队列。");

            DataStore.RecordGrammarDrill(id, false, 0);
            DataStore.Save();
            Go("grammar");
            await Wait(500);

            TextBlock hero = FindInPage<TextBlock>("HeroNextText")
                ?? throw new SmokeAssertException("语法页没有今天这一课文案。");
            Require(hero.Text.Contains("今天已通关"),
                $"今天三步完成后首页没有通关文案：{hero.Text}");
            Require(hero.Text.Contains("想加练"),
                $"今天通关后弱项应改成可选加练：{hero.Text}");
            Button heroStart = FindInPage<Button>("HeroStartButton")
                ?? throw new SmokeAssertException("语法页没有开始上课按钮。");
            Require(TextOf(heroStart.Content).Contains("通关"),
                $"今天三步完成后按钮应显示通关：{heroStart.Content}");
            TextBlock heroRun = FindInPage<TextBlock>("HeroRunText")
                ?? throw new SmokeAssertException("语法页没有今日三步进度。");
            Require(heroRun.Text.Contains("3/3"),
                $"今天三步完成后进度应为 3/3：{heroRun.Text}");
            Border weakPanel = FindInPage<Border>("WeakPanel")
                ?? throw new SmokeAssertException("语法页没有弱点地图。");
            Require(weakPanel.Visibility == Visibility.Visible,
                "有弱项时弱点地图没有显示。");
            Button weakStart = FindInPage<Button>("WeakStartButton")
                ?? throw new SmokeAssertException("弱点地图没有先补按钮。");
            Require(weakStart.Visibility == Visibility.Visible,
                "有弱项时弱点地图没有先补入口。");

            TextBlock stats = FindInPage<TextBlock>("GymStatsText")
                ?? throw new SmokeAssertException("语法刷题没有今日统计。");
            Require(stats.Text.Contains("/ 30"), $"今日统计没有显示 30 题目标：{stats.Text}");
            ProgressBar goalBar = FindInPage<ProgressBar>("GymGoalProgress")
                ?? throw new SmokeAssertException("语法刷题没有每日目标进度。");
            Require(Math.Abs(goalBar.Maximum - GrammarDrillProgress.DailyGoal) < 0.1,
                $"每日目标进度上限不是 30：{goalBar.Maximum}");
            Button review = FindInPage<Button>("GymReviewButton")
                ?? throw new SmokeAssertException("语法刷题没有错题回炉入口。");
            Require(review.Visibility == Visibility.Visible,
                $"有错题时回炉入口没有显示：{review.Content}");
            Require(TextOf(review.Content).Contains("错题回炉"),
                $"回炉入口文案异常：{review.Content}");
            Capture("22g-grammar-gym-review-entry");

            Click(review);
            await Wait(450);
            TextBlock mode = FindInPage<TextBlock>("GymModeText")
                ?? throw new SmokeAssertException("回炉模式没有标题。");
            Require(mode.Text.Contains("错题回炉"), $"点回炉入口后模式不对：{mode.Text}");

            TextBlock sentence = FindInPage<TextBlock>("GymSentence")
                ?? throw new SmokeAssertException("回炉题没有句子。");
            TextBlock prompt = FindInPage<TextBlock>("GymPrompt")
                ?? throw new SmokeAssertException("回炉题没有题干。");
            GrammarDrillItem? shown = GrammarDrillBank.Items.FirstOrDefault(item =>
                item.Sentence.Trim() == sentence.Text.Trim()
                && item.Prompt.Trim() == prompt.Text.Trim());
            Require(shown != null, "回炉题在题库里找不到对应条目。");
            ItemsControl firstOptions = FindInPage<ItemsControl>("GymOptions")
                ?? throw new SmokeAssertException("回炉题没有选项。");
            firstOptions.BringIntoView();
            await Wait(160);
            _shell.UpdateLayout();
            List<Button> firstButtons = Descendants(firstOptions).OfType<Button>()
                .Where(button => button.IsVisible)
                .ToList();
            Require(firstButtons.Count == 3,
                $"回炉第 1 题应有 3 个选项，实际 {firstButtons.Count}。");
            int wrongIndex = shown!.AnswerIndex == 0 ? 1 : 0;
            Click(firstButtons[wrongIndex]);
            await Wait(260);
            TextBlock wrongFeedback = FindInPage<TextBlock>("GymFeedback")
                ?? throw new SmokeAssertException("回炉错题没有反馈。");
            Require(wrongFeedback.Text.Contains("已进回炉队列"),
                $"答错后没有提示进回炉队列：{wrongFeedback.Text}");
            Capture("22g-grammar-gym-review-feedback");
            Button wrongNext = FindInPage<Button>("GymNextButton")
                ?? throw new SmokeAssertException("回炉错题没有下一题。");
            Click(wrongNext);
            await Wait(220);

            for (int i = 0; i < 5; i++)
            {
                Border? done = FindInPage<Border>("GymFinishPanel");
                if (done?.Visibility == Visibility.Visible) break;
                ItemsControl options = FindInPage<ItemsControl>("GymOptions")
                    ?? throw new SmokeAssertException("回炉题没有选项。");
                options.BringIntoView();
                await Wait(160);
                _shell.UpdateLayout();
                List<Button> optionButtons = Descendants(options).OfType<Button>()
                    .Where(button => button.IsVisible)
                    .ToList();
                Require(optionButtons.Count == 3,
                    $"回炉第 {i + 1} 题应有 3 个选项，实际 {optionButtons.Count}。");
                Click(optionButtons[0]);
                await Wait(240);
                Button next = FindInPage<Button>("GymNextButton")
                    ?? throw new SmokeAssertException("回炉题没有下一题。");
                Require(next.Visibility == Visibility.Visible,
                    $"回炉第 {i + 1} 题答完后没有下一题。");
                Click(next);
                await Wait(220);
            }

            Border finish = FindInPage<Border>("GymFinishPanel")
                ?? throw new SmokeAssertException("回炉没有完成页。");
            Require(finish.Visibility == Visibility.Visible, "回炉答完后没有进入完成页。");
            TextBlock summary = FindInPage<TextBlock>("GymFinishSummary")
                ?? throw new SmokeAssertException("回炉完成页没有摘要。");
            Require(summary.Text.Contains("回炉") && summary.Text.Contains("待回炉"),
                $"回炉完成页摘要不完整：{summary.Text}");
            Capture("22g-grammar-gym-review-finish");

            progress.Today = DateTime.Today;
            progress.TodayCount = GrammarDrillProgress.DailyGoal;
            DataStore.Save();
            Go("grammar");
            await Wait(500);
            TextBlock goalText = FindInPage<TextBlock>("GymGoalText")
                ?? throw new SmokeAssertException("语法刷题没有每日目标文案。");
            Require(goalText.Text.Contains("今日目标已完成"),
                $"达到 30 题后目标文案没有完成态：{goalText.Text}");
            goalBar = FindInPage<ProgressBar>("GymGoalProgress")
                ?? throw new SmokeAssertException("刷新后没有每日目标进度。");
            Require(Math.Abs(goalBar.Value - GrammarDrillProgress.DailyGoal) < 0.1,
                $"达到 30 题后进度条没满：{goalBar.Value}");
            Capture("22g-grammar-gym-goal");
        });
    }

    private async Task TestGrammarSpeakAsync()
    {
        await Step("语法开口 · 先说再对照", async () =>
        {
            Go("grammar");
            await Wait(500);
            Button entry = FindInPage<Button>("GymSpeakButton")
                ?? throw new SmokeAssertException("语法页没有开口入口。");
            Require(entry.Visibility == Visibility.Visible, "开口入口不可见。");
            Require(TextOf(entry.Content).Contains("开口"), $"开口入口文案异常：{entry.Content}");
            Click(entry);
            await Wait(450);

            Border panel = FindInPage<Border>("SpeakPanel")
                ?? throw new SmokeAssertException("语法开口没有练习面板。");
            Require(panel.Visibility == Visibility.Visible, "点开口入口后没有进入练习。");
            TextBlock counter = FindInPage<TextBlock>("SpeakCounterText")
                ?? throw new SmokeAssertException("开口题没有题号。");
            Require(counter.Text.Contains("/ 3"), $"开口模式题号不是 3 句：{counter.Text}");
            TextBlock chinese = FindInPage<TextBlock>("SpeakChinese")
                ?? throw new SmokeAssertException("开口题没有中文提示。");
            Require(chinese.Text.Length > 0, "开口题的中文提示为空。");
            Border englishPanel = FindInPage<Border>("SpeakEnglishPanel")
                ?? throw new SmokeAssertException("开口题没有原句面板。");
            Require(englishPanel.Visibility == Visibility.Collapsed, "没点「看原句」前原句就露出来了。");
            Capture("22h-grammar-speak-prompt");

            for (int i = 0; i < 3; i++)
            {
                Button reveal = FindInPage<Button>("SpeakRevealButton")
                    ?? throw new SmokeAssertException("开口题没有「看原句」。");
                Require(reveal.Visibility == Visibility.Visible,
                    $"开口第 {i + 1} 句没有「看原句」。");
                Click(reveal);
                await Wait(240);
                TextBlock english = FindInPage<TextBlock>("SpeakEnglish")
                    ?? throw new SmokeAssertException("开口题没有英文原句。");
                Require(english.Text.Length > 0, $"开口第 {i + 1} 句的原句为空。");
                if (i == 0) Capture("22h-grammar-speak-reveal");

                Button smooth = FindInPage<Button>("SpeakSmoothButton")
                    ?? throw new SmokeAssertException("开口题没有「说顺了」。");
                Require(smooth.Visibility == Visibility.Visible,
                    $"开口第 {i + 1} 句没有「说顺了」。");
                Click(smooth);
                await Wait(260);
                TextBlock feedback = FindInPage<TextBlock>("SpeakFeedback")
                    ?? throw new SmokeAssertException("开口题没有反馈。");
                Require(feedback.Text.Contains("记下了") && feedback.Text.Contains("XP"),
                    $"开口第 {i + 1} 句反馈不完整：{feedback.Text}");
                Button next = FindInPage<Button>("SpeakNextButton")
                    ?? throw new SmokeAssertException("开口题没有下一句。");
                Require(next.Visibility == Visibility.Visible,
                    $"开口第 {i + 1} 句说顺后没有下一句。");
                Click(next);
                await Wait(240);
            }

            Border finish = FindInPage<Border>("SpeakFinishPanel")
                ?? throw new SmokeAssertException("开口练没有完成页。");
            Require(finish.Visibility == Visibility.Visible, "三句说顺后没有进入完成页。");
            TextBlock score = FindInPage<TextBlock>("SpeakFinishScore")
                ?? throw new SmokeAssertException("开口完成页没有分数。");
            Require(score.Text.Contains("/ 3"), $"开口完成页分数不是 3 句：{score.Text}");
            TextBlock summary = FindInPage<TextBlock>("SpeakFinishSummary")
                ?? throw new SmokeAssertException("开口完成页没有摘要。");
            Require(summary.Text.Contains("说顺 3") && summary.Text.Contains("口语累计"),
                $"开口完成页摘要不完整：{summary.Text}");
            Require(DataStore.Data.GrammarSpeak.Total >= 3
                    && DataStore.Data.GrammarSpeak.Smooth >= 3,
                $"开口进度没写入：总 {DataStore.Data.GrammarSpeak.Total}，说顺 {DataStore.Data.GrammarSpeak.Smooth}");
            Capture("22h-grammar-speak-finish");

            Button again = FindInPage<Button>("SpeakAgainButton")
                ?? throw new SmokeAssertException("开口完成页没有再来 3 句。");
            Click(again);
            await Wait(420);
            Button revealSecond = FindInPage<Button>("SpeakRevealButton")
                ?? throw new SmokeAssertException("第二轮开口没有「看原句」。");
            Click(revealSecond);
            await Wait(220);
            Button retry = FindVisibleButton("还卡 · 再练一遍")
                ?? throw new SmokeAssertException("开口题没有「还卡 · 再练一遍」。");
            Click(retry);
            await Wait(240);
            englishPanel = FindInPage<Border>("SpeakEnglishPanel")
                ?? throw new SmokeAssertException("还卡后找不到原句面板。");
            Require(englishPanel.Visibility == Visibility.Collapsed,
                "点「还卡」后原句没有收起。");
            Require(FindInPage<Button>("SpeakRevealButton")?.Visibility == Visibility.Visible,
                "点「还卡」后没有重新出现「看原句」。");
            TextBlock retryFeedback = FindInPage<TextBlock>("SpeakFeedback")
                ?? throw new SmokeAssertException("还卡后没有提示。");
            Require(retryFeedback.Text.Contains("跟着读两遍"), $"还卡提示不对：{retryFeedback.Text}");
            Capture("22h-grammar-speak-retry");

            Button revealAgain = FindInPage<Button>("SpeakRevealButton")
                ?? throw new SmokeAssertException("还卡后没有「看原句」。");
            Click(revealAgain);
            await Wait(220);
            Button skip = FindVisibleButton("先跳过")
                ?? throw new SmokeAssertException("开口题没有「先跳过」。");
            Click(skip);
            await Wait(260);
            TextBlock skipFeedback = FindInPage<TextBlock>("SpeakFeedback")
                ?? throw new SmokeAssertException("跳过后没有反馈。");
            Require(skipFeedback.Text.Contains("参与奖"), $"跳过反馈不对：{skipFeedback.Text}");
            Require(DataStore.Data.GrammarSpeak.Total >= 4,
                $"跳过后口语总数没有增加：{DataStore.Data.GrammarSpeak.Total}");

            Button back = FindVisibleButton("← 语法微课")
                ?? throw new SmokeAssertException("开口页没有返回语法微课。");
            Click(back);
            await Wait(400);
            Require(FindInPage<StackPanel>("BrowserPanel")?.Visibility == Visibility.Visible,
                "开口练后没有回到语法微课列表。");
            Require(FindInPage<Border>("SpeakPanel")?.Visibility == Visibility.Collapsed,
                "开口练后练习面板没有收起。");
        });
    }

    private async Task TestGrammarEntryAsync()
    {
        await Step("语法微课 · 首页与课程库入口", async () =>
        {
            Go("home");
            await Wait(500);
            Button home = FindInPage<Button>("GrammarButton")
                ?? throw new SmokeAssertException("首页没有语法微课入口。");
            TextBlock homeProgress = FindInPage<TextBlock>("GrammarProgressText")
                ?? throw new SmokeAssertException("首页语法微课入口没有进度。");
            Require(homeProgress.Text.Contains("/ 12 节"),
                $"首页语法进度格式不对：{homeProgress.Text}");
            home.BringIntoView();
            await Wait(220);
            Click(home);
            await Wait(500);
            Require(Host.Content is GrammarView,
                $"点首页语法入口后是 {TypeName(Host.Content)}，不是语法微课。");

            Go("courses");
            await Wait(500);
            Button course = FindInPage<Button>("CourseGrammarButton")
                ?? throw new SmokeAssertException("课程库没有语法微课入口。");
            TextBlock courseProgress = FindInPage<TextBlock>("CourseGrammarText")
                ?? throw new SmokeAssertException("课程库语法入口没有进度。");
            Require(courseProgress.Text.Contains("/ 12 节"),
                $"课程库语法进度格式不对：{courseProgress.Text}");
            Click(course);
            await Wait(500);
            Require(Host.Content is GrammarView,
                $"点课程库语法入口后是 {TypeName(Host.Content)}，不是语法微课。");
            Capture("22f-grammar-entry");
        });
    }


    private async Task TestPairGroupsAsync()
    {
        await Step("高频词 · 全部易混词组", async () =>
        {
            Go("vocab");
            await Wait(500);
            Button expand = FindInPage<Button>("PairExpandButton")
                            ?? throw new SmokeAssertException("找不到 PairExpandButton。");
            Click(expand);
            await Wait(1200);
            ItemsControl list = FindInPage<ItemsControl>("GroupList")
                                ?? throw new SmokeAssertException("找不到 GroupList。");
            Require(list.Items.Count == 70, $"展开后易混词组不是 70 组：{list.Items.Count}");
            list.BringIntoView();
            await Wait(600);
            Capture("05b-vocab-all-groups");
            Click(expand);
            await Wait(500);
            Require(list.Items.Count == 18, $"收起后没有回到 18 组：{list.Items.Count}");
        });
    }

    private async Task TestVocabAsync()
    {
        string actualWord = "";

        await Step("背单词 · 四级分段入口", async () =>
        {
            Go("vocab");
            await Wait(500);
            ItemsControl cet4 = FindInPage<ItemsControl>("Cet4ChunkList")
                                ?? throw new SmokeAssertException("找不到 Cet4ChunkList。");
            Require(cet4.Items.Count == 5,
                $"四级词库应切成 5 段，实际 {cet4.Items.Count} 段。");
            TextBlock line = FindInPage<TextBlock>("Cet4StatLine")
                             ?? throw new SmokeAssertException("找不到 Cet4StatLine。");
            Require(line.Text.Contains("5 段"), $"四级分类说明没有写分段：{line.Text}");
            cet4.BringIntoView();
            await Wait(550);
            Capture("28a-vocab-cet4");

            Button learn = FindVisibleButton("学这一段")
                           ?? throw new SmokeAssertException("四级分段卡里没有「学这一段」。");
            Click(learn);
            await Wait(650);
            Require(Host.Content is LearnView || Host.Content is PracticeView,
                $"点「学这一段」后是 {TypeName(Host.Content)}，不是学习/练习页。");
            Go("vocab");
            await Wait(450);
        });

        await Step("背单词 · 自评流程", async () =>
        {
            Go("vocab");
            await Wait(500);
            Button start = FindVisibleButton("背今天的词")
                           ?? throw new SmokeAssertException("找不到「背今天的词」。");
            Click(start);
            await Wait(700);
            FrameworkElement memoryPanel = FindInPage<FrameworkElement>("MemoryPanel")
                                           ?? throw new SmokeAssertException("找不到 MemoryPanel。");
            Require(memoryPanel.Visibility == Visibility.Visible, "背单词面板没有打开。");
            Capture("28-vocab-memory-prompt");

            Button reveal = FindVisibleButton("显示释义")
                            ?? throw new SmokeAssertException("找不到「显示释义」。");
            Click(reveal);
            await Wait(450);
            FrameworkElement answer = FindInPage<FrameworkElement>("MemoryAnswer")
                                      ?? throw new SmokeAssertException("找不到 MemoryAnswer。");
            Require(answer.Visibility == Visibility.Visible, "点显示释义后答案区没有出现。");
            TextBlock word = FindInPage<TextBlock>("MemoryWord")
                             ?? throw new SmokeAssertException("找不到 MemoryWord。");
            actualWord = word.Text.Trim();
            Require(actualWord.Length > 0, "自评模式没有显示英文词。");
            Capture("29-vocab-memory-answer");
        });

        await Step("背单词 · 打字模式", async () =>
        {
            RadioButton typeMode = FindInPage<RadioButton>("MemoryTypeRadio")
                                   ?? throw new SmokeAssertException("找不到 MemoryTypeRadio。");
            ClickRadio(typeMode);
            await Wait(450);
            FrameworkElement typingPanel = FindInPage<FrameworkElement>("MemoryTypingPanel")
                                           ?? throw new SmokeAssertException("找不到 MemoryTypingPanel。");
            Require(typingPanel.Visibility == Visibility.Visible, "切到打字模式后输入面板没有出现。");
            TextBlock word = FindInPage<TextBlock>("MemoryWord")
                             ?? throw new SmokeAssertException("找不到 MemoryWord。");
            Require(word.Text.Contains('_'), $"打字模式没有遮住英文：{word.Text}");
            TextBox box = FindInPage<TextBox>("MemoryTypingBox")
                         ?? throw new SmokeAssertException("找不到 MemoryTypingBox。");
            box.Text = actualWord;
            Button check = FindInPage<Button>("MemoryTypingCheckButton")
                           ?? throw new SmokeAssertException("找不到 MemoryTypingCheckButton。");
            Click(check);
            await Wait(450);
            TextBlock feedback = FindInPage<TextBlock>("MemoryTypingFeedback")
                                 ?? throw new SmokeAssertException("找不到 MemoryTypingFeedback。");
            Require(feedback.Text.Contains("✓") || feedback.Text.Contains("拼对"),
                $"输入正确拼写后没有通过：{feedback.Text}");
            Require(word.Text.Trim() == actualWord, $"检查后没有揭示正确拼写：{word.Text}");
            Capture("30-vocab-memory-typing");

            Button next = FindInPage<Button>("MemoryTypingNextButton")
                          ?? throw new SmokeAssertException("找不到 MemoryTypingNextButton。");
            Click(next);
            await Wait(450);

            // 回到自评模式，补测「认识」路径。
            RadioButton selfMode = FindInPage<RadioButton>("MemorySelfRadio")
                                   ?? throw new SmokeAssertException("找不到 MemorySelfRadio。");
            ClickRadio(selfMode);
            await Wait(450);
            Button reveal = FindVisibleButton("显示释义")
                            ?? throw new SmokeAssertException("找不到「显示释义」。");
            Click(reveal);
            await Wait(400);
            Button known = FindInPage<Button>("MemoryKnownButton")
                           ?? throw new SmokeAssertException("找不到 MemoryKnownButton。");
            Require(known.Visibility == Visibility.Visible, "答案区没有「认识」按钮。");
            Click(known);
            await Wait(450);

            Button close = FindVisibleButton("← 回词库")
                           ?? throw new SmokeAssertException("找不到「回词库」。");
            Click(close);
            await Wait(500);
            FrameworkElement? closedPanel = FindInPage<FrameworkElement>("MemoryPanel");
            Require(closedPanel != null && closedPanel.Visibility == Visibility.Collapsed,
                "回词库后 MemoryPanel 仍显示。");
        });

        await Step("背单词 · 查词关系图", async () =>
        {
            Go("vocab");
            await Wait(500);
            Button graphButton = FindVisibleButton("查词 · 关系图")
                                 ?? throw new SmokeAssertException("找不到「查词 · 关系图」。");
            Click(graphButton);
            await Wait(700);
            FrameworkElement graphPanel = FindInPage<FrameworkElement>("GraphPanel")
                                          ?? throw new SmokeAssertException("找不到 GraphPanel。");
            Require(graphPanel.Visibility == Visibility.Visible, "关系图没有打开。");
            ListBox index = FindInPage<ListBox>("WordIndexList")
                            ?? throw new SmokeAssertException("找不到 WordIndexList。");
            Require(index.Items.Count > 0, "关系图词索引为空。");
            Capture("31-vocab-graph");
            Button back = FindVisibleButton("← 返回")
                         ?? throw new SmokeAssertException("找不到「返回」。");
            Click(back);
            await Wait(500);
            Require(graphPanel.Visibility == Visibility.Collapsed, "关系图没有关闭。");
        });
    }

    private async Task TestWordListAsync()
    {
        await Step("词表 · 搜索与筛选", async () =>
        {
            Go("wordlist");
            await Wait(500);
            TextBox search = FindInPage<TextBox>("SearchBox")
                             ?? throw new SmokeAssertException("找不到 SearchBox。");
            search.Text = "because";
            await Wait(500);
            ListBox list = FindInPage<ListBox>("WordList")
                           ?? throw new SmokeAssertException("找不到 WordList。");
            TextBlock count = FindInPage<TextBlock>("CountText")
                              ?? throw new SmokeAssertException("找不到 CountText。");
            Require(list.Items.Count > 0, "搜索 because 没有结果。");
            Require(count.Text.Contains("词"), $"搜索结果计数异常：{count.Text}");
            Capture("32-wordlist-search");
            search.Clear();
            await Wait(350);
        });

        await Step("词表 · 词形变化", async () =>
        {
            TextBox search = FindInPage<TextBox>("SearchBox")
                             ?? throw new SmokeAssertException("找不到 SearchBox。");
            search.Text = "book";
            await Wait(600);
            StackPanel detail = FindInPage<StackPanel>("DetailPanel")
                                ?? throw new SmokeAssertException("找不到 DetailPanel。");
            string text = string.Join(" ", Descendants(detail).OfType<TextBlock>().Select(block => block.Text));
            Require(text.Contains("词形变化"), "词表详情没有显示词形变化区。");
            Require(text.Contains("books"), $"词表详情没有显示 book 的复数：{text}");
            Require(text.Contains("booked"), $"词表详情没有显示 book 的过去式：{text}");
            Capture("06b-wordlist-forms");
            search.Clear();
            await Wait(450);
        });

        await Step("词表 · 排序与易混筛选", async () =>
        {            Button sort = FindInPage<Button>("SortButton")
                          ?? throw new SmokeAssertException("找不到 SortButton。");
            string before = TextOf(sort.Content);
            Click(sort);
            await Wait(350);
            Require(TextOf(sort.Content) != before,
                $"排序按钮点击后没有变化：{before}");
            Capture("33-wordlist-sorted");

            ToggleButton confusable = FindInPage<ToggleButton>("ConfusableToggle")
                                       ?? throw new SmokeAssertException("找不到 ConfusableToggle。");
            bool beforeChecked = confusable.IsChecked == true;
            confusable.IsChecked = !beforeChecked;
            Click(confusable);
            await Wait(450);
            Require((confusable.IsChecked == true) != beforeChecked, "易混筛选没有切换。");
            // 取消筛选，避免留下测试筛选状态。
            if (confusable.IsChecked == true)
            {
                confusable.IsChecked = false;
                Click(confusable);
                await Wait(350);
            }
        });
    }

    private async Task TestStatsAsync()
    {
        await Step("学习数据 · 折线/柱状/饼图切换", async () =>
        {
            Go("stats");
            await Wait(500);
            Canvas line = FindInPage<Canvas>("WeekLinePanel")
                          ?? throw new SmokeAssertException("找不到 WeekLinePanel。");
            FrameworkElement bar = FindInPage<FrameworkElement>("WeekBarPanel")
                                   ?? throw new SmokeAssertException("找不到 WeekBarPanel。");
            Canvas pie = FindInPage<Canvas>("WeekPiePanel")
                         ?? throw new SmokeAssertException("找不到 WeekPiePanel。");
            Require(line.Visibility == Visibility.Visible, "默认没有显示折线图。");
            Require(line.Children.Count > 0, "折线图没有画出任何元素。");
            Capture("34b-stats-line");

            RadioButton pieButton = FindInPage<RadioButton>("WeekPieButton")
                                    ?? throw new SmokeAssertException("找不到 WeekPieButton。");
            ClickRadio(pieButton);
            await Wait(500);
            Require(pie.Visibility == Visibility.Visible, "切到饼图后 WeekPiePanel 没有显示。");
            Require(pie.Children.Count > 0, "饼图没有画出任何元素。");
            Capture("34c-stats-pie");

            RadioButton barButton = FindInPage<RadioButton>("WeekBarButton")
                                    ?? throw new SmokeAssertException("找不到 WeekBarButton。");
            ClickRadio(barButton);
            await Wait(450);
            Require(bar.Visibility == Visibility.Visible, "切回柱状图后 WeekBarPanel 没有显示。");

            ClickRadio(FindInPage<RadioButton>("WeekLineButton")
                       ?? throw new SmokeAssertException("找不到 WeekLineButton"));
            await Wait(350);
        });

        await Step("学习数据 · 两个展开面板", async () =>
        {
            Go("stats");
            await Wait(500);
            Button week = FindInPage<Button>("WeekToggle")
                         ?? throw new SmokeAssertException("找不到 WeekToggle。");
            Click(week);
            await Wait(400);
            StackPanel weekPanel = FindInPage<StackPanel>("WeekDetailPanel")
                                   ?? throw new SmokeAssertException("找不到 WeekDetailPanel。");
            Require(weekPanel.Visibility == Visibility.Visible, "周统计没有展开。");
            Capture("34-stats-week");
            Click(week);
            await Wait(350);
            Require(weekPanel.Visibility == Visibility.Collapsed, "周统计没有收起。");

            Button deck = FindInPage<Button>("DeckProgressToggle")
                          ?? throw new SmokeAssertException("找不到 DeckProgressToggle。");
            Click(deck);
            await Wait(400);
            StackPanel deckPanel = FindInPage<StackPanel>("DeckProgressPanel")
                                   ?? throw new SmokeAssertException("找不到 DeckProgressPanel。");
            Require(deckPanel.Visibility == Visibility.Visible, "课程进度没有展开。");
            Capture("35-stats-deck");
            Click(deck);
            await Wait(350);
            Require(deckPanel.Visibility == Visibility.Collapsed, "课程进度没有收起。");
        });
    }

    private async Task TestSettingsAsync()
    {
        await Step("设置 · 主题切换", async () =>
        {
            Go("settings");
            await Wait(500);
            WrapPanel themePanel = FindInPage<WrapPanel>("ThemePanel")
                                   ?? throw new SmokeAssertException("找不到 ThemePanel。");
            Button? glass = Descendants(themePanel).OfType<Button>()
                .FirstOrDefault(button => TextOf(button.Content) == "毛玻璃 · iOS 风");
            Require(glass != null, "主题列表里没有毛玻璃。");
            Click(glass!);
            await Wait(500);
            Require((FindInPage<TextBlock>("CurrentThemeText")?.Text ?? "").Contains("当前：毛玻璃"),
                "切换到毛玻璃后没有当前主题提示。");
            Capture("36-settings-theme-glass");

            Button? bubu = Descendants(themePanel).OfType<Button>()
                .FirstOrDefault(button => TextOf(button.Content) == "一二布布 · 软糖");
            Require(bubu != null, "主题列表里没有一二布布。");
            Click(bubu!);
            await Wait(500);
            StackPanel gallery = FindInPage<StackPanel>("BubuGallery")
                                 ?? throw new SmokeAssertException("找不到 BubuGallery。");
            Require(gallery.Visibility == Visibility.Visible, "切到布布主题后贴纸预览没有出现。");
            Require(Descendants(gallery).OfType<Image>().Count() >= 12,
                $"布布贴纸预览不足 12 张：{Descendants(gallery).OfType<Image>().Count()}。");
            Capture("36b-settings-bubu");

            Button? jelly = Descendants(themePanel).OfType<Button>()
                .FirstOrDefault(button => TextOf(button.Content) == "水感 · 拟态");
            Require(jelly != null, "主题列表里没有水感拟态。");
            Click(jelly!);
            await Wait(500);
            Require((FindInPage<TextBlock>("CurrentThemeText")?.Text ?? "").Contains("当前：水感 · 拟态"),
                "切换到水感拟态后没有当前主题提示。");
            Require(ThemeService.IsJelly, "水感拟态没有进入 Jelly 主题状态。");
            CornerRadius cardRadius = (CornerRadius)Application.Current.Resources["CardCornerRadius"];
            CornerRadius buttonRadius = (CornerRadius)Application.Current.Resources["ButtonCornerRadius"];
            Require(cardRadius.TopLeft >= 20 && buttonRadius.TopLeft >= 10,
                $"奶油软胶圆角没有放大：卡片 {cardRadius.TopLeft} / 按钮 {buttonRadius.TopLeft}。");
            Capture("36g-settings-jelly");
            Go("home");
            await Wait(600);
            Capture("36h-home-jelly");
            Go("settings");
            await Wait(400);
            themePanel = FindInPage<WrapPanel>("ThemePanel")
                         ?? throw new SmokeAssertException("返回设置后找不到 ThemePanel。");

            Button? sunrise = Descendants(themePanel).OfType<Button>()
                .FirstOrDefault(button => TextOf(button.Content) == "日出 · 油画");
            Require(sunrise != null, "主题列表里没有日出油画。");
            Click(sunrise!);
            await Wait(600);
            Require((FindInPage<TextBlock>("CurrentThemeText")?.Text ?? "").Contains("当前：日出"),
                "切到日出油画后没有当前主题提示。");
            Border art = Find<Border>("ArtBackdrop")
                         ?? throw new SmokeAssertException("找不到油画底图 ArtBackdrop。");
            Require(art.Visibility == Visibility.Visible, "日出油画主题没有铺开整窗底图。");
            Image artImage = Find<Image>("ArtBackdropImage")
                             ?? throw new SmokeAssertException("找不到油画底图图片。");
            Require(artImage.Source is BitmapImage bitmap && bitmap.UriSource?.OriginalString.Contains("sunrise") == true,
                "日出主题加载的不是日出底图。");
            Require(artImage.Opacity >= 0.99,
                $"日出背景画不是 100% 展示，当前 {artImage.Opacity:P0}。");
            Border headerScrim = Find<Border>("HeaderScrim")
                                 ?? throw new SmokeAssertException("找不到 HeaderScrim。");
            Require(headerScrim.Background is SolidColorBrush scrimBrush && scrimBrush.Color.A == 0,
                "日出主题页头仍有一层遮画的实色底。");
            Brush paper = (Brush)Application.Current.Resources["PaperBrush"];
            Brush limeFill = (Brush)Application.Current.Resources["LimeFillBrush"];
            Require(paper.Opacity >= 0.5 && paper.Opacity <= 0.7,
                $"日出纸面不是预期半透明，当前 {paper.Opacity:P0}。");
            Require(limeFill.Opacity < paper.Opacity,
                $"日出按钮底色没有比纸面更透：按钮 {limeFill.Opacity:P0} / 纸面 {paper.Opacity:P0}。");

            Border paintingControls = FindInPage<Border>("PaintingControls")
                                      ?? throw new SmokeAssertException("找不到油画可见度设置面板。");
            Require(paintingControls.Visibility == Visibility.Visible,
                "日出主题下没有出现油画可见度设置。");
            Slider paintingBackground = FindInPage<Slider>("PaintingBackgroundSlider")
                                        ?? throw new SmokeAssertException("找不到背景画滑杆。");
            Slider paintingPanel = FindInPage<Slider>("PaintingPanelSlider")
                                   ?? throw new SmokeAssertException("找不到面板/按钮滑杆。");

            paintingPanel.Value = 45;
            await Wait(400);
            Require(Math.Abs(((Brush)Application.Current.Resources["PaperBrush"]).Opacity - 0.45) < 0.03,
                "拖动面板滑杆后纸面透明度没有跟着变。");
            Require(((Brush)Application.Current.Resources["LimeFillBrush"]).Opacity < 0.4,
                "拖动面板滑杆后按钮底色没有跟着变透。");
            paintingBackground.Value = 80;
            await Wait(400);
            Require(Math.Abs(artImage.Opacity - 0.8) < 0.02,
                $"拖动背景滑杆后底图没有变成 80%，当前 {artImage.Opacity:P0}。");
            Capture("36c2-settings-sunrise-transparent");
            paintingBackground.Value = 100;
            paintingPanel.Value = 58;
            await Wait(400);

            Capture("36c-settings-sunrise");
            Go("home");
            await Wait(600);
            Capture("36e-home-sunrise");
            Go("settings");
            await Wait(400);
            themePanel = FindInPage<WrapPanel>("ThemePanel")
                         ?? throw new SmokeAssertException("返回设置后找不到 ThemePanel。");

            Button? sunset = Descendants(themePanel).OfType<Button>()
                .FirstOrDefault(button => TextOf(button.Content) == "日落 · 油画");
            Require(sunset != null, "主题列表里没有日落油画。");
            Click(sunset!);
            await Wait(600);
            Require((FindInPage<TextBlock>("CurrentThemeText")?.Text ?? "").Contains("当前：日落"),
                "切到日落油画后没有当前主题提示。");
            Require(art.Visibility == Visibility.Visible, "日落油画主题没有铺开整窗底图。");
            Require(artImage.Source is BitmapImage sunsetBitmap && sunsetBitmap.UriSource?.OriginalString.Contains("sunset") == true,
                "日落主题加载的不是日落底图。");
            Require(artImage.Opacity >= 0.99, "恢复背景 100% 后日落底图仍被调暗。");
            Require(((Brush)Application.Current.Resources["PaperBrush"]).Opacity is >= 0.5 and <= 0.7,
                "切换日落后纸面透明度没有保持半透明。");
            Require(((SolidColorBrush)Application.Current.Resources["HeaderInkBrush"]).Color.R > 200,
                "日落主题页头没有切成奶油浅色，深暮色上会看不清标题。");
            Capture("36d-settings-sunset");
            Go("home");
            await Wait(600);
            Capture("36f-home-sunset");
            Go("settings");
            await Wait(400);
            themePanel = FindInPage<WrapPanel>("ThemePanel")
                         ?? throw new SmokeAssertException("返回设置后找不到 ThemePanel。");

            Button? day = Descendants(themePanel).OfType<Button>()
                .FirstOrDefault(button => TextOf(button.Content) == "日间 · 纸感");
            Require(day != null, "主题列表里没有日间。");
            Click(day!);
            await Wait(500);
            Require((FindInPage<TextBlock>("CurrentThemeText")?.Text ?? "").Contains("当前：日间"),
                "恢复日间主题失败。");
        });

        await Step("设置 · 数据位置", async () =>
        {
            TextBlock path = FindInPage<TextBlock>("DataPathText")
                             ?? throw new SmokeAssertException("找不到 DataPathText。");
            Require(path.Text == AppPaths.DataRoot,
                $"设置页显示的数据路径不对：{path.Text}");

            TextBlock mode = FindInPage<TextBlock>("DataModeText")
                             ?? throw new SmokeAssertException("找不到 DataModeText。");
            Require(mode.Text.Length > 0, "数据模式说明为空。");
            await Wait(100);
        });

        await Step("设置 · 导出学习数据", async () =>
        {
            string zipPath = Path.Combine(_outDir, "export-test.zip");
            DataExportService.Export(zipPath);
            Require(File.Exists(zipPath), "没有生成导出 zip。");

            using ZipArchive archive = ZipFile.OpenRead(zipPath);
            Require(archive.Entries.Any(entry => entry.FullName == "state.json"),
                "导出包缺少 state.json。");
            Require(archive.Entries.Any(entry => entry.FullName == "settings.json"),
                "导出包缺少 settings.json。");
            Require(!archive.Entries.Any(entry =>
                    entry.FullName.Contains("WebView2", StringComparison.OrdinalIgnoreCase) ||
                    entry.FullName.Equals("ai-config.json", StringComparison.OrdinalIgnoreCase)),
                "导出包不应包含 WebView2 或 ai-config.json。");
            await Wait(100);
        });

        await Step("设置 · 导入学习数据", async () =>
        {
            string zipPath = Path.Combine(_outDir, "export-test.zip");
            string importRoot = Path.Combine(_outDir, "import-target");
            if (Directory.Exists(importRoot)) Directory.Delete(importRoot, recursive: true);
            Directory.CreateDirectory(importRoot);
            File.Copy(DataStore.DataFilePath, Path.Combine(importRoot, "state.json"), overwrite: true);

            DataImportService.Result result = DataImportService.Import(zipPath, importRoot);
            Require(File.Exists(Path.Combine(importRoot, "state.json")), "导入后没有 state.json。");
            Require(File.Exists(Path.Combine(importRoot, "settings.json")), "导入后没有 settings.json。");
            Require(result.BackupDirectory != null && Directory.Exists(result.BackupDirectory),
                "导入前没有生成旧数据备份。");
            Require(!File.Exists(Path.Combine(importRoot, "ai-config.json")),
                "导入不应写入 ai-config.json。");
            await Wait(100);
        });

        await Step("设置 · 自定义每日目标", async () =>
        {
            int oldGoal = DataStore.Data.DailyGoal;
            TextBox goal = FindInPage<TextBox>("GoalCustomBox")
                           ?? throw new SmokeAssertException("找不到 GoalCustomBox。");
            goal.Text = "17";
            Button apply = FindInPage<Button>("ApplyGoalButton")
                           ?? throw new SmokeAssertException("找不到 ApplyGoalButton。");
            Click(apply);
            await Wait(450);
            Require(DataStore.Data.DailyGoal == 17,
                $"自定义目标没有生效，当前 {DataStore.Data.DailyGoal}。");
            TextBlock hint = FindInPage<TextBlock>("GoalCustomHint")
                             ?? throw new SmokeAssertException("找不到 GoalCustomHint。");
            Require(hint.Visibility == Visibility.Collapsed,
                $"提交成功后不应显示错误提示：{hint.Text}");
            WrapPanel goalPanel = FindInPage<WrapPanel>("GoalPanel")
                                  ?? throw new SmokeAssertException("找不到 GoalPanel。");
            Require(Descendants(goalPanel).OfType<TextBlock>().Any(tb => tb.Text.Contains("现在：每天 17 句")),
                "自定义目标提交后没有刷新「现在」文案。");
            Capture("37-settings-goal");

            // 恢复默认值，避免影响同一测试会话后续的首页显示。
            Button? ten = FindVisibleButton("10 句");
            if (ten != null)
            {
                Click(ten);
                await Wait(400);
            }
            else
            {
                goal.Text = oldGoal.ToString();
                Click(apply);
                await Wait(350);
            }
        });
    }

    private async Task TestImportAsync()
    {
        await Step("自定义内容 · 示例与创建", async () =>
        {
            Go("import");
            await Wait(500);
            Button fill = FindVisibleButton("填入 20 句示例")
                          ?? throw new SmokeAssertException("找不到「填入 20 句示例」。");
            Click(fill);
            await Wait(400);
            TextBox content = FindInPage<TextBox>("ContentBox")
                              ?? throw new SmokeAssertException("找不到 ContentBox。");
            TextBlock live = FindInPage<TextBlock>("LiveCountText")
                             ?? throw new SmokeAssertException("找不到 LiveCountText。");
            Require(content.Text.Contains("I am happy."), "示例内容没有填进去。");
            Require(live.Text.Contains("20"), $"示例句数不正确：{live.Text}");
            Capture("38-import-sample");

            Button create = FindVisibleButton("创建课程")
                            ?? throw new SmokeAssertException("找不到「创建课程」。");
            Click(create);
            await Wait(600);
            TextBlock status = FindInPage<TextBlock>("StatusText")
                               ?? throw new SmokeAssertException("找不到 StatusText。");
            Require(status.Text.Contains("创建成功"), $"创建课程没有成功提示：{status.Text}");
            Require(DataStore.Data.CustomDecks.Any(deck => deck.Title == "我的入门 20 句"),
                "创建后在数据里找不到课程。");
            Capture("39-import-created");
        });

        await Step("自定义内容 · 导出一门课程", async () =>
        {
            Deck deck = DataStore.Data.CustomDecks.First(d => d.Title == "我的入门 20 句");
            Require(FindVisibleButton("导出") != null, "自定义课程列表里没有导出按钮。");

            string path = Path.Combine(_outDir, "custom-deck-export.json");
            DeckExportService.Export(deck, path);
            Require(File.Exists(path), "没有生成自定义课程 JSON。");

            string json = File.ReadAllText(path);
            Deck? roundTrip = DataStore.TryParseDeckFile(json);
            Require(roundTrip != null && roundTrip.Sentences.Count == deck.Sentences.Count,
                "导出的课程 JSON 无法完整读回。");
            await Wait(100);
        });
    }

    private async Task TestWorkspaceExtrasAsync()
    {
        await Step("句块拆解 · 三个子页签", async () =>
        {
            Go("chunks");
            await Wait(600);
            Require(Host.Content is ChunkView, $"句块页类型错误：{TypeName(Host.Content)}。");
            RadioButton lib = FindInPage<RadioButton>("TabLib")
                             ?? throw new SmokeAssertException("找不到 TabLib。");
            ClickRadio(lib);
            await Wait(400);
            FrameworkElement libPanel = FindInPage<FrameworkElement>("PanelLib")
                                        ?? throw new SmokeAssertException("找不到 PanelLib。");
            Require(libPanel.Visibility == Visibility.Visible, "积木仓库没有打开。");
            Capture("40-chunks-lib");

            RadioButton build = FindInPage<RadioButton>("TabBuild")
                                ?? throw new SmokeAssertException("找不到 TabBuild。");
            ClickRadio(build);
            await Wait(400);
            FrameworkElement buildPanel = FindInPage<FrameworkElement>("PanelBuild")
                                          ?? throw new SmokeAssertException("找不到 PanelBuild。");
            Require(buildPanel.Visibility == Visibility.Visible, "换块造句没有打开。");
            Capture("41-chunks-build");

            RadioButton split = FindInPage<RadioButton>("TabSplit")
                                ?? throw new SmokeAssertException("找不到 TabSplit。");
            ClickRadio(split);
            await Wait(350);
        });

        await Step("自由练习 · 跑一次拆词", async () =>
        {
            Go("lab");
            await Wait(500);
            Require(Host.Content is WordLabView, $"自由练习页类型错误：{TypeName(Host.Content)}。");
            TextBox source = FindInPage<TextBox>("SrcBox")
                             ?? throw new SmokeAssertException("找不到 SrcBox。");
            source.Text = "The old man was very tired after the long trip.";
            Button build = FindVisibleButton("拆成单词")
                           ?? throw new SmokeAssertException("找不到「拆成单词」。");
            Click(build);
            await Wait(500);
            WrapPanel bank = FindInPage<WrapPanel>("WordBank")
                             ?? throw new SmokeAssertException("找不到 WordBank。");
            Require(bank.Children.Count > 0, "拆成单词后词块区为空。");
            Capture("42-lab-built");
        });
    }

    private async Task TestAiTutorAsync()
    {
        await Step("AI 语法老师 · 页面与范围循环", async () =>
        {
            Go("ai");
            await Wait(1200);
            Require(Host.Content is AiTutorView,
                $"AI 语法老师页类型错误：{TypeName(Host.Content)}。");
            ContentControl pageCard = Find<ContentControl>("PageCard")
                                      ?? throw new SmokeAssertException("找不到 PageCard。");
            Require(pageCard.Style == (Style)_shell.FindResource("BarePageStyle"),
                "AI 语法老师没有保留专属整页，仍被套在卡片外框里。");
            Capture("43a-ai-page");
            Button? scope = FindInPage<Button>("ScopeButton");
            Require(scope != null, "AI 页找不到 ScopeButton。");
            string first = TextOf(scope!.Content);
            Click(scope);
            await Wait(400);
            string second = TextOf(scope.Content);
            Require(second.Contains("标准") || second.Contains("完整"),
                $"AI 页范围按钮没有切换：{first} → {second}");
            Capture("43-ai-scope");

            Button? inject = FindInPage<Button>("InjectButton");
            if (inject == null || !inject.IsEnabled)
                throw new SmokeSkipException("AI 页 WebView2 未就绪或注入按钮不可用；网络/登录不作为冒烟硬依赖。");
        });
    }

    private Task CheckPersistenceAsync()
    {
        string statePath = DataStore.DataFilePath;
        Require(File.Exists(statePath), $"测试结束但 state.json 不存在：{statePath}");
        string json = File.ReadAllText(statePath);
        Require(json.Length > 20, "state.json 内容异常为空。");

        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        Require(root.TryGetProperty("CustomDecks", out JsonElement decks) &&
                decks.ValueKind == JsonValueKind.Array &&
                decks.GetArrayLength() > 0,
            "自定义课程没有写入 state.json 的 CustomDecks。");
        bool found = decks.EnumerateArray().Any(deck =>
            deck.TryGetProperty("Title", out JsonElement title) &&
            title.ValueKind == JsonValueKind.String &&
            title.GetString() == "我的入门 20 句");
        Require(found, "state.json 里找不到「我的入门 20 句」。");
        Require(Directory.Exists(_dataRoot), $"测试数据目录不存在：{_dataRoot}");
        Log($"状态文件大小：{new FileInfo(statePath).Length} bytes");
        return Task.CompletedTask;
    }

    // ------------------------------------------------------------ 驱动窗口

    private ContentControl Host =>
        Find<ContentControl>("PageHost")
        ?? throw new SmokeAssertException("找不到 PageHost。");

    private string TypeName(object? value) => value == null ? "空" : value.GetType().Name;

    private void Go(string page)
    {
        FrameworkElement? navPanel = Find<Panel>("NavPanel");
        RadioButton? nav = navPanel == null
            ? null
            : Descendants(navPanel).OfType<RadioButton>()
                .FirstOrDefault(radio => string.Equals(radio.Tag as string, page, StringComparison.OrdinalIgnoreCase));
        if (nav != null)
        {
            nav.IsChecked = true;
            Click(nav);
        }
        else
        {
            _shell.NavigateTo(page);
        }
        _shell.UpdateLayout();
    }

    private T? Find<T>(string name) where T : FrameworkElement =>
        _shell.FindName(name) as T;

    private T? FindInPage<T>(string name) where T : FrameworkElement =>
        Host.Content is FrameworkElement page ? page.FindName(name) as T : null;

    private IEnumerable<Button> Buttons() =>
        Descendants(_shell).OfType<Button>();

    private Button? FindVisibleButton(string content) =>
        Buttons().FirstOrDefault(button =>
            button.IsVisible &&
            button.IsEnabled &&
            string.Equals(TextOf(button.Content), content, StringComparison.Ordinal));

    private Button? FindVisibleButtonByToolTip(string contains) =>
        Buttons().FirstOrDefault(button =>
            button.IsVisible &&
            button.IsEnabled &&
            button.ToolTip is string tooltip &&
            tooltip.Contains(contains, StringComparison.Ordinal));

    private static void Click(ButtonBase button)
    {
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button));
    }

    /// <summary>词卡「认识」后现在多了一步遮卡回忆；冒烟按真实用户路径答对再继续。</summary>
    private async Task CompleteRecallIfOpenAsync()
    {
        if (Host.Content is not LearnView learn) return;
        TextBox? input = FindInPage<TextBox>("RecallInput");
        if (input == null || !input.IsVisible) return;
        input.Text = learn.CurrentWordForSmoke;
        Button? check = FindInPage<Button>("RecallCheckButton");
        if (check is { Visibility: Visibility.Visible })
        {
            Click(check);
            await Wait(120);
        }
        Button? next = FindInPage<Button>("RecallNextButton");
        if (next is { Visibility: Visibility.Visible })
        {
            Click(next);
            await Wait(180);
        }
    }

    private static void ClickRadio(RadioButton radio)
    {
        radio.IsChecked = true;
        radio.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, radio));
    }

    private static void PressKey(FrameworkElement target, Key key)
    {
        PresentationSource? source = PresentationSource.FromVisual(target);
        if (source == null)
            throw new SmokeAssertException("无法给当前页面构造键盘事件。");
        var args = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key)
        {
            RoutedEvent = Keyboard.KeyDownEvent
        };
        target.RaiseEvent(args);
        Require(args.Handled, $"按键 {key} 没有被结算页快捷键处理。");
    }

    private static string TextOf(object? content) =>
        content is string text ? text.Trim() : content?.ToString()?.Trim() ?? "";

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int index = 0; index < count; index++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, index);
            yield return child;
            foreach (DependencyObject nested in Descendants(child))
                yield return nested;
        }
    }

    // ------------------------------------------------------------ 断言与报告

    private async Task<bool> Step(string name, Func<Task> action)
    {
        try
        {
            await action();
            Pass(name);
            return true;
        }
        catch (SmokeSkipException ex)
        {
            Skip(name, ex.Message);
            return true;
        }
        catch (Exception ex)
        {
            Fail(name, Describe(ex));
            TryCapture("FAIL-" + Slug(name));
            return false;
        }
    }

    private Task Step(string name, Action action) =>
        Step(name, () =>
        {
            action();
            return Task.CompletedTask;
        });

    private static string Describe(Exception ex) =>
        ex is SmokeAssertException ? ex.Message : ex.GetType().Name + "：" + ex.Message;

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new SmokeAssertException(message);
    }

    private static Task Wait(int milliseconds) => Task.Delay(milliseconds);

    private void Pass(string name, string detail = "")
    {
        _passed++;
        Record(name, Outcome.Pass, detail);
    }

    private void Fail(string name, string detail)
    {
        _failed++;
        Record(name, Outcome.Fail, detail);
    }

    private void Skip(string name, string detail)
    {
        _skipped++;
        Record(name, Outcome.Skip, detail);
    }

    private void Record(string name, Outcome outcome, string detail)
    {
        _results.Add(new CheckResult(name, outcome, detail));
        string tag = outcome switch { Outcome.Pass => "PASS", Outcome.Fail => "FAIL", _ => "SKIP" };
        Log($"[{tag}] {name}" + (detail.Length > 0 ? " | " + detail.Replace("\r", " ").Replace("\n", " ") : ""));
    }

    private void Log(string line)
    {
        try
        {
            File.AppendAllText(_logPath, line + Environment.NewLine, Encoding.UTF8);
        }
        catch
        {
            // 日志失败不能影响测试本身。
        }
    }

    private void TryCapture(string fileName)
    {
        try
        {
            Capture(fileName);
        }
        catch (Exception ex)
        {
            Log("截图失败：" + Describe(ex));
        }
    }

    private void Capture(string fileName)
    {
        _shell.UpdateLayout();
        double width = _shell.ActualWidth;
        double height = _shell.ActualHeight;
        if (width < 2 || height < 2)
            throw new SmokeSkipException($"窗口没有可见尺寸（{width:0}x{height:0}）。");

        DpiScale dpi = VisualTreeHelper.GetDpi(_shell);
        int pixelWidth = Math.Max(1, (int)Math.Round(width * dpi.DpiScaleX));
        int pixelHeight = Math.Max(1, (int)Math.Round(height * dpi.DpiScaleY));
        RenderTargetBitmap bitmap = new(
            pixelWidth,
            pixelHeight,
            96.0 * dpi.DpiScaleX,
            96.0 * dpi.DpiScaleY,
            PixelFormats.Pbgra32);
        bitmap.Render(_shell);

        PngBitmapEncoder encoder = new();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        string path = Path.Combine(_outDir, Slug(fileName) + ".png");
        using FileStream stream = File.Create(path);
        encoder.Save(stream);
        Log($"截图：{Path.GetFileName(path)}");
    }

    private static string Slug(string text)
    {
        StringBuilder builder = new();
        foreach (char character in text)
        {
            if (char.IsLetterOrDigit(character) || character is '-' or '_')
                builder.Append(character);
            else
                builder.Append('-');
        }
        string value = builder.ToString().Trim('-');
        return value.Length == 0 ? "shot" : value;
    }

    private int Complete()
    {
        TimeSpan elapsed = DateTime.Now - _startedAt;
        StringBuilder report = new();
        report.AppendLine("# SentenceGym 全功能冒烟测试");
        report.AppendLine();
        report.AppendLine($"- 开始：{_startedAt:yyyy-MM-dd HH:mm:ss}");
        report.AppendLine($"- 耗时：{elapsed.TotalSeconds:0.0} s");
        report.AppendLine($"- 结果：**通过 {_passed} · 失败 {_failed} · 跳过 {_skipped}**");
        report.AppendLine($"- 隔离数据目录：`{_dataRoot}`");
        report.AppendLine($"- 状态文件：`{DataStore.DataFilePath}`");
        report.AppendLine();
        report.AppendLine("| 结果 | 检查项 | 说明 |");
        report.AppendLine("|---|---|---|");
        foreach (CheckResult result in _results)
        {
            string tag = result.Outcome switch { Outcome.Pass => "PASS", Outcome.Fail => "FAIL", _ => "SKIP" };
            report.AppendLine($"| {tag} | {Escape(result.Name)} | {Escape(result.Detail)} |");
        }

        report.AppendLine();
        report.AppendLine("## 截图");
        report.AppendLine();
        foreach (string image in Directory.GetFiles(_outDir, "*.png").OrderBy(path => path))
        {
            report.AppendLine($"- `{Path.GetFileName(image)}`");
        }

        report.AppendLine();
        report.AppendLine("## 说明");
        report.AppendLine();
        report.AppendLine("- 测试从真实 WPF 控件发出 `ButtonBase.ClickEvent`，不是直接调用业务方法。");
        report.AppendLine("- `SENTENCEGYM_DATA_DIR` 指向独立测试目录；正式 `%LOCALAPPDATA%\\SentenceGym` 未参与写操作。");
        report.AppendLine("- 「重置学习数据」「删除课程」会弹原生确认框或清空测试现场，本次只做代码路径确认，不自动点击；外部浏览器/DeepSeek 官网依赖登录与网络，不作为冒烟硬依赖。");
        report.AppendLine("- WebView2 内容属于独立浏览器进程，WPF `RenderTargetBitmap` 截图只覆盖应用自身界面。");

        File.WriteAllText(_reportPath, report.ToString(), Encoding.UTF8);
        Log("");
        Log($"结果：通过 {_passed} · 失败 {_failed} · 跳过 {_skipped}");
        Log($"报告：{_reportPath}");
        return _failed == 0 ? 0 : 1;
    }

    private static string Escape(string text) =>
        text.Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ");
}
