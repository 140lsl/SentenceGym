using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SentenceGym.Services;

/// <summary>
/// AI 语法老师：本地规则引擎优先，离线可用；可选接入 OpenAI 兼容大模型接口。
/// 不含会员/排行榜/付费逻辑——永远可用。
/// </summary>
public static class AiTutorService
{
    // ---------- 本地配置（默认存于 LOCALAPPDATA\SentenceGym\ai-config.json，便携模式随 data 文件夹） ----------
    private static readonly string ConfigDir = AppPaths.DataRoot;
    private static readonly string ConfigFile = Path.Combine(ConfigDir, "ai-config.json");

    public sealed class AiConfig
    {
        public bool UseOnline { get; set; }
        public string Endpoint { get; set; } = "https://api.deepseek.com/v1/chat/completions";
        public string ApiKey { get; set; } = "";
        public string Model { get; set; } = "deepseek-chat";
    }

    private static AiConfig? _config;
    public static AiConfig Config
    {
        get
        {
            if (_config != null) return _config;
            _config = new AiConfig();
            try
            {
                if (File.Exists(ConfigFile))
                    _config = JsonSerializer.Deserialize<AiConfig>(File.ReadAllText(ConfigFile)) ?? new AiConfig();
            }
            catch { /* 配置损坏则用默认 */ }
            return _config;
        }
    }

