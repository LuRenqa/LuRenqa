using System;
using System.Collections.Generic;
using System.IO;
using NAudio.Wave;

namespace AIGirlsHubNext;

/// <summary>点击音效：播放角色素材里的 D1.mp3（找不到就静默）。</summary>
public static class Sound
{
    private static WaveOutEvent? _out;
    private static AudioFileReader? _reader;
    private static readonly object Gate = new();

    public static void PlayClick(string petId)
    {
        try
        {
            var path = FindClip(petId);
            if (Environment.GetEnvironmentVariable("F0_SOUND_DEBUG") == "1")
            {
                try { File.AppendAllText(Path.Combine(Metrics.DataDir, "sound.log"), DateTime.Now.ToString("HH:mm:ss") + "  clip=" + (path ?? "(not found)") + Environment.NewLine); } catch { }
            }
            if (path is null) return;
            lock (Gate)
            {
                try { _out?.Stop(); _out?.Dispose(); _reader?.Dispose(); } catch { }
                _reader = new AudioFileReader(path);
                _out = new WaveOutEvent { Volume = 0.8f };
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

    private static string? FindClip(string petId)
    {
        var roots = new List<string>();
        void Add(string? p)
        {
            if (!string.IsNullOrEmpty(p) && !roots.Contains(p!)) roots.Add(p!);
        }

        try { Add(AppContext.BaseDirectory); } catch { }
        try { Add(Path.Combine(AppContext.BaseDirectory, "assets")); } catch { }
        try { Add(PetAssets.Root); } catch { }
        Add(Environment.GetEnvironmentVariable("AIHUB_ASSET_ROOT"));
        Add(@"D:\AI娘集中营");

        foreach (var root in roots)
        {
            if (!Directory.Exists(root)) continue;
            var candidates = new[]
            {
                Path.Combine(root, "widgets", petId, "assets", "D1.mp3"),
                Path.Combine(root, "assets", "widgets", petId, "assets", "D1.mp3"),
                Path.Combine(root, "widgets", petId, "assets", "click.mp3"),
            };
            foreach (var c in candidates)
            {
                if (File.Exists(c)) return c;
            }
        }

        // 兜底：任意角色目录下的 D1.mp3
        foreach (var root in roots)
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
