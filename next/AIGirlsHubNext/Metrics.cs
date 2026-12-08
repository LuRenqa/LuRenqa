using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;

namespace AIGirlsHubNext;

/// <summary>F0.0.1-alpha 原型指标采集：冷启动、常驻内存、帧率。</summary>
public static class Metrics
{
    private static int _frames;
    private static int _framesAtMark;
    private static long _ticks;
    private static readonly Stopwatch FpsClock = Stopwatch.StartNew();
    private static readonly object Gate = new();

    public static double StartupMs { get; set; } = -1;
    public static double FpsAvg { get; private set; }
    public static double FpsWorst { get; private set; } = double.MaxValue;
    public static int Particles { get; set; }
    public static bool ClickThrough { get; set; }
    public static string GlassMode { get; set; } = "none";

    public static string DataDir
    {
        get
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AI娘集中营-F0");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static void Start() => _ticks = Stopwatch.GetTimestamp();

    public static void StopStartup() => StartupMs = (Stopwatch.GetTimestamp() - _ticks) * 1000.0 / Stopwatch.Frequency;

    public static void Frame()
    {
        Interlocked.Increment(ref _frames);
        var elapsed = FpsClock.Elapsed.TotalSeconds;
        if (elapsed < 1.0) return;
        lock (Gate)
        {
            var cur = (_frames - _framesAtMark) / elapsed;
            FpsAvg = Math.Round(cur, 1);
            if (cur < FpsWorst) FpsWorst = Math.Round(cur, 1);
            _framesAtMark = _frames;
        }
        FpsClock.Restart();
    }

    public static long WorkingSetMb => Process.GetCurrentProcess().WorkingSet64 / 1024 / 1024;

    public static void Write(string note = "")
    {
        try
        {
            var snap = new
            {
                version = "F0.0.1-alpha",
                note,
                at = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                startupMs = StartupMs,
                workingSetMb = WorkingSetMb,
                gcMb = Math.Round(GC.GetTotalMemory(false) / 1024.0 / 1024.0, 1),
                fpsAvg = FpsAvg,
                fpsWorst = FpsWorst == double.MaxValue ? 0 : FpsWorst,
                particles = Particles,
                clickThrough = ClickThrough,
                glass = GlassMode,
                os = Environment.OSVersion.VersionString
            };
            var path = Path.Combine(DataDir, "metrics.json");
            File.WriteAllText(path, JsonSerializer.Serialize(snap, new JsonSerializerOptions { WriteIndented = true }));
            File.AppendAllText(Path.Combine(DataDir, "metrics.log"),
                $"{snap.at}  startup={snap.startupMs:F0}ms  ws={snap.workingSetMb}MB  gc={snap.gcMb}MB  fps={snap.fpsAvg}/{snap.fpsWorst}  particles={snap.particles}  clickThrough={snap.clickThrough}  glass={snap.glass}  {note}\r\n");
        }
        catch { }
    }
}
