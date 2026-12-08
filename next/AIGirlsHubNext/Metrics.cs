using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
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

    private static string Esc(string s) =>
        (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");

    public static void Write(string note = "")
    {
        try
        {
            var at = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            var worst = FpsWorst == double.MaxValue ? 0 : FpsWorst;
            var gcMb = Math.Round(GC.GetTotalMemory(false) / 1024.0 / 1024.0, 1);
            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"version\": \"F0.0.1-alpha\",\n");
            sb.Append("  \"note\": \"").Append(Esc(note)).Append("\",\n");
            sb.Append("  \"at\": \"").Append(at).Append("\",\n");
            sb.Append("  \"startupMs\": ").Append(StartupMs.ToString("0.##", CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"workingSetMb\": ").Append(WorkingSetMb).Append(",\n");
            sb.Append("  \"gcMb\": ").Append(gcMb.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"fpsAvg\": ").Append(FpsAvg.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"fpsWorst\": ").Append(worst.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"particles\": ").Append(Particles).Append(",\n");
            sb.Append("  \"clickThrough\": ").Append(ClickThrough ? "true" : "false").Append(",\n");
            sb.Append("  \"glass\": \"").Append(Esc(GlassMode)).Append("\",\n");
            sb.Append("  \"os\": \"").Append(Esc(Environment.OSVersion.VersionString)).Append("\"\n");
            sb.Append("}\n");

            var dir = DataDir;
            File.WriteAllText(Path.Combine(dir, "metrics.json"), sb.ToString());
            File.AppendAllText(Path.Combine(dir, "metrics.log"),
                $"{at}  startup={StartupMs:F0}ms  ws={WorkingSetMb}MB  gc={gcMb}MB  fps={FpsAvg}/{worst}  particles={Particles}  clickThrough={ClickThrough}  glass={GlassMode}  {note}\r\n");
        }
        catch { }
    }
}
