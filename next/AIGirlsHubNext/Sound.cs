using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NAudio.Wave;

namespace AIGirlsHubNext;

/// <summary>点击音效：播放角色素材里的 D1.mp3 或用户选择的片段（找不到就静默）。</summary>
public static class Sound
{
    private static WaveOutEvent? _out;
    private static AudioFileReader? _reader;
    private static readonly object Gate = new();

    public static void PlayClick(string petId) => PlayClick(petId, "", 0.8);

    public static void PlayClick(string petId, string pick, double volume)
    {
        var path = ResolveClip(petId, pick);
        if (Environment.GetEnvironmentVariable("F0_SOUND_DEBUG") == "1")
        {
            try { File.AppendAllText(Path.Combine(Metrics.DataDir, "sound.log"), DateTime.Now.ToString("HH:mm:ss") + "  clip=" + (path ?? "(not found)") + Environment.NewLine); } catch { }
        }
        if (path is null) return;
        PlayFile(path, volume);
    }

    public static void PlayFile(string path, double volume)
    {
        try
        {
            lock (Gate)
            {
                try { _out?.Stop(); _out?.Dispose(); _reader?.Dispose(); } catch { }
                _reader = new AudioFileReader(path);
                _out = new WaveOutEvent { Volume = (float)Math.Clamp(volume, 0.0, 1.0) };
                _out.Init(_reader);
                _out.PlaybackStopped += (_, ev) =>
                {
                    if (ev.Exception is not null && Environment.GetEnvironmentVariable("F0_SOUND_DEBUG") == "1")
                    {
                        try { File.AppendAllText(Path.Combine(Metrics.DataDir, "sound.log"), DateTime.Now.ToString("HH:mm:ss") + "  stopped: " + ev.Exception.Message + Environment.NewLine); } catch { }
                    }
                };
                _out.Play();
            }
        }
        catch (Exception ex)
        {
            if (Environment.GetEnvironmentVariable("F0_SOUND_DEBUG") == "1")
            {
                try { File.AppendAllText(Path.Combine(Metrics.DataDir, "sound.log"), DateTime.Now.ToString("HH:mm:ss") + "  " + ex + Environment.NewLine); } catch { }
            }
        }
    }

    /// <summary>该角色可用的音效片段（mp3/wav 文件名，排序去重）。</summary>
    public static List<string> ListClips(string petId)
    {
        var names = new List<string>();
        foreach (var dir in ClipDirs(petId))
        {
            try
            {
                if (!Directory.Exists(dir)) continue;
                foreach (var f in Directory.GetFiles(dir))
                {
                    var ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext != ".mp3" && ext != ".wav") continue;
                    var n = Path.GetFileName(f);
                    if (!names.Contains(n, StringComparer.OrdinalIgnoreCase)) names.Add(n);
                }
            }
            catch { }
        }
        names.Sort(StringComparer.OrdinalIgnoreCase);
        return names;
    }

    public static string? ResolveClip(string petId, string pick)
    {
        if (!string.IsNullOrWhiteSpace(pick))
        {
            try
            {
                if (Path.IsPathRooted(pick) && File.Exists(pick)) return pick;
                foreach (var dir in ClipDirs(petId))
                {
                    var c = Path.Combine(dir, pick);
                    if (File.Exists(c)) return c;
                }
            }
            catch { }
        }
        if (!string.IsNullOrWhiteSpace(pick) && Path.IsPathRooted(pick)) return null;
        if (!string.IsNullOrWhiteSpace(pick))
        {
            // 选了片段但找不到 → 回退默认
        }
        return FindClip(petId);
    }

    private static List<string> Roots()
    {
        var roots = new List<string>();
        void Add(string? p)
        {
            if (string.IsNullOrEmpty(p)) return;
            try
            {
                var full = Path.GetFullPath(p!);
                if (!roots.Contains(full, StringComparer.OrdinalIgnoreCase)) roots.Add(full);
            }
            catch { }
        }

        try { Add(AppContext.BaseDirectory); } catch { }
        try { Add(Path.Combine(AppContext.BaseDirectory, "assets")); } catch { }
        try { Add(PetAssets.Root); } catch { }
        Add(Environment.GetEnvironmentVariable("AIHUB_ASSET_ROOT"));
        Add(@"D:\AI娘集中营");
        return roots;
    }

    private static IEnumerable<string> ClipDirs(string petId)
    {
        foreach (var root in Roots())
        {
            yield return Path.Combine(root, "widgets", petId, "assets");
            yield return Path.Combine(root, "assets", "widgets", petId, "assets");
        }
    }

    private static string? FindClip(string petId)
    {
        foreach (var dir in ClipDirs(petId))
        {
            foreach (var name in new[] { "D1.mp3", "click.mp3", "D1.wav" })
            {
                var c = Path.Combine(dir, name);
                if (File.Exists(c)) return c;
            }
        }

        // 兜底：任意角色目录下的 D1.mp3
        foreach (var root in Roots())
        {
            try
            {
                var dir = Path.Combine(root, "widgets");
                if (!Directory.Exists(dir)) continue;
                foreach (var d in Directory.GetDirectories(dir))
                {
                    var f = Path.Combine(d, "assets", "D1.mp3");
                    if (File.Exists(f)) return f;
                }
            }
            catch { }
        }
        return null;
    }
}
