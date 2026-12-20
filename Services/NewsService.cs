using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using SentenceGym.Services;

namespace SentenceGym;

/// <summary>一篇完整的每日新闻。正文只缓存在本机，用于个人阅读和练习。</summary>
public sealed class NewsArticle
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string SourceName { get; set; } = "";
    public string SourceUrl { get; set; } = "";
    public string Topic { get; set; } = "";
    public string Published { get; set; } = "";
    public string Summary { get; set; } = "";
    public string Body { get; set; } = "";
    public List<string> Sentences { get; set; } = new();
}

/// <summary>本地新闻缓存：一天一个文件，保存多篇完整文章；刷新会换掉未归档的当天内容。</summary>
public sealed class NewsCache
{
    public string Date { get; set; } = "";
    public DateTime GeneratedAt { get; set; }
    public bool OfflineSample { get; set; }
    public List<NewsArticle> Articles { get; set; } = new();
}

public sealed record NewsRefreshResult(NewsCache? Cache, string Message, bool Changed = false);

/// <summary>
/// 每日新闻：抓公开 RSS 的多个文章页，提取正文 → 按句切分 → 过滤 → 缓存。
/// 不做任意网站爬虫，也不把整站文章塞进课程；只取当天选中的几篇。
/// </summary>
public static class NewsService
{
    private sealed record Feed(string Name, string Url, string Topic);
    private sealed record ArticleSeed(Feed Feed, string Title, string Link, string Summary, string Published);

    private static readonly Feed[] Feeds =
    {
        new("NASA", "https://www.nasa.gov/feed/", "科学 · 太空"),
        new("ScienceDaily", "https://www.sciencedaily.com/rss/top/science.xml", "科学"),
        new("NPR Science", "https://www.npr.org/rss/rss.php?id=1007", "科学 · 健康")
    };

    private const int ArticlesPerFeed = 2;
    private const int MaxArticles = 6;

