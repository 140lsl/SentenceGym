using System;
using System.Collections.Generic;
using System.IO;
using System.Media;

namespace SentenceGym.Services;

/// <summary>
/// 全站音效：按钮“嗒”、答对上行小铃、答错下行短音、升级琶音、整组完成收尾。
/// 全部在本地合成短 WAV，不依赖系统提示音；音量压得低，听久了不烦。
/// </summary>
public static class ClickSound
{
    private static readonly string CacheDir = AppPaths.Combine("sfx");
    private static readonly Dictionary<string, SoundPlayer> Players = new(StringComparer.OrdinalIgnoreCase);
    private static bool _enabled = true;

    public static bool Enabled
    {
        get => _enabled;
        set => _enabled = value;
    }

    public static void Play() => PlayClick();

    public static void PlayClick() =>
        Play("click", new[] { 1250.0 }, 0.045, 0.0, 5200, "click");

    public static void PlaySuccess() =>
        Play("success", new[] { 880.0, 1320.0 }, 0.095, 0.035, 4300, "chime");

    public static void PlayError() =>
        Play("error", new[] { 620.0, 430.0 }, 0.095, 0.045, 3400, "soft");

    public static void PlayLevelUp() =>
        Play("levelup", new[] { 660.0, 880.0, 1170.0, 1560.0 }, 0.10, 0.02, 3900, "chime");

    public static void PlayComplete() =>
        Play("complete", new[] { 523.0, 659.0, 784.0, 1047.0 }, 0.11, 0.025, 4000, "chime");

    private static void Play(string name, double[] frequencies, double noteSeconds, double gapSeconds,
                             short amplitude, string shape)
    {
        if (!_enabled) return;
        try
        {
            string path = EnsureFile(name, frequencies, noteSeconds, gapSeconds, amplitude, shape);
            if (!Players.TryGetValue(name, out SoundPlayer? player))
            {
                player = new SoundPlayer(path);
                Players[name] = player;
            }
            player.Play();
        }
        catch { /* 静默失败，不影响操作 */ }
    }

    private static readonly HashSet<string> Ready = new(StringComparer.OrdinalIgnoreCase);

    private static string EnsureFile(string name, double[] frequencies, double noteSeconds, double gapSeconds,
                                     short amplitude, string shape)
    {
        Directory.CreateDirectory(CacheDir);
        string path = Path.Combine(CacheDir, name + ".wav");
        if (Ready.Contains(name) && File.Exists(path)) return path;
        if (!File.Exists(path) || new FileInfo(path).Length < 100)
            WriteSequence(path, frequencies, noteSeconds, gapSeconds, amplitude, shape);
        Ready.Add(name);
        return path;
    }

    /// <summary>合成一小段音符序列；notes 是每个音的中心频率，shape 决定泛音比例。</summary>
    private static void WriteSequence(string path, double[] frequencies, double noteSeconds,
                                      double gapSeconds, short amplitude, string shape)
    {
        const int sampleRate = 22050;
        int noteSamples = Math.Max(1, (int)(sampleRate * noteSeconds));
        int gapSamples = Math.Max(0, (int)(sampleRate * gapSeconds));
        int total = frequencies.Length * (noteSamples + gapSamples);
        var data = new short[total];

        int offset = 0;
        foreach (double frequency in frequencies)
        {
            for (int i = 0; i < noteSamples; i++)
            {
                double t = (double)i / sampleRate;
                double progress = (double)i / noteSamples;
                double envelope = shape == "click"
                    ? Math.Exp(-t * 90)
                    : Math.Min(1, progress * 12) * Math.Pow(1 - progress, 1.6);
                double tone = Math.Sin(2 * Math.PI * frequency * t);
                if (shape == "click")
                    tone += Math.Sin(2 * Math.PI * 560 * t) * 0.45;
                else if (shape == "chime")
                    tone += Math.Sin(2 * Math.PI * frequency * 2 * t) * 0.18;
                else if (shape == "soft")
                    tone += Math.Sin(2 * Math.PI * frequency * 1.5 * t) * 0.10;
                data[offset + i] = (short)(tone * envelope * amplitude);
            }
            offset += noteSamples + gapSamples;
        }

        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var bw = new BinaryWriter(fs);
        int dataBytes = data.Length * 2;

        bw.Write(new[] { 'R', 'I', 'F', 'F' });
        bw.Write(36 + dataBytes);
        bw.Write(new[] { 'W', 'A', 'V', 'E' });
        bw.Write(new[] { 'f', 'm', 't', ' ' });
        bw.Write(16);
        bw.Write((short)1);          // PCM
        bw.Write((short)1);          // mono
        bw.Write(sampleRate);
        bw.Write(sampleRate * 2);    // byte rate
        bw.Write((short)2);          // block align
        bw.Write((short)16);         // bits
        bw.Write(new[] { 'd', 'a', 't', 'a' });
        bw.Write(dataBytes);
        foreach (short sample in data) bw.Write(sample);
    }
}
