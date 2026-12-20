using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SentenceGym.Services;

/// <summary>
/// 依存句法解析的宿主：拉起本地 Python sidecar（spaCy），按行收发 JSON。
/// 引擎找不到时优雅降级，调用方回退到规则解析。
/// </summary>
public sealed class ParserService : IDisposable
{
    private static readonly Lazy<ParserService> _lazy = new(() => new ParserService());
    public static ParserService Shared => _lazy.Value;

    private readonly object _sync = new();
    private Process? _process;
    private string? _python;
    private string? _scriptDir;
    private string _stderr = "";
    private bool _started;
    private int _seq;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, ParserResult> _cache = new();
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    private ParserService() { }

    public bool Available
    {
        get
        {
            ResolvePaths();
            return _python != null && _scriptDir != null;
        }
    }

    public string EngineInfo
    {
        get
        {
            ResolvePaths();
            if (_python == null) return "解析引擎未找到（缺少 pipeline/parser_service.py 或 Python）";
            return "spaCy en_core_web_sm · 本地离线";
        }
    }

    private void ResolvePaths()
    {
        if (_scriptDir != null) return;

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            string candidate = Path.Combine(dir.FullName, "pipeline");
            if (File.Exists(Path.Combine(candidate, "parser_service.py")))
            {
                _scriptDir = candidate;
                break;
            }
            dir = dir.Parent;
        }
        if (_scriptDir == null) return;

        string venv = Path.Combine(_scriptDir, ".venv", "Scripts", "python.exe");
        if (File.Exists(venv))
        {
            _python = venv;
            return;
        }
        _python = "python";
    }

    private void EnsureStarted()
    {
        lock (_sync)
        {
            if (_started && _process is { HasExited: false }) return;

            ResolvePaths();
            if (_python == null || _scriptDir == null)
                throw new InvalidOperationException("找不到本地解析引擎（pipeline/parser_service.py）。");


            var psi = new ProcessStartInfo
            {
                FileName = _python,
                Arguments = "-X utf8 parser_service.py",
                WorkingDirectory = _scriptDir,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardInputEncoding = new UTF8Encoding(false),
                StandardErrorEncoding = Encoding.UTF8
            };

            var process = new Process { StartInfo = psi };
            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data == null) return;
                _stderr = (_stderr + "\n" + e.Data);
                if (_stderr.Length > 4000) _stderr = _stderr[^4000..];
            };
            process.Start();
            process.BeginErrorReadLine();

            string? ready = process.StandardOutput.ReadLine();
            if (ready == null || !ready.Contains("\"ready\"", StringComparison.Ordinal))
            {
                string detail = _stderr.Trim();
                try { process.Kill(true); } catch { }
                throw new InvalidOperationException("解析引擎启动失败。" + (detail.Length > 0 ? "\n" + detail : ""));
            }

            _process = process;
            _started = true;
        }
    }

    public async Task WarmUpAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!_started) await Task.Run(EnsureStarted, ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<ParserResult> ParseAsync(string text, CancellationToken ct = default)
    {
        string key = text.Trim();
        if (key.Length == 0) throw new ArgumentException("句子为空。");
        if (_cache.TryGetValue(key, out var cached)) return cached;

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!_started) await Task.Run(EnsureStarted, ct).ConfigureAwait(false);

            var process = _process ?? throw new InvalidOperationException("解析引擎没有就绪。");
            int id = ++_seq;
            string payload = JsonSerializer.Serialize(new { text = key, id });
            process.StandardInput.WriteLine(payload);
            process.StandardInput.Flush();

            while (true)
            {
                string? line;
                try
                {
                    line = await process.StandardOutput.ReadLineAsync(ct).AsTask()
                        .WaitAsync(TimeSpan.FromSeconds(20), ct).ConfigureAwait(false);
                }
                catch (TimeoutException)
                {
                    Reset();
                    throw new TimeoutException("解析超时，已重启解析引擎。");
                }

                if (line == null)
                {
                    string detail = _stderr.Trim();
                    Reset();
                    throw new InvalidOperationException("解析引擎退出了。" + (detail.Length > 0 ? "\n" + detail : ""));
                }

                if (string.IsNullOrWhiteSpace(line)) continue;
                ParserResult? result;
                try { result = JsonSerializer.Deserialize<ParserResult>(line, JsonOpts); }
                catch (JsonException) { continue; }

                if (result == null) continue;
                if (result.Ready == true) continue;
                if (result.Id != id) continue;
                if (!result.Ok) throw new InvalidOperationException(result.Error ?? "解析失败。");

                if (_cache.Count > 300) _cache.Clear();
                _cache[key] = result;
                return result;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private void Reset()
    {
        lock (_sync)
        {
            try { _process?.Kill(true); } catch { }
            _process = null;
            _started = false;
        }
    }

    public void Dispose() => Reset();
}

public sealed class ParserResult
{
    public int? Id { get; set; }
    public bool Ok { get; set; }
    public string? Error { get; set; }
    public bool? Ready { get; set; }
    public string Structure { get; set; } = "";
    public string Model { get; set; } = "";
    public double Ms { get; set; }
    public List<ParserToken> Tokens { get; set; } = new();
    public List<ParserClause> Clauses { get; set; } = new();
    public List<string> Notes { get; set; } = new();
}

public sealed class ParserToken
{
    public int I { get; set; }
    public string Text { get; set; } = "";
    public string Lemma { get; set; } = "";
    public string Pos { get; set; } = "";
    public string PosCn { get; set; } = "";
    public string Tag { get; set; } = "";
    public string Dep { get; set; } = "";
    public int Head { get; set; }
    public string HeadText { get; set; } = "";
    public string Role { get; set; } = "";
    public string Phrase { get; set; } = "";
    public bool Uncertain { get; set; }
    public string MachineRole { get; set; } = "";
    public bool Corrected { get; set; }
}

public sealed class ParserClause
{
    public string Kind { get; set; } = "";
    public string Introducer { get; set; } = "";
    public string Span { get; set; } = "";
    public int Start { get; set; }
    public int End { get; set; }
}
