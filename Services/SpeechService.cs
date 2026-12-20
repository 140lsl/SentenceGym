using System.IO;
using System.Media;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SentenceGym.Services;

/// <summary>
/// 朗读服务：先用 SAPI 把整句合成成 WAV 缓存到本地，再由 SoundPlayer 播放。
/// 这样第一次之后（以及启动预热过的句子）点一下就能出声，不用等引擎现合成。
/// </summary>
public static class SpeechService
{
    private static readonly string CacheDir = AppPaths.Combine("tts");
    private const string CacheVersion = "v5";
    private static int _volumeLevel = 2;
    private static int _rateLevel;

    /// <summary>当前朗读档位，0=轻、1=标准、2=大声、3=最大。</summary>
    public static int VolumeLevel => _volumeLevel;

    public static string VolumeKey => _volumeLevel switch
    {
        0 => "soft",
        1 => "standard",
        2 => "loud",
        _ => "max"
    };

    public static string VolumeLabel => _volumeLevel switch
    {
        0 => "轻",
        1 => "标准",
        2 => "大声",
        _ => "最大"
    };

    public static string RateKey => _rateLevel == 1 ? "slow" : "normal";

    public static string RateLabel => _rateLevel == 1 ? "慢速" : "正常";

    public static void ConfigureVolume(string? value)
    {
        _volumeLevel = value switch
        {
            "soft" => 0,
            "standard" => 1,
            "max" => 3,
            _ => 2
        };
    }

    public static void ConfigureRate(string? value)
    {
        _rateLevel = string.Equals(value, "slow", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
    }

    /// <summary>给课程词卡上的快捷按钮用；返回切换后的档位名。</summary>
    public static string CycleVolume()
    {
        _volumeLevel = (_volumeLevel + 1) % 4;
        return VolumeLabel;
    }

    /// <summary>词卡上的速度按钮；正常 ↔ 慢速。</summary>
    public static string CycleRate()
    {
        _rateLevel = _rateLevel == 1 ? 0 : 1;
        return RateLabel;
    }

    private static readonly object Gate = new();
    private static readonly HashSet<string> Building = new();
    private static SoundPlayer? _player;
    private static bool _unavailable;
    private static int _playbackGeneration;

    /// <summary>可播放（缓存已就绪或已排队合成）返回 true；系统没有英文语音包返回 false。</summary>
    public static bool TrySpeak(string text, Action<string>? status = null) =>
        TrySpeakCore(text, _rateLevel, status);

    /// <summary>按慢速示范一次，不改变全局速度设置；缓存和正常速度分开。</summary>
    public static bool TrySpeakSlow(string text, Action<string>? status = null) =>
        TrySpeakCore(text, 1, status);

    private static bool TrySpeakCore(string text, int rateLevel, Action<string>? status)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        string path = PathFor(text, rateLevel);
        int generation = Interlocked.Increment(ref _playbackGeneration);

        if (File.Exists(path))
        {
            Play(path);
            status?.Invoke("playing");
            return true;
        }

        status?.Invoke("preparing");
        _ = Task.Run(() =>
        {
            string? built = Build(text, path, rateLevel);
            // 连翻词卡时，上一个词的合成可能比新词晚回来；过期的请求不再抢播放。
            if (generation != Volatile.Read(ref _playbackGeneration))
            {
                status?.Invoke("superseded");
                return;
            }

            if (built != null)
            {
                Play(built);
                status?.Invoke("playing");
            }
            else
            {
                status?.Invoke("failed");
            }
        });

        return !_unavailable;
    }