    private static readonly HttpClient Http = CreateHttpClient();
    private static readonly JsonSerializerOptions CacheJson = new() { WriteIndented = true };
    private static readonly Regex HtmlTag = new("<[^>]+>", RegexOptions.Compiled);
    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled);
    private static readonly Regex Paragraph = new("<p[^>]*>(?<body>[\\s\\S]*?)</p>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Blocked = new(
        @"\b(trump|biden|election|senate|congress|parliament|president|minister|government|vote|voters|policy|war|killed|killing|dead|death|died|attack|shooting|missile|bomb|genocide|military|troops|invasion|hostage|abuse|suicide|murder|crime|sexual|porn|nude|penis|vagina|fart|farts|flatulence)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Boilerplate = new(
        @"\b(advertisement|subscribe|sign up|read more|continue reading|click here|download|image credit|photo credit|getty images|apod|copyright|all rights reserved|support the guardian)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex SkipTitle = new(
        @"^(apod|image article|podcast|video|newsletter|podcasts|media resources|multimedia|hubble|webb|photo|gallery)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex PublishedPattern = new(
        @"(?<day>\d{1,2})\s+(?<month>Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec)[a-z]*\s+(?<year>\d{4})",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex NavParagraph = new(
        @"^(explore|accessibility links|skip to|keyboard shortcuts|open navigation|close navigation|newsletters|shop|home news|national aeronautics|nasa explores|media resources|sign up|support|subscribe|this article|image caption|photo caption)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex StopParagraph = new(
        @"^(image|photo|credit|story by|by |published|source:|journal reference|story source|references|related|trending|most read|sign up|subscribe|listen|read more|watch|video|podcast|advertisement|support|funding|disclaimer|copyright|accuracy and availability|npr does not|article view|view more|open access|nasa's earth observatory brings|nasa earth observatory image by)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex FooterAnywhere = new(
        @"(grant agreement|materials provided by|content may be edited for style|all rights reserved|accuracy and availability|npr does not offer|copyright ©|was published in the journal|the research, titled)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly string DataDirectory = AppPaths.DataRoot;

    public static string NewsDirectory => Path.Combine(DataDirectory, "news");
    private static string TodayDate => DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string CachePath(string date) =>
        Path.Combine(NewsDirectory, $"news-{date.Replace("-", "", StringComparison.Ordinal)}.json");

    /// <summary>启动时装载：今天 → 最近一份 → 内置离线样例。返回的是多篇文章，不是单条 8 句。</summary>
    public static NewsCache? LoadArticlesForToday()
    {
        NewsCache? cache = LoadToday() ?? LoadLatest() ?? BuildFallbackCache();
        return cache is { Articles.Count: > 0 } ? cache : null;
    }

    /// <summary>
    /// 拉取今天的多篇新闻。force=false 时当天已有缓存直接用；force=true 用于“更新今日新闻”。
    /// 失败时保留上次缓存，首次离线用内置样例，不把已有内容替换成空列表。
    /// </summary>
    public static async Task<NewsRefreshResult> RefreshTodayAsync(bool force, CancellationToken cancellationToken = default)
    {
        NewsCache? today = LoadToday();
        if (!force && today is { Articles.Count: > 0 })
            return new NewsRefreshResult(today, $"{today.Articles.Count} 篇已就绪");

        // 再点一次「更新今日新闻」时，先把今天已经拉过的原文链接排除掉；
        // 否则 RSS 永远给同样的前四条，看起来就像没更新。
        HashSet<string> seenLinks = today?.Articles
            .Select(article => article.SourceUrl)
            .Where(url => !string.IsNullOrWhiteSpace(url))
            .ToHashSet(StringComparer.OrdinalIgnoreCase)
            ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        NewsCache? fetched = await FetchTodayAsync(cancellationToken, seenLinks);
        if (fetched is { Articles.Count: > 0 })
        {
            TryWrite(fetched);
            int sentenceCount = fetched.Articles.Sum(a => a.Sentences.Count);
            bool changed = today == null || fetched.Articles.Any(article => !seenLinks.Contains(article.SourceUrl));
            string message = changed
                ? $"已换新 {fetched.Articles.Count} 篇 · {sentenceCount} 句"
                : $"新闻源没有更多新文章，保留今天这 {fetched.Articles.Count} 篇";
            return new NewsRefreshResult(fetched, message, changed);
        }

        if (today is { Articles.Count: > 0 })
            return new NewsRefreshResult(today,
                $"这次没拉到新文章，先保留今天这 {today.Articles.Count} 篇",
                Changed: false);

        NewsCache? latest = LoadLatest();
        if (latest is { Articles.Count: > 0 })
        {
            string label = latest.Date == TodayDate ? "今日新闻" : $"上次新闻 · {DisplayDate(latest.Date)}";
            return new NewsRefreshResult(latest, $"这次没连上新闻源，先读{label}");
        }

        NewsCache fallback = BuildFallbackCache();
        return new NewsRefreshResult(fallback, "这次没连上新闻源，先读离线样例");
    }

    public static NewsCache? LoadToday() => TryRead(CachePath(TodayDate));

    public static NewsCache? LoadLatest()
    {
        try
        {
            if (!Directory.Exists(NewsDirectory)) return null;
            foreach (string file in Directory.GetFiles(NewsDirectory, "news-*.json")
                         .OrderByDescending(f => f, StringComparer.Ordinal))
            {
                NewsCache? cache = TryRead(file);
                if (cache is { Articles.Count: > 0 }) return cache;
            }
        }
        catch { /* 新闻缓存损坏不影响主课程 */ }
        return null;
    }

    /// <summary>
    /// 把一篇新闻变成一张可练习/可归档的 Deck。saved=false 是临时预览；saved=true 进“我的课程”。
    /// 句子 Id 与保存状态无关，所以先读再保存，进度也能接上。
    /// </summary>
    public static Deck ToArticleDeck(NewsArticle article, bool saved)
    {
        var deck = new Deck
        {
            Id = $"news-{(saved ? "saved" : "preview")}-{article.Id}",
            Title = article.Title,
            Subtitle = $"{article.SourceName} · {article.Published} · {article.Sentences.Count} 句",
            Level = "B1",
            AccentKey = "sky",
            IsCustom = saved
        };

        for (int i = 0; i < article.Sentences.Count; i++)
        {
            string sentence = article.Sentences[i].Trim();
            if (sentence.Length == 0) continue;
            deck.Sentences.Add(new SentenceItem
            {
                Id = $"news-{article.Id}-{i:00}-{ShortHash(sentence)}",
                English = sentence,
                Chinese = "",
                Hint = article.Topic,
                SourceName = article.SourceName,
                SourceUrl = article.SourceUrl,
                SourceTitle = article.Title
            });
        }
        return deck;
    }

    private static async Task<NewsCache?> FetchTodayAsync(CancellationToken cancellationToken,
                                                         IReadOnlySet<string>? excludeLinks = null)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(35));

        List<ArticleSeed>[] feeds;
        try
        {
            var feedTasks = Feeds.Select(feed => FetchFeedAsync(feed, timeout.Token)).ToList();
            feeds = await Task.WhenAll(feedTasks);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch
        {
            return null;
        }

        var selected = new List<ArticleSeed>();
        foreach (List<ArticleSeed> feed in feeds)
        {
            List<ArticleSeed> fresh = feed
                .Where(seed => excludeLinks == null || !excludeLinks.Contains(seed.Link))
                .Take(4)
                .ToList();
            if (fresh.Count > 0) selected.AddRange(fresh);
        }

        if (selected.Count == 0) return null;

        NewsArticle?[] articles;
        try
        {
            var articleTasks = selected.Select(seed => FetchArticleAsync(seed, timeout.Token)).ToList();
            articles = await Task.WhenAll(articleTasks);
        }
        catch
        {
            return null;
        }

        var valid = articles.Where(a => a is { Sentences.Count: >= 10, Body.Length: >= 1000 })
            .Select(a => a!).ToList();
        if (valid.Count < 3) return null;

        var chosen = new List<NewsArticle>();
        foreach (Feed feed in Feeds)
            chosen.AddRange(valid.Where(a => a.SourceName == feed.Name).Take(ArticlesPerFeed));

        foreach (NewsArticle article in valid)
        {
            if (chosen.Count >= MaxArticles) break;
            if (chosen.Contains(article)) continue;
            chosen.Add(article);
        }

        return new NewsCache
        {
            Date = TodayDate,
            GeneratedAt = DateTime.Now,
            Articles = chosen.Take(MaxArticles).ToList()
        };
    }

    private static async Task<List<ArticleSeed>> FetchFeedAsync(Feed feed, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await Http.GetAsync(feed.Url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode) return new List<ArticleSeed>();
            string xml = await response.Content.ReadAsStringAsync(cancellationToken);
            XDocument document = XDocument.Parse(xml, LoadOptions.None);
            var entries = document.Descendants()
                .Where(e => e.Name.LocalName is "item" or "entry")
                .Take(20)
                .ToList();

            var seeds = new List<ArticleSeed>();
            foreach (XElement entry in entries)
            {
                string title = Clean(ElementText(entry, "title"));
                string summary = Clean(ElementText(entry, "description") + " " + ElementText(entry, "summary"));
                string link = LinkOf(entry);
                string published = DisplayPublished(ElementText(entry, "pubDate") + " " + ElementText(entry, "published"));
                if (title.Length < 12 || summary.Length == 0 || link.Length == 0) continue;
                if (SkipTitle.IsMatch(title)) continue;
                if (!IsSafe(title) || !IsSafe(summary)) continue;
                seeds.Add(new ArticleSeed(feed, title, link, summary, published));
                if (seeds.Count >= 8) break;
            }
            return seeds;
        }
        catch
        {
            return new List<ArticleSeed>();
        }
    }

    private static async Task<NewsArticle?> FetchArticleAsync(ArticleSeed seed, CancellationToken cancellationToken)
    {
        string body = await FetchArticleBodyAsync(seed.Link, cancellationToken);
        if (body.Length < 120) body = seed.Summary;

        var sentences = SplitArticleSentences(body);
        if (sentences.Count < 8 || body.Length < 800) return null;

        string summary = seed.Summary;
        if (summary.Length > 260) summary = summary[..260].TrimEnd() + "…";

        return new NewsArticle
        {
            Id = ShortHash(seed.Link + "|" + seed.Title),
            Title = seed.Title,
            SourceName = seed.Feed.Name,
            SourceUrl = seed.Link,
            Topic = seed.Feed.Topic,
            Published = seed.Published,
            Summary = summary,
            Body = body,
            Sentences = sentences
        };
    }

    private static async Task<string> FetchArticleBodyAsync(string url, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode) return "";
            string html = await response.Content.ReadAsStringAsync(cancellationToken);
            string section = ExtractArticleSection(html, url);

            var paragraphs = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match match in Paragraph.Matches(section))
            {
                string raw = match.Groups["body"].Value;
                string text = Clean(raw);
                if (IsHeadingMarkup(raw)) continue;
                if (StopParagraph.IsMatch(text)) break;
                if (!IsArticleParagraph(text)) continue;
                if (!seen.Add(text)) continue;
                paragraphs.Add(text);
                if (paragraphs.Count >= 36) break;
            }
            return string.Join("\n\n", paragraphs);
        }
        catch
        {
            return "";
        }
    }

    /// <summary>不同新闻站的正文容器不一样；先切出正文区，避免把导航、图片说明和页脚当成文章。</summary>
    private static string ExtractArticleSection(string html, string url)
    {
        if (url.Contains("sciencedaily.com", StringComparison.OrdinalIgnoreCase))
            return Slice(html, "id=\"story_text\"", new[] { "id=\"story_source\"", "class=\"story_source\"", "</article>" });
        if (url.Contains("npr.org", StringComparison.OrdinalIgnoreCase))
            return Slice(html, "id=\"storytext\"", new[] { "id=\"callout-end-of-story", "</article>" });
        if (url.Contains("nasa.gov", StringComparison.OrdinalIgnoreCase))
            return Slice(html, "class=\"entry-content\"", new[] { "class=\"article-footer", "class=\"post-navigation", "</article>" });
        return html;
    }

    private static string Slice(string html, string startMarker, string[] endMarkers)
    {
        int start = html.IndexOf(startMarker, StringComparison.OrdinalIgnoreCase);
        if (start < 0) return html;

        int end = html.Length;
        foreach (string marker in endMarkers)
        {
            int index = html.IndexOf(marker, start, StringComparison.OrdinalIgnoreCase);
            if (index > start && index < end) end = index;
        }
        return html.Substring(start, end - start);
    }

    private static bool IsArticleParagraph(string text)
    {
        if (text.Length < 40 || text.Length > 1800) return false;
        if (text.Contains("…") || text.Contains("[") || text.Contains("]")) return false;
        if (NavParagraph.IsMatch(text) || StopParagraph.IsMatch(text)) return false;
        if (FooterAnywhere.IsMatch(text)) return false;
        if (Boilerplate.IsMatch(text)) return false;
        if (!IsSafe(text)) return false;
        if (text.Contains("hide caption", StringComparison.OrdinalIgnoreCase)) return false;
        if (text.Contains("Image:", StringComparison.OrdinalIgnoreCase)) return false;
        if (LooksLikeHeading(text)) return false;
        return true;
    }

    /// <summary>ScienceDaily 等站点把段落小标题放在 &lt;p&gt;&lt;strong&gt; 里，不是正文句子。</summary>
    private static bool IsHeadingMarkup(string raw)
    {
        return Regex.IsMatch(raw.Trim(),
            @"^<(strong|b)[^>]*>.*?</\s*\1\s*>$",
            RegexOptions.IgnoreCase | RegexOptions.Singleline);
    }

    /// <summary>独立小标题通常没有句末标点，也不该和下一段合并成一句。</summary>
    private static bool LooksLikeHeading(string text)
    {
        if (text.EndsWith('.') || text.EndsWith('!') || text.EndsWith('?') || text.EndsWith(':')) return false;
        int words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        return words <= 14;
    }

    private static List<string> SplitArticleSentences(string text)
    {
        var result = new List<string>();
        foreach (string paragraph in text.Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (string raw in SplitRawSentences(paragraph))
            {
                string sentence = raw.Trim().Trim('"', '“', '”');
                if (sentence.Length < 22 || sentence.Length > 300) continue;
                string lead = sentence.TrimStart('‘', '\'', '(');
                if (lead.Length == 0) continue;
                if (char.IsLetter(lead[0]) && !char.IsUpper(lead[0])) continue;
                int words = sentence.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
                if (words < 4 || words > 38) continue;
                if (!sentence.Any(char.IsLetter)) continue;
                if (sentence.Contains('…') || sentence.Contains('[') || sentence.Contains(']')) continue;
                if (sentence.Contains("http", StringComparison.OrdinalIgnoreCase)) continue;
                if (Boilerplate.IsMatch(sentence) || StopParagraph.IsMatch(sentence)) continue;
                if (FooterAnywhere.IsMatch(sentence)) continue;
                if (!IsSafe(sentence)) continue;
                if (sentence[^1] is not ('.' or '!' or '?')) continue;
                if (result.Contains(sentence, StringComparer.OrdinalIgnoreCase)) continue;
                result.Add(sentence);
                if (result.Count >= 60) break;
            }
            if (result.Count >= 60) break;
        }
        return result;
    }

    private static IEnumerable<string> SplitRawSentences(string text)
    {
        string normalized = Whitespace.Replace(text, " ").Trim();
        if (normalized.Length == 0) yield break;

        // 缩写/时间点先保护最后一个句号，避免把 Dr. / U.S. 切坏。
        normalized = Regex.Replace(normalized,
            @"\b(U\.S|U\.K|Mr|Mrs|Ms|Dr|Prof|St|Mt|No|vs|etc|a\.m|p\.m|Jan|Feb|Mar|Apr|Jun|Jul|Aug|Sep|Oct|Nov|Dec)\.",
            m => m.Value.Replace(".", "§"),
            RegexOptions.IgnoreCase);

        foreach (string raw in Regex.Split(normalized, @"(?<=[.!?])\s+"))
        {
            string sentence = raw.Trim().Replace("§", ".");
            if (sentence.Length > 0) yield return sentence;
        }
    }

    private static bool IsSafe(string text) =>
        !Blocked.IsMatch(text) && !Boilerplate.IsMatch(text);

    private static string Clean(string html)
    {
        if (string.IsNullOrWhiteSpace(html)) return "";
        string decoded = WebUtility.HtmlDecode(html);
        string stripped = HtmlTag.Replace(decoded, " ");
        string cleaned = Whitespace.Replace(stripped, " ").Trim();
        cleaned = Regex.Replace(cleaned, @"\s+([,.;:!?%])", "$1");
        cleaned = Regex.Replace(cleaned, @"([(\[])\s+", "$1");
        cleaned = Regex.Replace(cleaned, @"\s+([)\]}])", "$1");
        cleaned = Regex.Replace(cleaned, @"\s+([’'])(?=s\b)", "$1");
        return cleaned;
    }

    private static string ElementText(XElement element, string localName) =>
        element.Descendants().FirstOrDefault(e => e.Name.LocalName == localName)?.Value ?? "";

    private static string LinkOf(XElement entry)
    {
        XElement? link = entry.Descendants().FirstOrDefault(e => e.Name.LocalName == "link");
        if (link == null) return "";
        string href = link.Attribute("href")?.Value ?? link.Value;
        return Uri.TryCreate(href.Trim(), UriKind.Absolute, out Uri? uri)
               && uri.Scheme is "http" or "https"
            ? uri.ToString()
            : "";
    }

    private static string DisplayPublished(string published)
    {
        if (DateTimeOffset.TryParse(published, CultureInfo.InvariantCulture,
                DateTimeStyles.AllowWhiteSpaces, out DateTimeOffset parsed))
            return $"{parsed.Month} 月 {parsed.Day} 日";

        Match match = PublishedPattern.Match(published);
        if (match.Success)
        {
            string normalized = $"{match.Groups["month"].Value} {match.Groups["day"].Value} {match.Groups["year"].Value}";
            if (DateTime.TryParse(normalized, CultureInfo.InvariantCulture,
                    DateTimeStyles.AllowWhiteSpaces, out DateTime fallback))
                return $"{fallback.Month} 月 {fallback.Day} 日";
        }
        return published.Length > 0 ? published : "今天";
    }

    private static string DisplayDate(string date) =>
        DateTime.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsed)
            ? $"{parsed.Month} 月 {parsed.Day} 日"
            : date;

    private static string ShortHash(string text)
    {
        byte[] hash = SHA1.HashData(Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(hash)[..8].ToLowerInvariant();
    }

    private static NewsCache? TryRead(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            NewsCache? cache = JsonSerializer.Deserialize<NewsCache>(File.ReadAllText(path), CacheJson);
            if (cache is not { Articles.Count: > 0 }) return null;
            return cache.Articles.All(a => a.Sentences.Count > 0) ? cache : null;
        }
        catch { return null; }
    }

    private static void TryWrite(NewsCache cache)
    {
        try
        {
            Directory.CreateDirectory(NewsDirectory);
            string path = CachePath(cache.Date);
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(cache, CacheJson), Encoding.UTF8);
            File.Move(temp, path, overwrite: true);
        }
        catch { /* 缓存写失败不影响本次阅读 */ }
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient();
        client.Timeout = TimeSpan.FromSeconds(12);
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) SentenceGym/1.0 (local English learning app)");
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept",
            "text/html,application/rss+xml,application/xml,text/xml");
        return client;
    }

    private static NewsCache BuildFallbackCache() => new()
    {
        Date = TodayDate,
        GeneratedAt = DateTime.Now,
        OfflineSample = true,
        Articles = new List<NewsArticle>
        {
            FallbackArticle(
                "Voyager 1 reaches one light-day from Earth",
                "NASA",
                "https://science.nasa.gov/mission/voyager/",
                "科学 · 太空",
                "今天的离线样例",
                "Voyager 1 is the farthest human-made object from Earth. It has been traveling for more than 49 years.",
                new[]
                {
                    "Voyager 1 is the farthest human-made object from Earth.",
                    "The spacecraft has been traveling for more than 49 years.",
                    "It has now reached one light-day from Earth.",
                    "A light-day is the distance light travels in 24 hours.",
                    "That is about 16 billion miles from our planet.",
                    "The mission continues to send data back to Earth."
                }),
            FallbackArticle(
                "A different way to burn fat",
                "ScienceDaily",
                "https://www.sciencedaily.com/",
                "科学",
                "今天的离线样例",
                "Researchers are testing a compound that may help the body burn more energy without losing muscle.",
                new[]
                {
                    "Researchers are testing a compound that may help the body burn more energy.",
                    "The compound helped mice lose fat without losing much muscle.",
                    "It also improved blood sugar control in the animals.",
                    "The results were published in a scientific journal.",
                    "More studies are needed before it can be used in people.",
                    "The research may lead to a new way to treat obesity."
                }),
            FallbackArticle(
                "AI is learning to teach programming",
                "NPR Science",
                "https://www.npr.org/",
                "科学 · 健康",
                "今天的离线样例",
                "Artificial intelligence can now write computer programs, so teachers are changing how they teach.",
                new[]
                {
                    "Artificial intelligence can now write entire computer programs.",
                    "That creates a challenge for university teachers.",
                    "Students still need to learn how to solve problems.",
                    "A new AI tutor is being tested in programming classes.",
                    "The system is available to students and the public.",
                    "Teachers say the goal is to help students learn, not replace them."
                })
        }
    };

    private static NewsArticle FallbackArticle(string title, string source, string url, string topic,
        string published, string summary, string[] sentences) => new()
    {
        Id = ShortHash(title + "|" + source),
        Title = title,
        SourceName = source,
        SourceUrl = url,
        Topic = topic,
        Published = published,
        Summary = summary,
        Body = string.Join("\n\n", sentences),
        Sentences = sentences.ToList()
    };
}
