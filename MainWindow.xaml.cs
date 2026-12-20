using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;
using System.Windows.Threading;
using SentenceGym.Controls;
using SentenceGym.Diagnostics;
using SentenceGym.Services;
using SentenceGym.Views;

namespace SentenceGym;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer _inboxTimer;
    private ScrollViewer? _pageEdgeScroll;
    private object? _pageEdgeContent;
    private int _lastLevel;
    /// <summary>上一次停在的整页；快练/对话退出时按这个回去，做到“玩完就走、不掉位置”。</summary>
    private string _lastPage = "home";
    private string _openPlayReturnPage = "";
	public AppData Data => DataStore.Data;

    /// <summary>最近一次真正进入练习的句子；AI 页用它作为「上次练习」。</summary>
    public SentenceItem? LastPracticeSentence { get; private set; }

    public void RememberPracticeSentence(SentenceItem sentence)
    {
        LastPracticeSentence = sentence;
    }

	public CourseTrack CourseTrack { get; set; } = CourseTrack.Starter;


	public MainWindow()
	{
		//IL_00a8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ad: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c1: Expected O, but got Unknown
		InitializeComponent();
		SpeechService.ConfigureVolume(UserSettings.Current.SpeechVolume);
		SpeechService.ConfigureRate(UserSettings.Current.SpeechRate);
		PageHost.LayoutUpdated += (_, _) => SyncPageEdge();
		PreviewKeyDown += MainWindow_PreviewKeyDown;
		GlassBackdrop.Visibility = ThemeService.IsGlass || ThemeService.IsBlue ? Visibility.Visible : Visibility.Collapsed;
		SyncArtBackdrop();
		SyncWaterBackdrop();
		BubuMini.Visibility = ThemeService.IsBubu ? Visibility.Visible : Visibility.Collapsed;
		BubuBearMini.Visibility = ThemeService.IsBubu ? Visibility.Visible : Visibility.Collapsed;
		BubuHeaderSticker.Visibility = ThemeService.IsBubu ? Visibility.Visible : Visibility.Collapsed;
		BubuBearCorner.Visibility = ThemeService.IsBubu ? Visibility.Visible : Visibility.Collapsed;
		DataStore.Load();
		HeaderDateText.Text = DateTime.Now.ToString("M 月 d 日 · dddd", CultureInfo.GetCultureInfo("zh-CN"));
		if (DataStore.LastLoadIssue.Length > 0)
		{
			InboxToastText.Text = DataStore.LastLoadIssue;
			InboxToast.Visibility = Visibility.Visible;
			BeginFadeToast();
		}
		((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)delegate
		{
			PollInbox(showToast: false);
		}, (DispatcherPriority)6, Array.Empty<object>());
		_inboxTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(30L)
		};
		_inboxTimer.Tick += delegate
		{
			PollInbox(showToast: true);
		};
		_inboxTimer.Start();
		NavigateTo("home");
		WarmNewsAsync();
		WarmParserAsync();
		string shot = Environment.GetEnvironmentVariable("SG_SHOT") ?? "";
		if (shot.Length == 0 && Environment.GetCommandLineArgs().Length > 1)
			shot = Environment.GetCommandLineArgs()[1];
		if (shot.Length <= 0)
		{
			return;
		}
		((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)delegate
		{
			switch (shot.ToLowerInvariant())
			{
			case "syntax":
				NavigateTo("syntax");
				break;
			case "vocab":
				NavigateToVocabGraph();
				break;
			case "review":
				NavigateTo("review");
				break;
			case "vocabhome":
				NavigateTo("vocab");
				break;
			case "roots":
				NavigateTo("roots");
				break;
			case "rootsdetail":
				NavigateTo("roots");
				Dispatcher.BeginInvoke(new Action(delegate
				{
					if (PageHost.Content is WordTreeView tree) tree.OpenFirstWord();
				}), DispatcherPriority.Background);
				break;
			case "wordlist":
				NavigateTo("wordlist");
				break;
			case "courses":
				NavigateTo("courses");
				break;
			case "pronunciation":
				NavigateTo("pronunciation");
				break;
			case "grammar":
				NavigateTo("grammar");
				break;
			case "course":
				NavigateTo("course");
				break;
			case "dashboard":
				NavigateTo("home");
				break;
			case "stats":
				NavigateTo("stats");
				break;
			case "settings":
				NavigateTo("settings");
				break;
			case "practice":
				StartVocabSession(1, 10);
				break;
			case "answer":
				StartVocabSession(1, 10);
				if (PageHost.Content is PracticeView practiceView)
				{
					practiceView.DebugShowAnswer();
				}
				break;
			case "smoke":
				RunSmokeTest();
				break;
			case "quick":
				StartQuickDrill(QuickDrillMode.Today);
				break;
			case "mix":
				StartQuickDrill(QuickDrillMode.Consolidation);
				break;
			case "dialogue":
				StartChatDialogue();
				break;
			default:
			{
				CoreWord? coreWord = VocabStore.AllWords.FirstOrDefault((CoreWord w) => string.Equals(w.Word, shot, StringComparison.OrdinalIgnoreCase));
				if (coreWord != null)
				{
					ShowLearn(new LearnView(this, new List<CoreWord> { coreWord }, "截图预览", 0));
				}
				break;
			}
			}
		}, (DispatcherPriority)6, Array.Empty<object>());
	}

	private async void WarmNewsAsync()
	{
		try
		{
			NewsRefreshResult result = await NewsService.RefreshTodayAsync(force: false);
			if (result.Cache == null) return;
			if (PageHost.Content is CoursesView courses) courses.LoadData();
		}
		catch
		{
			// 新闻是每日加餐，网络失败不能拖垮主课程
		}
	}

	private async void WarmParserAsync()
	{
		try
		{
			await ParserService.Shared.WarmUpAsync();
		}
		catch
		{
			// 解析引擎是阅读页的增强项，启动失败时阅读页会自动退回规则分析
		}
	}

	private void PollInbox(bool showToast)
	{
		List<string> imported = DataStore.ImportInbox();
		if (imported.Count == 0)
		{
			return;
		}
		if (showToast)
		{
			InboxToastText.Text = ((imported.Count == 1) ? imported[0] : $"{imported[0]} 等 {imported.Count} 组");
			InboxToast.Visibility = Visibility.Visible;
			BeginFadeToast();
		}
		if (!(PageHost.Content is PracticeView))
		{
			string tag = (NavPanel.Children.OfType<RadioButton>().FirstOrDefault((RadioButton r) => r.IsChecked.GetValueOrDefault())?.Tag as string) ?? "home";
			NavigateTo(tag);
		}
	}

	private void BeginFadeToast()
	{
		InboxToast.BeginAnimation(UIElement.OpacityProperty, null);
		InboxToast.Opacity = 1.0;
		DoubleAnimation fade = new DoubleAnimation(1.0, 0.0, TimeSpan.FromSeconds(0.4))
		{
			BeginTime = TimeSpan.FromSeconds(4L)
		};
		fade.Completed += delegate
		{
			InboxToast.Visibility = Visibility.Collapsed;
		};
		InboxToast.BeginAnimation(UIElement.OpacityProperty, fade);
	}

	public void NavigateToVocabGraph()
	{
		NavigateTo("vocab");
		if (PageHost.Content is VocabView vocab)
		{
			vocab.ShowGraph();
		}
	}

	/// <summary>练习页点 AI 时直接进 DeepSeek 网页版，当前句作为上下文带过去。</summary>
	public void OpenAiTutor(SentenceItem? sentence, string source = "练习句")
	{
		HideWordCard();
		SetImmersive(immersive: false);
		SetPageFrame(new Thickness(32.0, 14.0, 32.0, 26.0), card: false);
		PageHost.Content = new AiTutorView(this, sentence, source);
		SetHeader("AI 语法老师", "DeepSeek 网页版：登录一次，之后可以直接问；当前句已带到上方，点「带入 DeepSeek」写进输入框。");
		AnimatePage();
	}

	public void NavigateTo(string page, string? carrySentence = null)
	{
		HideWordCard();
		if (!(page == "practice"))
		{
			SetImmersive(immersive: false);
			switch (page)
			{
			case "course":
				PageHost.Content = new CourseView(this);
				SetHeader("课程", $"基础入门 {CourseStore.TotalWords()} 词顺着学；日常生活在中间补生活表达；四级拓展 {CourseStore.TotalWords(CourseTrack.Cet4)} 词自由补。");
				break;
			case "courses":
				PageHost.Content = new CoursesView(this);
				SetHeader("课程库", "挑一组句子，练到脱口而出。");
				break;
			case "pronunciation":
				PageHost.Content = new PronunciationView(this);
				SetHeader("发音专项", "先听清、再读顺；把容易混的音、重音和连读拆开练。");
				break;
			case "vocab":
				PageHost.Content = new VocabView(this);
				SetHeader("背单词", "高频三档打底，四级词库按序号分四段；先背最该背的，再补缺口。");
				break;
			case "wordlist":
				PageHost.Content = new WordListView(this);
				SetHeader("词表", "4,617 个内置词，按需要筛；点一行，右边看例句和关联。");
				break;
			case "roots":
				PageHost.Content = new WordTreeView(this);
				SetHeader("词汇生长树", "一个词根 / 词缀长出一串词：先认根，再一次记住；点单词听发音、看拆解。");
				break;
			case "review":
				PageHost.Content = new ReviewView(this);
				SetHeader("间隔复习", "在快忘记的时候，再见一面。");
				break;
			case "import":
				PageHost.Content = new ImportView(this);
				SetHeader("自定义内容", "把你真正想学的内容，变成练习。");
				break;
			case "stats":
				PageHost.Content = new StatsView(this);
				SetHeader("学习数据", "每一次练习，都算数。");
				break;
			case "ai":
				PageHost.Content = new AiTutorView(this, LastPracticeSentence);
				SetHeader("AI 语法老师", "DeepSeek 官网登录版：登录一次，之后直接问。");
				break;
			case "syntax":
			{
				SyntaxView syntaxView = new SyntaxView(this);
				PageHost.Content = syntaxView;
				SetHeader("成分分析", "先查词典，再按规则切槽位，标出主谓宾与主系表。");
				if (carrySentence is { Length: > 0 }) syntaxView.UseSentence(carrySentence);
				break;
			}
			case "grammar":
				PageHost.Content = new GrammarView(this);
				SetHeader("语法微课", "今天只走三步：看一课 → 刷 5 题 → 写 1 句。错了不扣分。");
				break;
			case "chunks":
			{
				ChunkView chunkView = new ChunkView(this);
				PageHost.Content = chunkView;
				SetHeader("句块拆解", "把一句拆成能直接说出口的积木。");
				if (carrySentence is { Length: > 0 }) chunkView.UseSentence(carrySentence);
				break;
			}
			case "lab":
			{
				WordLabView labView = new WordLabView(this);
				PageHost.Content = labView;
				SetHeader("自由练习", "拿一句真正想说的话，反复换着练。");
				if (carrySentence is { Length: > 0 }) labView.UseSentence(carrySentence);
				break;
			}
			case "settings":
				PageHost.Content = new SettingsView(this);
				SetHeader("设置", "连错几次给答案、答题页展示什么、每个动作按哪个键，都在这儿定。");
				break;
			default:
				page = "home";
				PageHost.Content = new DashboardView(this);
				SetHeader("今日练习", "把看懂，练成说得出。");
				break;
			}
			UpdateNav(page == "import" ? "courses" : page);
			_lastPage = page;
			// AI 语法老师保留专属整页；其余模块统一装进大卡片里打开。
			if (page == "ai") SetPageFrame(new Thickness(32.0, 14.0, 32.0, 26.0), card: false);
			bool workspace = page is "syntax" or "chunks" or "lab";
			WorkspaceBar.Visibility = workspace ? Visibility.Visible : Visibility.Collapsed;
			WsTabSyntax.IsChecked = page == "syntax";
			WsTabChunks.IsChecked = page == "chunks";
			WsTabLab.IsChecked = page == "lab";
			RefreshChrome();
			AnimatePage();
		}
	}

	public void StartLessonLearn(int lesson, CourseTrack track = CourseTrack.Starter)
	{
		CourseTrack = track;
		List<CoreWord> words = CourseStore.WordsOf(lesson, track).ToList();
		if (words.Count != 0)
		{
			string flow = UserSettings.Current.LessonFlowMode;
			if (flow == "practice" || (flow == "smart" && VocabStore.IsIntroducedAll(words)))
			{
				StartLessonSession(lesson, track);
				return;
			}
			string prefix = track switch
			{
				CourseTrack.Cet4 => "四级",
				CourseTrack.Daily => "生活",
				_ => "入门"
			};
			bool viewThenPractice = flow == "viewThenPractice";
			ShowLearn(new LearnView(this, words, $"{prefix} · 第 {lesson} 课", lesson, viewThenPractice));
		}
	}

	public void StartLessonSession(int lesson, CourseTrack track = CourseTrack.Starter)
	{
		CourseTrack = track;
		List<WordPracticeItem> session = CourseStore.BuildLessonSession(lesson, track);
		if (session.Count != 0)
		{
			StartWordPractice(session, $"{CourseStore.TrackTitle(track)} · 第 {lesson} 课", lesson);
		}
	}

	public void StartVocabLearn(int band, int count, bool pairOnly = false)
	{
		if (pairOnly)
		{
			StartVocabSession(band, count, pairOnly: true);
			return;
		}
		List<CoreWord> words = VocabStore.PickWords(band, count);
		if (words.Count != 0)
		{
			string title = ((band == 0) ? "高频词 · 混合" : $"高频词 · 第 {band} 档");
			if (VocabStore.IsIntroducedAll(words))
			{
				StartWordPractice(VocabStore.BuildPracticeForWords(words), title, 0);
			}
			else
			{
				ShowLearn(new LearnView(this, words, title, 0));
			}
		}
	}

	/// <summary>四级词库按段进入：没学过的先看词卡，学过的直接测。</summary>
	public void StartCet4Learn(int chunk, int count)
	{
		List<CoreWord> words = VocabStore.PickCet4Words(chunk, count);
		if (words.Count == 0) return;
		string title = $"四级词库 · 第 {chunk} 段";
		if (VocabStore.IsIntroducedAll(words))
			StartWordPractice(VocabStore.BuildPracticeForWords(words), title, 0);
		else
			ShowLearn(new LearnView(this, words, title, 0));
	}

	public void StartVocabSession(int band, int count, bool pairOnly = false)
	{
		List<WordPracticeItem> session = VocabStore.BuildPractice(band, count, pairOnly);
		if (session.Count != 0)
		{
			string title = (pairOnly ? "易混辨析" : ((band == 0) ? "高频词 · 混合" : $"高频词 · 第 {band} 档"));
			StartWordPractice(session, title, 0);
		}
	}

	public void StartWordReviewSession()
	{
		List<CoreWord> due = VocabStore.GetDueWords(20);
		if (due.Count == 0)
		{
			NavigateTo("review");
			return;
		}
		List<WordPracticeItem> session = VocabStore.BuildPracticeForWords(due);
		if (session.Count == 0)
		{
			NavigateTo("review");
		}
		else
		{
			StartWordPractice(session, "单词复习", 0);
		}
	}

	public void StartWordPracticeFromLearn(List<CoreWord> words, string title, int lesson)
	{
		List<WordPracticeItem> session = VocabStore.BuildPracticeForWords(words);
		if (session.Count != 0)
		{
			StartWordPractice(session, title, lesson);
		}
	}

	private void ShowLearn(LearnView view)
	{
		PageHost.Content = view;
		SetImmersive(immersive: true);
		AnimatePage();
	}

	public void ResumeLearn(LearnView view)
	{
		PageHost.Content = view;
		SetImmersive(immersive: true);
		view.ResumeAfterDictation();
	}

	public void StartExampleDictation(CoreWord word, LearnCard card, LearnView returnTo)
	{
		if (!string.IsNullOrWhiteSpace(card.Example))
		{
			SentenceItem item = new SentenceItem
			{
				Id = "dict:" + word.Id,
				English = card.Example,
				Chinese = (string.IsNullOrWhiteSpace(card.ExampleZh) ? card.Meaning : card.ExampleZh)
			};
			PracticeView view = new PracticeView(this, null, new List<SentenceItem> { item }, "听写 · " + card.Word,
				isReview: false, initialKind: PracticeKind.Dictation)
			{
				ReturnToLearn = returnTo
			};
			PageHost.Content = view;
			SetImmersive(immersive: true);
			AnimatePage();
		}
	}

	public void StartSingleWord(string wordId)
	{
		List<WordPracticeItem> session = VocabStore.BuildSinglePractice(wordId);
		if (session.Count != 0)
		{
			StartWordPractice(session, "单词精练", 0);
		}
	}

	/// <summary>统一错题重练：从筛选结果或今日到期账进入，先回想再看答案。</summary>
	public void StartMistakePractice(IReadOnlyList<MistakeRecord> records, string title)
	{
		List<MistakeRecord> list = records.Where(record => record != null).ToList();
		if (list.Count == 0) return;
		PageHost.Content = new MistakePracticeView(this, list, title);
		SetImmersive(immersive: false);
		SetHeader("错题重练", "先自己回答，再看答案；连续答对两次进 30 天回访，回访答错重新入账。");
		UpdateNav("review");
		RefreshChrome();
		AnimatePage();
	}

	private void StartWordPractice(List<WordPracticeItem> words, string title, int lesson)
	{
		PageHost.Content = new PracticeView(this, words, title, lesson, isReview: false);
		SetImmersive(immersive: true);
		AnimatePage();
	}

	public void StartDeckSession(Deck deck, bool forcePractice = false)
	{
		if (!forcePractice && MainlineService.NeedsCheck(deck))
		{
			StartCheckSession(deck);
			return;
		}
		if (deck.Sentences.Count != 0)
		{
			Data.LastDeckId = deck.Id;
			DataStore.Save();
			// 新闻课是整篇阅读：保存到“我的课程”后也从第一篇读到末篇，不再切成 8 句。
			List<SentenceItem> sentences = deck.IsNews ? deck.Sentences : MainlineService.BuildStationSession(deck);
			StartSession(deck, sentences, deck.Title, isReview: false);
		}
	}

	/// <summary>段末检查：从当前站随机抽 10 句，答对 8 句过站。</summary>
	public void StartCheckSession(Deck deck)
	{
		StationCheckSession? check = MainlineService.BuildCheckSession(deck);
		if (check == null)
		{
			StartDeckSession(deck, forcePractice: true);
			return;
		}
		Data.LastDeckId = deck.Id;
		DataStore.Save();
		StartSession(check.CheckDeck, check.CheckDeck.Sentences, check.CheckDeck.Title, isReview: false, check: check.Context);
	}

	public void StartSearchHit(Deck deck, SentenceItem sentence)
	{
		Data.LastDeckId = deck.Id;
		DataStore.Save();
		StartSession(deck, new List<SentenceItem> { sentence }, $"命中句 · {deck.Title}", isReview: false);
	}

	public void StartNewsArticle(NewsArticle article)
	{
		Deck deck = NewsService.ToArticleDeck(article, saved: false);
		if (deck.Sentences.Count == 0) return;
		StartSession(deck, deck.Sentences, article.Title, isReview: false);
	}

	public void ShowNewsArticle(NewsArticle article)
	{
		HideWordCard();
		PageHost.Content = new NewsArticleView(this, article);
		SetHeader(article.Title, $"{article.SourceName} · {article.Published} · 全文 {article.Sentences.Count} 句 · 点词查词");
		SetImmersive(immersive: false);
		// 标题已经在页头，正文从固定操作条开始，不再留第二层标题的空。
		SetPageFrame(new Thickness(32.0, 0.0, 32.0, 26.0), card: true);
		RefreshChrome();
		AnimatePage();
	}

	public void StartReviewSession()
	{
		List<(Deck, SentenceItem)> due = DataStore.GetDueItems(12);
		if (due.Count == 0)
		{
			NavigateTo("review");
			return;
		}
		StartSession(due[0].Item1, due.Select<(Deck, SentenceItem), SentenceItem>(((Deck Deck, SentenceItem Sentence) x) => x.Sentence).ToList(), "今日复习", isReview: true);
	}

	/// <summary>
	/// 一键「今天 10 分钟」：到期 5 句 → 错题 2 句 → 裸说 2 句，一局串完，中间不弹选择。
	/// 三段共用同一个练习窗口，只在换段时换题型和阶段提示。
	/// </summary>
	public void StartTenMinuteSession()
	{
		List<(Deck Deck, SentenceItem Sentence)> due = TodayPlanService.GetDueReviewItems(5);
		List<MistakeRecord> mistakes = TodayPlanService.GetMistakeItems(8)
			.Where(record => string.Equals(record.Kind, MistakeBook.Sentence, StringComparison.OrdinalIgnoreCase)
			                 && !string.IsNullOrWhiteSpace(record.ItemId)
			                 && !string.IsNullOrWhiteSpace(record.Answer))
			.Take(2)
			.ToList();
		List<(Deck Deck, SentenceItem Sentence)> keep = DataStore.GetConsolidationItems(2);

		var script = new PracticeScript { Deck = due.FirstOrDefault().Deck };

		if (due.Count > 0)
		{
			const string stage = "第 1 段 · 到期";
			foreach ((Deck deck, SentenceItem sentence) in due)
				script.Add(sentence, PracticeKind.Translate, stage, deck);
		}

		if (mistakes.Count > 0)
		{
			const string stage = "第 2 段 · 错题";
			foreach (MistakeRecord record in mistakes)
			{
				var item = new SentenceItem
				{
					Id = record.ItemId,
					English = record.Answer,
					Chinese = record.Prompt,
					Hint = ""
				};
				Deck? mistakeDeck = DataStore.AllDecks.FirstOrDefault(deck =>
					string.Equals(deck.Id, record.CourseId, StringComparison.OrdinalIgnoreCase));
				script.Add(item, PracticeKind.Translate, stage, mistakeDeck);
			}
		}

		if (keep.Count > 0)
		{
			const string stage = "第 3 段 · 裸说";
			foreach ((Deck deck, SentenceItem sentence) in keep)
			{
				script.Deck ??= deck;
				script.Add(sentence, PracticeKind.FreeTranslate, stage, deck);
			}
		}

		// 三段凑不满 6 句就用到期池补足，补到 9 句左右，别让「今天 10 分钟」一分钟就结束
		if (script.Count < 6)
		{
			foreach ((Deck deck, SentenceItem sentence) in DataStore.GetDueItems(9))
			{
				if (script.Count >= 9) break;
				script.Deck ??= deck;
				script.Add(sentence, PracticeKind.Translate, "补足 · 加练", deck);
			}
		}

		// 到期池也空（新账号 / 已清账）时，用当前主线这一组热身，保证 10 分钟真有内容
		if (script.Count < 6)
		{
			Deck? warmDeck = script.Deck ?? MainlineService.CurrentStation()?.Deck ?? DataStore.GetRecommendedDeck();
			if (warmDeck != null && !MainlineService.NeedsCheck(warmDeck))
			{
				script.Deck ??= warmDeck;
				foreach (SentenceItem sentence in MainlineService.BuildStationSession(warmDeck, 8))
				{
					script.Add(sentence, PracticeKind.Translate, "热身 · 本组", warmDeck);
					if (script.Count >= 8) break;
				}
			}
		}

		if (script.Count == 0)
		{
			StartQuickDrill(QuickDrillMode.Today);
			return;
		}

		PageHost.Content = new PracticeView(this, script.Deck, script,
			$"今天 10 分钟 · {script.Count} 句", isReview: true);
		SetImmersive(immersive: true);
		AnimatePage();
	}

	/// <summary>首页今日计划“到期”桶：只取到期句复习，跳过还在错题账里的句子。</summary>
	public void StartTodayDueSession()
	{
		List<(Deck Deck, SentenceItem Sentence)> picks = TodayPlanService.GetDueReviewItems(12);
		if (picks.Count == 0)
		{
			NavigateTo("review");
			return;
		}
		StartSession(picks[0].Deck, picks.Select(pair => pair.Sentence).ToList(), "今日到期", isReview: true);
	}

	/// <summary>首页今日计划“错题”桶：未掌握到期 + 已清账 30 天回访合并练。</summary>
	public void StartTodayMistakeSession()
	{
		IReadOnlyList<MistakeRecord> picks = TodayPlanService.GetMistakeItems(12);
		if (picks.Count == 0)
		{
			NavigateTo("review");
			return;
		}
		StartMistakePractice(picks, "今日错题");
	}

	/// <summary>
	/// 巩固包：从已掌握、还没到期的句子里抽 1–2 句再主动回忆。
	/// 不占用新句额度，答完按正常记忆账更新下一次复习。
	/// </summary>
	public bool StartConsolidationSession()
	{
		List<(Deck Deck, SentenceItem Sentence)> picks = DataStore.GetConsolidationItems(2);
		if (picks.Count == 0) return false;
		List<SentenceItem> sentences = picks.Select(pair => pair.Sentence).ToList();
		StartSession(null, sentences, $"巩固 · 已掌握 {sentences.Count} 句", isReview: true);
		return true;
	}

	private void StartSession(Deck? deck, List<SentenceItem> sentences, string title, bool isReview,
		StationCheckContext? check = null)
	{
		if (sentences.Count != 0)
		{
			PracticeKind initialKind = deck?.IsNews == true ? PracticeKind.Reading : PracticeKind.Translate;
			PageHost.Content = new PracticeView(this, deck, sentences, title, isReview, initialKind, check);
			SetImmersive(immersive: true);
			AnimatePage();
		}
	}

	public void ShowPracticeView(PracticeView view)
	{
		PageHost.Content = view;
		SetImmersive(immersive: true);
		AnimatePage();
	}

	private void SetImmersive(bool immersive)
	{
		Sidebar.Visibility = (immersive ? Visibility.Collapsed : Visibility.Visible);
		SideWidth.Width = (immersive ? new GridLength(0.0) : new GridLength(236.0));
		GlobalHeader.Visibility = (immersive ? Visibility.Collapsed : Visibility.Visible);
		SetPageFrame(immersive ? new Thickness(40.0, 28.0, 40.0, 28.0)
		                       : new Thickness(32.0, 14.0, 32.0, 26.0),
		             card: !immersive);
	}

	/// <summary>
	/// 一键快练：不进课程、不进复习页，直接把一屏一题摆上来。
	/// 这是“打开即玩”的入口，也给 F2 / Ctrl+K 做落点。
	/// </summary>
	public void StartQuickDrill(QuickDrillMode mode = QuickDrillMode.Today)
	{
		HideWordCard();
		_openPlayReturnPage = PageHost.Content is QuickDrillView or DialogueView ? _openPlayReturnPage : _lastPage;
		WorkspaceBar.Visibility = Visibility.Collapsed;
		PageHost.Content = new QuickDrillView(this, mode);
		SetHeader("60 秒快练", "一屏一道题，5 题一局；答过的题已经记账。");
		UpdateNav("");
		SetImmersive(immersive: true);
		AnimatePage();
	}

	/// <summary>
	/// 固定三轮对话：从聊天课里挑三组“问 + 答”，走完就是一段完整对话。
	/// </summary>
	public void StartChatDialogue()
	{
		HideWordCard();
		_openPlayReturnPage = PageHost.Content is QuickDrillView or DialogueView ? _openPlayReturnPage : _lastPage;
		WorkspaceBar.Visibility = Visibility.Collapsed;
		PageHost.Content = new DialogueView(this);
		SetHeader("三轮对话", "对方先说一句，你接一句；三问三答就是一段完整对话。");
		UpdateNav("");
		SetImmersive(immersive: true);
		AnimatePage();
	}

	private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
	{
		// 全局热键：不管在哪一页，都能一把开玩、一把退出。
		if (e.Key == Key.F2 || (e.Key == Key.K && Keyboard.Modifiers == ModifierKeys.Control))
		{
			if (PageHost.Content is QuickDrillView or DialogueView) return;
			e.Handled = true;
			StartQuickDrill(QuickDrillMode.Today);
		}
	}

	/// <summary>快练/对话的统一退出：回到进来之前的那一页，不把人扔回首页。</summary>
	public void ExitOpenPlay()
	{
		string back = string.IsNullOrWhiteSpace(_openPlayReturnPage) ? "home" : _openPlayReturnPage;
		_openPlayReturnPage = "";
		NavigateTo(back);
	}

	/// <summary>页面外框：普通模块是一张大卡片，练习/AI 这类专属页去掉边框铺满。</summary>
	private void SetPageFrame(Thickness margin, bool card)
	{
		CardStage.Margin = margin;
		PageCard.Style = (Style)FindResource(card ? "CardShadow" : "BarePageStyle");
		PageCard.Padding = card ? new Thickness(8.0) : new Thickness(0);
		if (card) PageCard.SetResourceReference(Control.BackgroundProperty, "PaperBrush");
		else PageCard.Background = Brushes.Transparent;
	}

	internal void SetHeader(string title, string subtitle)
	{
		PageTitleText.Text = title;
		PageSubtitleText.Text = subtitle;
		PageSubtitleText.Visibility = string.IsNullOrWhiteSpace(subtitle)
			? Visibility.Collapsed
			: Visibility.Visible;
	}

	private void UpdateNav(string page)
	{
		foreach (RadioButton item in NavPanel.Children.OfType<RadioButton>())
		{
			item.IsChecked = item.Tag as string == page;
		}
	}

	private async void RunSmokeTest()
	{
		int exitCode = 1;
		try
		{
			await Task.Delay(600);
			SmokeTestRunner runner = new(this);
			exitCode = await runner.RunAsync();
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine("Smoke test crashed: " + ex);
		}
		finally
		{
			Application.Current.Shutdown(exitCode);
		}
	}

	public void RefreshChrome()
	{
		DataStore.NormalizeToday();
		int today = Math.Min(Data.TodaySentences, Data.DailyGoal);
		double percent = ((Data.DailyGoal > 0) ? ((double)Data.TodaySentences * 100.0 / (double)Data.DailyGoal) : 0.0);
		SidebarStreak.Text = Data.StreakDays.ToString();
		const int xpPerLevel = 200;
		int level = Data.TotalXp / xpPerLevel + 1;
		int levelXp = Data.TotalXp % xpPerLevel;
		if (_lastLevel > 0 && level > _lastLevel) ClickSound.PlayLevelUp();
		_lastLevel = level;
		SidebarXpText.Text = $"{Data.TotalXp:N0} XP";
		SidebarLevelText.Text = $"Lv.{level}";
		SidebarXpBar.Value = levelXp * 100.0 / xpPerLevel;
		SidebarXpRule.Text = $"{levelXp} / {xpPerLevel} XP · 还差 {xpPerLevel - levelXp} 升 Lv.{level + 1}";
		SidebarXpRule.ToolTip = $"每 {xpPerLevel} XP 升一级；答对一句 +10 XP，连击最多再 +10。";
		SidebarGoalBar.Value = Math.Min(100.0, percent);
		bool goalDone = Data.TodaySentences >= Data.DailyGoal;
		SidebarGoalText.Text = (goalDone ? $"今日已完成 {Data.TodaySentences} 句" : $"今日 {today}/{Data.DailyGoal} 句");
		HeaderGoalText.Text = (goalDone ? "今日目标已完成" : $"今日 {today}/{Data.DailyGoal} 句");
	}

	private void Nav_Click(object sender, RoutedEventArgs e)
	{
		if ((sender as RadioButton)?.Tag is string page)
		{
			NavigateTo(page);
		}
	}

	/// <summary>一级导航只留五件；发音/词表/工作台这些收进「更多」，别天天抢眼睛。</summary>
	private void NavMore_Click(object sender, RoutedEventArgs e)
	{
		bool show = NavMorePanel.Visibility != Visibility.Visible;
		NavMorePanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
		NavMoreButton.Content = show ? "⋯  收起" : "⋯  更多";
	}

	public void RefreshThemeChrome()
	{
		ThemeService.Apply(UserSettings.Current.Theme);
		GlassBackdrop.Visibility = ThemeService.IsGlass || ThemeService.IsBlue ? Visibility.Visible : Visibility.Collapsed;
		SyncArtBackdrop();
		SyncWaterBackdrop();
		BubuMini.Visibility = ThemeService.IsBubu ? Visibility.Visible : Visibility.Collapsed;
		BubuBearMini.Visibility = ThemeService.IsBubu ? Visibility.Visible : Visibility.Collapsed;
		BubuHeaderSticker.Visibility = ThemeService.IsBubu ? Visibility.Visible : Visibility.Collapsed;
		BubuBearCorner.Visibility = ThemeService.IsBubu ? Visibility.Visible : Visibility.Collapsed;
		if (PageHost.Content is DashboardView dashboard) dashboard.RefreshTheme();
		RefreshChrome();
	}

	/// <summary>水感拟态主题才铺水景；其他主题立即把水景和动画停掉。</summary>
	private void SyncWaterBackdrop()
	{
		bool water = ThemeService.IsJelly;
		WaterBackdrop.Visibility = water ? Visibility.Visible : Visibility.Collapsed;
		WaterBackdrop.IsActive = water;
	}

	private void SyncArtBackdrop()
	{
		string? asset = ThemeService.PaintingAsset;
		// 油画主题不再给页头盖一块 85% 奶油实色；标题直接压在画上，只靠字色和留白。
		HeaderScrim.Background = Brushes.Transparent;
		PageSubtitleText.Foreground = (Brush)Application.Current.Resources["HeaderMutedBrush"];
		HeaderDateText.Foreground = (Brush)Application.Current.Resources["HeaderMutedBrush"];
		HeaderDivider.Background = (Brush)Application.Current.Resources["CardEdgeBrush"];
		ArtBackdrop.Visibility = asset == null ? Visibility.Collapsed : Visibility.Visible;
		ArtBackdropImage.Opacity = ThemeService.IsPainted ? ThemeService.PaintingBackgroundOpacity : 1.0;
		if (asset == null)
		{
			ArtBackdropImage.Source = null;
			return;
		}

		Uri uri = new(asset, UriKind.Absolute);
		if (ArtBackdropImage.Source is BitmapImage current && current.UriSource == uri) return;

		BitmapImage image = new();
		image.BeginInit();
		image.CacheOption = BitmapCacheOption.OnLoad;
		image.UriSource = uri;
		image.EndInit();
		image.Freeze();
		ArtBackdropImage.Source = image;
	}

	private void SyncPageEdge()
	{
		object? content = PageHost.Content;
		if (!ReferenceEquals(content, _pageEdgeContent) || (content != null && _pageEdgeScroll == null))
		{
			if (_pageEdgeScroll != null)
				_pageEdgeScroll.ScrollChanged -= PageEdge_ScrollChanged;

			_pageEdgeContent = content;
			_pageEdgeScroll = FindPrimaryScrollViewer();
			if (_pageEdgeScroll != null)
				_pageEdgeScroll.ScrollChanged += PageEdge_ScrollChanged;
		}

		Thickness hostMargin = CardStage.Margin;
		Thickness edgeMargin = new(hostMargin.Left, hostMargin.Top, hostMargin.Right, 0);
		Thickness bottomMargin = new(hostMargin.Left, 0, hostMargin.Right, hostMargin.Bottom);
		PageTopBlur.Margin = edgeMargin;
		PageTopFade.Margin = edgeMargin;
		PageBottomBlur.Margin = bottomMargin;
		PageBottomFade.Margin = bottomMargin;
		UpdatePageEdge();
	}

	private void PageEdge_ScrollChanged(object sender, ScrollChangedEventArgs e) => UpdatePageEdge();

	private void UpdatePageEdge()
	{
		double offset = _pageEdgeScroll?.VerticalOffset ?? 0.0;
		double topOpacity = Math.Clamp(offset / 24.0, 0.0, 1.0);
		double remaining = _pageEdgeScroll == null
			? 0.0
			: _pageEdgeScroll.ScrollableHeight - offset;
		double bottomOpacity = Math.Clamp(remaining / 24.0, 0.0, 1.0);
		PageTopBlur.Opacity = topOpacity;
		PageTopFade.Opacity = topOpacity;
		PageBottomBlur.Opacity = bottomOpacity;
		PageBottomFade.Opacity = bottomOpacity;
	}

	private ScrollViewer? FindPrimaryScrollViewer()
	{
		if (PageHost.Content is not DependencyObject root) return null;
		return WalkVisualTree(root)
			.OfType<ScrollViewer>()
			.Where(scroll => scroll.IsVisible && scroll.VerticalScrollBarVisibility != ScrollBarVisibility.Disabled)
			.OrderByDescending(scroll => scroll.ViewportHeight * Math.Max(1.0, scroll.ScrollableHeight))
			.FirstOrDefault();
	}

	private static IEnumerable<DependencyObject> WalkVisualTree(DependencyObject root)
	{
		yield return root;
		int count = VisualTreeHelper.GetChildrenCount(root);
		for (int index = 0; index < count; index++)
		{
			DependencyObject child = VisualTreeHelper.GetChild(root, index);
			foreach (DependencyObject nested in WalkVisualTree(child))
				yield return nested;
		}
	}

	private string CurrentWorkspaceSentence() => PageHost.Content switch
	{
		SyntaxView syntax => syntax.CurrentSentence,
		ChunkView chunks => chunks.CurrentSentence,
		WordLabView lab => lab.CurrentSentence,
		_ => ""
	};

	private void WorkspaceMode_Click(object sender, RoutedEventArgs e)
	{
		if (sender is not RadioButton { Tag: string mode }) return;
		string carry = CurrentWorkspaceSentence();
		NavigateTo(mode, carry);
	}

	private void WorkspaceSpeak_Click(object sender, RoutedEventArgs e)
	{
		string sentence = CurrentWorkspaceSentence();
		if (!string.IsNullOrWhiteSpace(sentence)) SpeechService.TrySpeak(sentence);
	}

	private void AnimatePage()
	{
		TranslateTransform transform = new TranslateTransform(0.0, 12.0);
		PageHost.RenderTransform = transform;
		PageHost.Opacity = 0.0;
		PageHost.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(220L, 0L))
		{
			EasingFunction = new CubicEase
			{
				EasingMode = EasingMode.EaseOut
			}
		});
		transform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12.0, 0.0, TimeSpan.FromMilliseconds(260L, 0L))
		{
			EasingFunction = new CubicEase
			{
				EasingMode = EasingMode.EaseOut
			}
		});
	}
}