    /// <summary>一个词一个词地读，等前一个词真正读完再读下一个，避免抢播放。</summary>
    public static Task<bool> SpeakSequenceAsync(IEnumerable<string> words, int gapMilliseconds = 90)
    {
        var items = words
            .Select(w => w.Trim())
            .Where(w => w.Length > 0)
            .ToArray();
        if (items.Length == 0) return Task.FromResult(false);

        return Task.Run(() =>
        {
            int generation = Interlocked.Increment(ref _playbackGeneration);
            _player?.Stop();
            foreach (string word in items)
            {
                if (generation != Volatile.Read(ref _playbackGeneration)) return false;
                string path = PathFor(word, _rateLevel);
                string? built = File.Exists(path) ? path : Build(word, path, _rateLevel);
                if (built == null) return false;

                try
                {
                    using var player = new SoundPlayer(built);
                    player.PlaySync();
                }
                catch
                {
                    return false;
                }

                if (gapMilliseconds > 0) Thread.Sleep(gapMilliseconds);
            }
            return true;
        });
    }

    /// <summary>后台预合成，不播放。用来消掉“第一次点要等半天”。</summary>
    public static void Preload(IEnumerable<string> texts, int max = 12)
    {
        var list = texts.Where(t => !string.IsNullOrWhiteSpace(t)).Distinct().Take(max).ToList();
        if (list.Count == 0) return;
        Task.Run(() =>
        {
            foreach (string text in list)
            {
                if (_unavailable) return;
                string path = PathFor(text, _rateLevel);
                if (File.Exists(path)) continue;
                Build(text, path, _rateLevel);
            }
        });
    }

