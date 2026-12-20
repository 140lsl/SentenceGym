using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using SentenceGym.Services;

namespace SentenceGym.Views;

/// <summary>
/// AI 语法老师 = DeepSeek 官网的桌面入口。
/// 不伪造回答，直接把真实官网放进应用；登录状态存在本机 WebView2 用户目录。
/// 当前句只做「复制成提示词」的搬运，后续专属版再换成 API 接口。
/// </summary>
public sealed partial class AiTutorView : UserControl
{
    private const string DeepSeekUrl = "https://chat.deepseek.com/";

    private readonly MainWindow _shell;
    private SentenceItem? _context;
    private string _contextSource = "推荐句";
    private int _scopeMode;
    private bool _browserStarted;
    private bool _browserReady;
    private DispatcherTimer? _toastTimer;

    public AiTutorView(MainWindow shell, SentenceItem? sentence = null, string? contextSource = null)
    {
        InitializeComponent();
        _shell = shell;

        if (sentence != null)
        {
            _context = sentence;
            _contextSource = string.IsNullOrWhiteSpace(contextSource) ? "上次练习" : contextSource;
        }
        else
        {
            _context = PickFallbackContext();
            _contextSource = "推荐句";
        }
        RefreshContext();

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    /// <summary>
    /// 没带练习句时的兜底：今日推荐课里第一句还没学过、且至少有四个词的句子。
    /// 不拿「Hello there.」这类过短句占位。
    /// </summary>
    private static SentenceItem? PickFallbackContext()
    {
        Deck? deck = DataStore.GetRecommendedDeck();
        if (deck == null) return null;

        SentenceItem? unseen = deck.Sentences.FirstOrDefault(s =>
            DataStore.Data.Memory.TryGetValue(s.Id, out SentenceMemory? memory)
            && memory.Seen == 0
            && s.English.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= 4);
        return unseen
            ?? deck.Sentences.FirstOrDefault(s => s.English.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= 4)
            ?? deck.Sentences.FirstOrDefault();
    }

    /// <summary>由练习页调用：带着当前句子进入 AI 页。</summary>
    public void SetContext(SentenceItem sentence)
    {
        _context = sentence;
        _contextSource = "练习句";
        RefreshContext();
    }

    private void RefreshContext()
    {
        if (_context == null)
        {
            ContextLabel.Text = "当前句";
            ContextEnglishText.Text = "还没有带入句子";
            ContextEnglishText.ToolTip = null;
            ContextChineseText.Text = "去练习页点一句，再回来";
            InjectButton.IsEnabled = false;
            CopyContextButton.IsEnabled = false;
            return;
        }

        ContextLabel.Text = _contextSource;
        InjectButton.IsEnabled = true;
        CopyContextButton.IsEnabled = true;
        ContextEnglishText.Text = _context.English;
        ContextEnglishText.ToolTip = _context.English;
        ContextChineseText.Text = _context.Chinese;
        ContextChineseText.ToolTip = _context.Chinese;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_browserStarted) return;
        _browserStarted = true;
        await StartBrowserAsync();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _toastTimer?.Stop();
        try { Browser.Dispose(); } catch { /* 关闭时忽略 */ }
    }

    private async Task StartBrowserAsync()
    {
        LoadingPanel.Visibility = Visibility.Visible;
        FallbackPanel.Visibility = Visibility.Collapsed;
        Browser.Visibility = Visibility.Collapsed;
        LoadingTitle.Text = "正在打开 DeepSeek 官网…";
        LoadingDetail.Text = "";

        try
        {
            string dataDir = AppPaths.Combine("WebView2");
            Directory.CreateDirectory(dataDir);

            var env = await CoreWebView2Environment.CreateAsync(null, dataDir);
            await Browser.EnsureCoreWebView2Async(env);

            var core = Browser.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = true;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsZoomControlEnabled = true;
            core.Settings.AreBrowserAcceleratorKeysEnabled = true;

            core.NavigationStarting += Core_NavigationStarting;
            core.NavigationCompleted += Core_NavigationCompleted;

            Browser.Visibility = Visibility.Visible;
            _browserReady = true;
            core.Navigate(DeepSeekUrl);
        }
        catch (Exception ex)
        {
            _browserReady = false;
            ShowFallback(ex.Message);
        }
    }

