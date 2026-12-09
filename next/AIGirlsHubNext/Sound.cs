using System;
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
            if (path is null) return;
            lock (Gate)
            {
                try { _out?.Stop(); _out?.Dispose(); _reader?.Dispose(); } catch { }
                _reader = new AudioFileReader(path);
                _out = new WaveOutEvent { Volume = 0.8f };
                _out.Init(_reader);
                _out.Play();
            }
        }
        catch { }
    }

    private static string? FindClip(string petId)
    {
        var roots = new[]
        {
            PetAssets.Root,
            Environment.GetEnvironmentVariable("AIHUB_ASSET_ROOT"),
        };
        foreach (var root in roots)
        {
            if (string.IsNullOrEmpty(root)) continue;
            var candidates = new[]
            {
                Path.Combine(root, "widgets", petId, "assets", "D1.mp3"),
                Path.Combine(root, "widgets", petId, "assets", "click.mp3"),
                Path.Combine(root, petId, "D1.mp3"),
            };
            foreach (var c in candidates) if (File.Exists(c)) return c;
            try
            {
                var dir = Path.Combine(root, "widgets");
                if (Directory.Exists(dir))
                {
                    foreach (var d in Directory.GetDirectories(dir))
                    {
                        var f = Path.Combine(d, "assets", "D1.mp3");
                        if (File.Exists(f)) return f;
                    }
                }
            }
            catch { }
        }
        return null;
    }
}