    public static void SaveConfig(AiConfig config)
    {
        _config = config;
        try
        {
            Directory.CreateDirectory(ConfigDir);
            File.WriteAllText(ConfigFile, JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* 配置保存失败不影响使用 */ }
    }

    // ---------- 回答入口 ----------

    /// <summary>同步得到本地答案；若配置联网则异步再补充在线答案（由调用方决定等待）。</summary>
    public static string LocalAnswer(string question, SentenceItem? context)
    {
        if (string.IsNullOrWhiteSpace(question)) return "把想问的词或句子敲进来，我来帮你拆。";

        string q = question.Trim();

        // 1) 命中当前句某个词的语法点
        if (context != null)
        {
            foreach (WordToken word in context.GetWords())
            {
                string clean = word.Text.TrimEnd('.', '?', '!', ',', ';', ':');
                if (!string.IsNullOrEmpty(clean) &&
                    (q.Contains(clean, StringComparison.OrdinalIgnoreCase) || q.Equals(word.Meaning, StringComparison.OrdinalIgnoreCase)))
                {
                    return BuildWordAnswer(word, context);
                }
            }
        }

        // 2) 通用语法问答
        string? general = GeneralGrammar(q);
        if (general != null) return general;

        // 3) 兜底：围绕当前句给学习建议
        if (context != null)
        {
            return $"这句「{context.English}」的关键是：{context.Hint}\n\n" +
                   "你可以点句子里的任意词块，我会告诉你它的音标、词性和在这句中的用法。" +
                   "想知道某个词的语法，直接输入那个词即可。";
        }

        return "我可以讲词性、时态、介词搭配和句型。试着问我：\n" +
               "· \"could 是什么用法\"\n· \"in 和 on 的区别\"\n· \"第三人称单数怎么变\"\n" +
               "也可先在练习里点一个词，再来问我。";
    }

    private static string BuildWordAnswer(WordToken word, SentenceItem context)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"【{word.Text}】{(string.IsNullOrEmpty(word.Phonetic) ? "" : word.Phonetic)}");
        if (!string.IsNullOrWhiteSpace(word.DetailLine)) sb.AppendLine($"词性词义：{word.DetailLine}");
        if (!string.IsNullOrWhiteSpace(word.Grammar))
            sb.AppendLine($"句内用法：{word.Grammar}");
        else if (!string.IsNullOrWhiteSpace(context.Hint))
            sb.AppendLine($"本句提示：{context.Hint}");
        else
            sb.AppendLine($"在句中构成：{context.English}");
        return sb.ToString().TrimEnd();
    }

    private static string? GeneralGrammar(string q)
    {
        // 关键词 → 讲解。命中即答，覆盖高频疑问。
        var rules = new (string[] Keys, string Answer)[]
        {
            (new[] { "in", "on", "区别", "介词" },
             "in / on / at 表时间地点：\n· in + 大范围（年月、季节、城市、上午下午）: in 2026, in Beijing, in the morning\n· on + 具体某天或表面: on Monday, on the table, on May 1st\n· at + 精确时刻或小地点: at 8:00, at the station\n口诀：in 大、on 小(具体)、at 点。"),
            (new[] { "第三人称", "三单", "does", "加s", "加 s" },
             "一般现在时第三人称单数：动词加 -s/-es。\n· 一般加 s: like → likes\n· s/x/ch/sh/o 结尾加 es: go → goes, watch → watches\n· 辅音+y 变 i 加 es: study → studies\n否定和疑问用助动词 does，后面动词还原成原形：Does he like it?（不是 likes）"),
            (new[] { "时态", "过去式", "ed" },
             "规则动词过去式加 -ed：work → worked。\n· 以 e 结尾加 -d: like → liked\n· 辅音+y 变 i 加 ed: study → studied\n不规则需单独记：go → went, eat → ate, leave → left, see → saw。"),
            (new[] { "could", "would", "礼貌", "委婉" },
             "Could / Would 让语气更委婉礼貌：\n· Could you...? 比 Can you...? 更客气\n· I'd like = I would like，比 I want 礼貌\n· Would you mind...? 表示“你介意……吗”，非常客气。"),
            (new[] { "不定式", "to do", "动名词", "doing" },
             "动词后接 to do 还是 doing：\n· 想/计划做用 to do: want to do, decide to do, look forward to 除外（to 是介词接 doing）\n· 习惯/已完成用 doing: enjoy doing, finish doing, stop doing(停止正在做的)\n注意 stop to do 是“停下来去做另一件”。"),
            (new[] { "比较级", "最高级", "better", "best", "er", "est" },
             "比较级用于两者比较，常配 than：better than。\n最高级用于三者以上，前加 the：the best。\n特殊：good/well → better → best；bad → worse → worst。\n句型 the + 比较级, the + 比较级：越……越……（The more, the better）。"),
            (new[] { "倒装", "only" },
             "Only + 状语放句首，主句要部分倒装（把助动词/情态动词提到主语前）：\nOnly in this way can we succeed.\nOnly then did I understand.\n正常语序不倒装：We can succeed only in this way."),
            (new[] { "从句", "what", "主语从句" },
             "what 引导主语从句，what 在从句中充当成分（主语/宾语）：\nWhat we think, we become.（what 作 think 的宾语）\nWhat matters most is attitude.（what 作从句主语）\n区别于 that：that 引导时不充当成分、无词义。"),
            (new[] { "音标", "发音", "读" },
             "点练习页面里已拼出的词块，就能看到它的音标和美/英式读法；也可以按 Ctrl+' 直接听整句发音。遇到读不准的词，记下来在“间隔复习”里多练几次。"),
            (new[] { "复习", "遗忘", "间隔", "记住" },
             "句场按艾宾浩斯遗忘曲线安排复习：答对的词会按 1→2→4→7→15→30 天逐步拉长间隔；答错或标生词(Ctrl+N)会立即回炉。掌握好的词按 Ctrl+M 可设为 30 天后再见。"),
            (new[] { "评级", "sss", "得分", "连击" },
             "每组结束按“首击命中率”评级：≥95% 是 SSS，88% 是 SS，80% 是 S，依次降到 C。连对会累积 Combo，每句经验 = 10 + 连击加成，所以稳住连击更容易冲高分。")
        };

        foreach ((string[] keys, string answer) in rules)
            if (keys.Any(k => q.Contains(k, StringComparison.OrdinalIgnoreCase)))
                return answer;

        return null;
    }

    // ---------- 可选联网：OpenAI 兼容接口 ----------

    public static async Task<string> AskOnlineAsync(string question, SentenceItem? context)
    {
        var cfg = Config;
        if (!cfg.UseOnline || string.IsNullOrWhiteSpace(cfg.ApiKey))
            return LocalAnswer(question, context);

        string contextLine = context == null
            ? ""
            : $"当前练习句子：{context.English}（{context.Chinese}）。提示：{context.Hint}\n";

        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            var body = new
            {
                model = cfg.Model,
                messages = new object[]
                {
                    new { role = "system", content = "你是简洁的英语语法老师。用中文回答，先给结论再给例句，控制在120字内。" },
                    new { role = "user", content = contextLine + "学生问：" + question }
                },
                temperature = 0.3
            };
            string json = JsonSerializer.Serialize(body);
            using var req = new HttpRequestMessage(HttpMethod.Post, cfg.Endpoint)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
            req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", cfg.ApiKey);
            using var resp = await client.SendAsync(req);
            string respText = await resp.Content.ReadAsStringAsync();
            if (!resp.IsSuccessStatusCode) return "【在线回答失败】" + Short(respText) + "\n\n" + LocalAnswer(question, context);

            using var doc = JsonDocument.Parse(respText);
            string answer = doc.RootElement.GetProperty("choices")[0]
                                .GetProperty("message").GetProperty("content").GetString() ?? "";
            return string.IsNullOrWhiteSpace(answer) ? LocalAnswer(question, context) : answer.Trim();
        }
        catch (Exception ex)
        {
            return "【在线连接失败】" + ex.Message + "\n\n已切换本地讲解：\n" + LocalAnswer(question, context);
        }
    }

    private static string Short(string s) => s.Length > 160 ? s[..160] + "…" : s;
}
