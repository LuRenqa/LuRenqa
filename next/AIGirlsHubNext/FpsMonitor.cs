using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AIGirlsHubNext;

/// <summary>用 PresentMon 采集目标进程的 FPS（与 PowerShell 版同一套列回退策略）。</summary>
public sealed class FpsMonitor : IDisposable
{
    private int _targetPid;
    private readonly string _pmPath;
    private readonly object _gate = new();

    public FpsMonitor()
    {
        var root = PetAssets.Root;
        _pmPath = Path.Combine(root, "presentmon", "PresentMon.exe");
        if (!File.Exists(_pmPath))
        {
            var alt = Path.Combine(root, "presentmon", "PresentMon64.exe");
            if (File.Exists(alt)) _pmPath = alt;
        }
    }

    public bool Available => File.Exists(_pmPath);

    public void SetTarget(int pid)
    {
        lock (_gate) _targetPid = pid;
    }

    public void Start() { }

    public async Task<int> MeasureAsync(CancellationToken ct)
    {
        int pid;
        lock (_gate) pid = _targetPid;
        if (pid <= 0 || !Available) return -1;
        try
        {
            using var p = new Process
            {
                StartInfo = new ProcessStartInfo(_pmPath)
                {
                    Arguments = $"--process_id {pid} --timed 1 --output_stdout --v1_metrics --no_console_stats --stop_existing_session",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                },
            };
            p.Start();
            var output = await p.StandardOutput.ReadToEndAsync(ct);
            try { p.WaitForExit(4000); } catch { }
            return Parse(output);
        }
        catch { return -1; }
    }

    internal static int Parse(string csv)
    {
        var lines = csv.Split('\n')
            .Select(l => l.TrimEnd('\r'))
            .Where(l => l.Length > 0 && !l.StartsWith("["))
            .ToArray();
        if (lines.Length < 2) return -1;

        var cols = lines[0].Split(',');
        string[] candidates = { "msBetweenPresents", "msBetweenDisplayChange", "msBetweenAppStart", "msUntilDisplayed" };
        foreach (var cand in candidates)
        {
            var idx = Array.FindIndex(cols, c => c.Trim() == cand);
            if (idx < 0) continue;
            double sum = 0;
            int n = 0;
            for (int i = 1; i < lines.Length; i++)
            {
                var parts = lines[i].Split(',');
                if (parts.Length <= idx) continue;
                if (double.TryParse(parts[idx], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0.05)
                {
                    sum += v;
                    n++;
                }
            }
            if (n > 0 && sum > 0) return (int)Math.Round(1000.0 / (sum / n));
        }
        return -1;
    }

    public void Dispose() { }
}