    private void Core_NavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        LoadingTitle.Text = "正在打开 DeepSeek 官网…";
        LoadingDetail.Text = e.Uri;
        LoadingPanel.Visibility = Visibility.Visible;
        FallbackPanel.Visibility = Visibility.Collapsed;
    }

    private void Core_NavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (e.IsSuccess)
        {
            LoadingPanel.Visibility = Visibility.Collapsed;
            Browser.Visibility = Visibility.Visible;
        }
        else
        {
            ShowFallback($"页面加载失败：{e.WebErrorStatus}");
        }
    }

    private void ShowFallback(string detail)
    {
        LoadingPanel.Visibility = Visibility.Collapsed;
        Browser.Visibility = Visibility.Collapsed;
        FallbackPanel.Visibility = Visibility.Visible;
        FallbackDetail.Text = "可以先用默认浏览器登录 DeepSeek；登录状态会留在浏览器里。\n" + detail;
    }

    private async void Retry_Click(object sender, RoutedEventArgs e)
    {
        _browserStarted = false;
        _browserReady = false;
        try
        {
            if (Browser.CoreWebView2 != null)
                Browser.CoreWebView2.Navigate(DeepSeekUrl);
            else
                await StartBrowserAsync();
        }
        catch
        {
            await StartBrowserAsync();
        }
    }

    private void Reload_Click(object sender, RoutedEventArgs e)
    {
        if (_browserReady && Browser.CoreWebView2 != null)
        {
            LoadingPanel.Visibility = Visibility.Visible;
            Browser.CoreWebView2.Reload();
        }
        else
        {
            _ = StartBrowserAsync();
        }
    }

    private void OpenExternal_Click(object sender, RoutedEventArgs e) => OpenDeepSeekInBrowser();

    private static void OpenDeepSeekInBrowser()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = DeepSeekUrl,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show("没能打开浏览器：" + ex.Message, "句场", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void CopyContext_Click(object sender, RoutedEventArgs e)
    {
        if (_context == null)
        {
            ShowError("先在练习页点一句，再回来复制。");
            return;
        }

        string prompt = BuildPrompt();
        if (CopyPrompt(prompt))
            ShowToast("已复制当前句，去 DeepSeek 输入框粘贴。");
        else
            ShowError("复制失败，剪贴板被别的程序占用；再点一次试试。");
    }

    /// <summary>
    /// 直接写进官网输入框，省掉「复制 → 切窗口 → 粘贴」；失败才退回剪贴板。
    /// 登录页没有输入框时会返回 SG_NO_INPUT，由界面提示先登录。
    /// </summary>
    private async void InjectContext_Click(object sender, RoutedEventArgs e)
    {
        if (_context == null)
        {
            ShowError("先在练习页点一句，再回来带入。");
            return;
        }

        string prompt = BuildPrompt();
        if (!_browserReady || Browser.CoreWebView2 == null)
        {
            CopyPrompt(prompt);
            ShowError("网页还没准备好；已复制，等页面加载完再粘贴。");
            return;
        }

        InjectButton.IsEnabled = false;
        ShowStatus("正在带入 DeepSeek 输入框…", true);
        try
        {
            string result = await Browser.CoreWebView2.ExecuteScriptAsync(BuildInjectScript(prompt));
            if (result.Contains("SG_OK", StringComparison.Ordinal))
            {
                ShowToast("已带入输入框，检查一下，按回车发送。");
            }
            else
            {
                CopyPrompt(prompt);
                ShowError("没找到输入框：先登录并等页面加载完；已复制，可手动粘贴。");
            }
        }
        catch (Exception ex)
        {
            CopyPrompt(prompt);
            ShowError("带入失败，已复制到剪贴板：" + ex.Message);
        }
        finally
        {
            InjectButton.IsEnabled = true;
        }
    }

    private void Scope_Click(object sender, RoutedEventArgs e)
    {
        _scopeMode = (_scopeMode + 1) % 3;
        ScopeButton.Content = _scopeMode switch
        {
            0 => "范围：骨干",
            1 => "范围：标准",
            _ => "范围：完整"
        };
        ShowToast(_scopeMode switch
        {
            0 => "回答范围：只看骨干。",
            1 => "回答范围：主干 + 逐词 + 易错点。",
            _ => "回答范围：完整拆解。"
        });
    }

    private string BuildPrompt()
    {
        string sentence = _context?.English ?? "";
        string meaning = _context?.Chinese ?? "";

        var details = new List<string>();
        if (_scopeMode >= 1)
        {
            details.Add("每个词或短语在句中的成分；词性只在必要时标一下，不要逐词堆满");
            details.Add("时态、搭配、最容易错的点");
        }
        if (_scopeMode >= 2)
            details.Add("三个我可以直接用的口语例句");

        string detailText = details.Count == 0
            ? "这次只要主干和大意，不要逐词分析，也不要举例。"
            : "接着只补充这些，没列出的不要写：\n" +
              string.Join("\n", details.Select((detail, index) => $"{index + 1}. {detail}"));

        return
            "请先用一行给出句子主干（主语 + 谓语 + 宾语 / 表语），再用一句话说明大意，" +
            "让我先一眼看懂整句在说什么。中文，尽量短，别写空话。\n\n" +
            $"句子：{sentence}\n" +
            $"意思：{meaning}\n\n" +
            detailText + "\n";
    }

    /// <summary>
    /// 兼容官网常见的 textarea 与 contenteditable 两种输入框；用原生 setter 触发 React 的 input 事件。
    /// </summary>
    private static string BuildInjectScript(string prompt)
    {
        string json = JsonSerializer.Serialize(prompt);
        return """
(function () {
  const text = __PROMPT__;
  const nodes = Array.from(document.querySelectorAll('textarea, [contenteditable]'));
  const usable = nodes.filter(function (el) {
    if (!(el.offsetWidth > 0 && el.offsetHeight > 0)) return false;
    if (el.tagName === 'TEXTAREA') return !el.disabled && !el.readOnly;
    return el.isContentEditable;
  });
  let target = usable.find(function (el) {
    return el.tagName === 'TEXTAREA' && /DeepSeek|消息|Message/i.test(el.placeholder || '');
  }) || usable[0];
  if (!target) return 'SG_NO_INPUT';

  target.scrollIntoView({ block: 'center' });
  if (target.tagName === 'TEXTAREA') {
    const proto = Object.getPrototypeOf(target);
    const setter = Object.getOwnPropertyDescriptor(proto, 'value')?.set;
    if (setter) setter.call(target, text); else target.value = text;
    target.dispatchEvent(new InputEvent('input', {
      bubbles: true, inputType: 'insertText', data: text
    }));
    target.dispatchEvent(new Event('change', { bubbles: true }));
    target.focus();
    try { target.setSelectionRange(text.length, text.length); } catch (e) { }
  } else {
    target.innerText = text;
    target.dispatchEvent(new InputEvent('input', {
      bubbles: true, inputType: 'insertText', data: text
    }));
    target.focus();
    const range = document.createRange();
    range.selectNodeContents(target);
    range.collapse(false);
    const selection = window.getSelection();
    selection.removeAllRanges();
    selection.addRange(range);
  }
  return 'SG_OK';
})()
""".Replace("__PROMPT__", json);
    }

    private bool CopyPrompt(string prompt)
    {
        try
        {
            return TrySetClipboard(prompt);
        }
        catch
        {
            return false;
        }
    }

    private static bool TrySetClipboard(string text)
    {
        for (int i = 0; i < 5; i++)
        {
            try
            {
                Clipboard.SetText(text);
                return true;
            }
            catch
            {
                Thread.Sleep(40);
            }
        }
        return false;
    }

    private void ShowToast(string text) => ShowStatus(text, true);

    private void ShowError(string text) => ShowStatus(text, false);

    private void ShowStatus(string text, bool success)
    {
        ActionHint.Text = text;
        ActionHint.Foreground = success
            ? (TryFindResource("SuccessBrush") as Brush ?? Brushes.SeaGreen)
            : (TryFindResource("CoralBrush") as Brush ?? Brushes.IndianRed);
        HeaderSubtitle.Visibility = Visibility.Collapsed;
        ActionHint.Visibility = Visibility.Visible;

        _toastTimer?.Stop();
        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5.0) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer?.Stop();
            ActionHint.Visibility = Visibility.Collapsed;
            HeaderSubtitle.Visibility = Visibility.Visible;
        };
        _toastTimer.Start();
    }
}