    private static string PathFor(string text, int rateLevel)
    {
        string key = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(text.Trim().ToLowerInvariant())))
            .Substring(0, 16);
        Directory.CreateDirectory(CacheDir);
        return Path.Combine(CacheDir, CacheVersion + "-" + _volumeLevel + "-" + rateLevel + "-" + key + ".wav");
    }

    private static void TryPickEnglishVoice(dynamic voice)
    {
        try
        {
            dynamic voices = voice.GetVoices();
            int count = voices.Count;
            object? best = null;
            int bestScore = 0;

            for (int i = 0; i < count; i++)
            {
                dynamic token = voices.Item(i);
                string desc = token.GetDescription();
                int score = 0;
                if (desc.Contains("English", StringComparison.OrdinalIgnoreCase)) score += 10;
                if (desc.Contains("United States", StringComparison.OrdinalIgnoreCase)) score += 3;
                if (desc.Contains("Zira", StringComparison.OrdinalIgnoreCase)) score += 2;
                if (desc.Contains("David", StringComparison.OrdinalIgnoreCase) ||
                    desc.Contains("Mark", StringComparison.OrdinalIgnoreCase)) score += 1;
                if (desc.Contains("Chinese", StringComparison.OrdinalIgnoreCase) ||
                    desc.Contains("Huihui", StringComparison.OrdinalIgnoreCase)) score -= 20;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = token;
                }
            }

            if (best != null) voice.Voice = best;
        }
        catch
        {
            // 系统没有可切换的英文语音时，保留默认语音；朗读仍能工作。
        }
    }

    private static string? Build(string text, string path, int rateLevel)
    {
        lock (Gate)
        {
            if (File.Exists(path)) return path;
            if (_unavailable) return null;
            if (!Building.Add(path)) return null;
        }

        try
        {
            Type? voiceType = Type.GetTypeFromProgID("SAPI.SpVoice");
            Type? streamType = Type.GetTypeFromProgID("SAPI.SpFileStream");
            if (voiceType == null || streamType == null)
            {
                _unavailable = true;
                return null;
            }

            string temp = path + ".tmp";
            dynamic voice = Activator.CreateInstance(voiceType)!;
            dynamic stream = Activator.CreateInstance(streamType)!;

            // 中文 Windows 的 SAPI 默认常常是 Huihui（中文女声）在念英文，
            // 口音重、气声轻。优先切到系统里的英文语音，通常自带 Zira。
            TryPickEnglishVoice(voice);

            const int SSFMCreateForWrite = 3;
            stream.Open(temp, SSFMCreateForWrite, false);
            voice.AudioOutputStream = stream;
            voice.Rate = rateLevel == 1 ? -2 : 0;
            voice.Volume = 100;
            voice.Speak(text, 0);
            stream.Close();

            // SAPI 生成的英文语音峰值常常只有 0.3–0.5，直接播放会显得小。
            // 缓存前做一次峰值归一化；旧缓存不带 v2 前缀，不会继续复用小声版本。
            try { BoostWav(temp, _volumeLevel); } catch { /* 归一化失败仍然保留原始语音 */ }

            if (!File.Exists(temp) || new FileInfo(temp).Length < 1024)
            {
                try { File.Delete(temp); } catch { }
                return null;
            }
            File.Move(temp, path, overwrite: true);
            return path;
        }
        catch
        {
            _unavailable = true;
            return null;
        }
        finally
        {
            lock (Gate) Building.Remove(path);
        }
    }

    /// <summary>
    /// SAPI 写出的 WAV 是 16-bit PCM；按峰值归一化到约 -0.8 dBFS。
    /// 只改 data 段的采样，不改采样率、声道和文件长度。
    /// </summary>
    private static void BoostWav(string path, int level)
    {
        byte[] bytes = File.ReadAllBytes(path);
        if (bytes.Length < 44 ||
            Encoding.ASCII.GetString(bytes, 0, 4) != "RIFF" ||
            Encoding.ASCII.GetString(bytes, 8, 4) != "WAVE")
            return;

        int pos = 12;
        int dataOffset = -1;
        int dataSize = 0;
        short bits = 0;
        while (pos + 8 <= bytes.Length)
        {
            string id = Encoding.ASCII.GetString(bytes, pos, 4);
            int size = BitConverter.ToInt32(bytes, pos + 4);
            if (id == "fmt " && size >= 16 && pos + 8 + size <= bytes.Length)
            {
                bits = BitConverter.ToInt16(bytes, pos + 22);
            }
            else if (id == "data")
            {
                dataOffset = pos + 8;
                dataSize = size > 0 && dataOffset + size <= bytes.Length
                    ? size
                    : bytes.Length - dataOffset;
                break;
            }

            if (size <= 0) break;
            pos += 8 + size;
            if ((size & 1) == 1) pos++;
        }

        if (bits != 16 || dataOffset < 0 || dataSize < 2) return;

        int samples = dataSize / 2;
        int peak = 0;
        for (int i = 0; i < samples; i++)
        {
            short value = BitConverter.ToInt16(bytes, dataOffset + i * 2);
            int abs = value < 0 ? -value : value;
            if (abs > peak) peak = abs;
        }

        if (peak < 400) return;

        // 轻/标准只做电平归一化；大声/最大再压一点动态，让短句的 RMS 真的上去，
        // 而不是只把峰值贴到 0 dBFS、听感还是小。
        double targetPeak = level switch
        {
            0 => 0.62,
            1 => 0.82,
            2 => 0.95,
            _ => 0.99
        };
        double drive = level switch
        {
            2 => 1.35,
            3 => 2.0,
            _ => 1.0
        };
        double gain = targetPeak * 32767.0 / peak;
        double tanhDrive = Math.Tanh(drive);

        for (int i = 0; i < samples; i++)
        {
            int offset = dataOffset + i * 2;
            int value = BitConverter.ToInt16(bytes, offset);
            double sample = value * gain / 32767.0;
            if (drive > 1.01)
                sample = Math.Tanh(sample * drive) / tanhDrive;
            int boosted = (int)Math.Round(sample * 32767.0);
            boosted = Math.Clamp(boosted, short.MinValue, short.MaxValue);
            bytes[offset] = (byte)(boosted & 0xFF);
            bytes[offset + 1] = (byte)((boosted >> 8) & 0xFF);
        }
        File.WriteAllBytes(path, bytes);
    }

    private static void Play(string path)
    {
        try
        {
            _player?.Stop();
            _player = new SoundPlayer(path);
            _player.Play();
        }
        catch { /* 播放失败不影响答题 */ }
    }
}
