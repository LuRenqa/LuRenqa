using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace AIGirlsHubNext;

/// <summary>素材定位（esports 立绘 / icons 头像 / mutter 台词），兼容开发目录和安装目录。</summary>
public static class PetAssets
{
    public static readonly string[] PetIds =
    {
        "whale", "neko", "glm", "grok", "kimi", "qwen", "mimo", "gptniang", "xiaoke"
    };

    private static string? _root;

    public static string? Root
    {
        get
        {
            if (_root != null) return _root.Length == 0 ? null : _root;
            foreach (var cand in Candidates())
            {
                if (cand is not null && (Directory.Exists(Path.Combine(cand, "esports")) || Directory.Exists(Path.Combine(cand, "icons"))))
                {
                    _root = cand;
                    return _root;
                }
            }
            _root = "";
            return null;
        }
    }

    private static IEnumerable<string?> Candidates()
    {
        // 安装包形态：exe 旁边的 assets/
        var local = Path.Combine(AppContext.BaseDirectory, "assets");
        if (Directory.Exists(local)) yield return local;

        var env = Environment.GetEnvironmentVariable("AIHUB_ASSET_ROOT");
        if (!string.IsNullOrWhiteSpace(env)) yield return env;

        yield return @"D:\AI娘集中营";

        // 开发目录：从输出目录往上找 dsh-ai-widget-hub\assets
        string? dev = null;
        try
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            for (int i = 0; i < 10 && dir != null; i++, dir = dir.Parent)
            {
                var p = Path.Combine(dir.FullName, "dsh-ai-widget-hub", "assets");
                if (Directory.Exists(p)) { dev = p; break; }
            }
        }
        catch { }
        if (dev is not null) yield return dev;
    }

    public static string? EsportsPath(string id) => Find(Path.Combine("esports", id + ".png"));

    /// <summary>角色壁纸（assets/backgrounds/<id>.png），没有就用电竞立绘兜底。</summary>
    public static string? BackgroundPath(string id)
    {
        var p = Find(Path.Combine("backgrounds", id + ".png"));
        if (p is not null) return p;
        foreach (var root in Roots())
        {
            var cand = new[]
            {
                Path.Combine(root, "assets", "backgrounds", id + ".png"),
                Path.Combine(root, "Assets", "backgrounds", id + ".png"),
                Path.Combine(root, "..", "Assets", "backgrounds", id + ".png"),
            };
            foreach (var c2 in cand) if (File.Exists(c2)) return Path.GetFullPath(c2);
        }
        return EsportsPath(id);
    }

    public static Bitmap? LoadBackground(string id, int decodeWidth = 1920)
    {
        var path = BackgroundPath(id);
        if (path is null) return null;
        try
        {
            using var fs = File.OpenRead(path);
            return Bitmap.DecodeToWidth(fs, decodeWidth, BitmapInterpolationMode.HighQuality);
        }
        catch { return null; }
    }

    public static string? IconPath(string id) => Find(Path.Combine("icons", id + ".png"));

    private static string? Find(string rel)
    {
        var root = Root;
        if (root is null) return null;
        var p = Path.Combine(root, rel);
        return File.Exists(p) ? p : null;
    }

    /// <summary>按显示尺寸解码，避免把 1024×1536 原图整幅塞进内存。</summary>
    public static Bitmap? LoadEsports(string id, int decodeWidth = 320)
    {
        var path = EsportsPath(id);
        if (path is null) return null;
        try
        {
            using var fs = File.OpenRead(path);
            return Bitmap.DecodeToWidth(fs, decodeWidth, BitmapInterpolationMode.HighQuality);
        }
        catch { return null; }
    }

    /// <summary>按变体加载：0=状态1，1=状态2，2=电竞。</summary>
    public static Bitmap? LoadVariant(string id, int variant, int decodeWidth = 320)
    {
        var path = FindVariant(id, variant);
        if (path is null) return null;
        try
        {
            using var fs = File.OpenRead(path);
            return Bitmap.DecodeToWidth(fs, decodeWidth, BitmapInterpolationMode.HighQuality);
        }
        catch { return null; }
    }

    public static string? FindVariant(string id, int variant)
    {
        if (variant >= 2) return EsportsPath(id);
        foreach (var name in VariantNames(id, variant))
        {
            foreach (var dir in VariantDirsFor(id))
            {
                var p = Path.Combine(dir, name);
                if (File.Exists(p)) return p;
            }
        }
        return EsportsPath(id);
    }

    private static IEnumerable<string> VariantDirsFor(string id)
    {
        foreach (var root in Roots())
        {
            yield return Path.Combine(root, "widgets", id, "assets");
            yield return Path.Combine(root, "assets", "widgets", id, "assets");
            yield return Path.Combine(root, "assets", "widgets", id);
        }
    }

    private static List<string> Roots()
    {
        var list = new List<string>();
        void Add(string? p) { if (!string.IsNullOrEmpty(p) && !list.Contains(p!)) list.Add(p!); }
        try { Add(AppContext.BaseDirectory); } catch { }
        try { Add(Path.Combine(AppContext.BaseDirectory, "assets")); } catch { }
        Add(Root);
        Add(Environment.GetEnvironmentVariable("AIHUB_ASSET_ROOT"));
        Add(@"D:\AI娘集中营");
        return list;
    }

    /// <summary>普通形态文件名候选（whale 的 Q 版叫 DSniang1.png）。</summary>
    private static IEnumerable<string> VariantNames(string id, int variant)
    {
        var idx = variant == 1 ? "2" : "1";
        yield return id + idx + ".png";
        if (variant == 0)
        {
            yield return "DSniang1.png";
            yield return "dsniang1.png";
        }
    }

    public static Bitmap? LoadIcon(string id, int decodeWidth = 64)
    {
        var path = IconPath(id);
        if (path is null) return null;
        try
        {
            using var fs = File.OpenRead(path);
            return Bitmap.DecodeToWidth(fs, decodeWidth, BitmapInterpolationMode.HighQuality);
        }
        catch { return null; }
    }

    public static IReadOnlyList<string> MutterLines()
    {
        var path = Root is null ? null : Path.Combine(Root, "mutter-lines.txt");
        if (path is null || !File.Exists(path)) return new[] { "好模型...", "喵？", "今天也要加油哦～", "你在忙什么呀？" };
        try
        {
            var lines = File.ReadAllLines(path)
                .Select(l => l.Trim())
                .Where(l => l.Length > 2 && char.IsDigit(l[0]) && l.Contains('.'))
                .Select(l => l[(l.IndexOf('.') + 1)..].Trim().TrimEnd('↓'))
                .Where(l => l.Length > 0)
                .ToList();
            return lines.Count > 0 ? lines : new[] { "喵？" };
        }
        catch { return new[] { "喵？" }; }
    }
}
