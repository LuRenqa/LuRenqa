using System;
using System.Collections.Generic;
using System.Linq;
using AIGirlsHubNext.Sensors;

namespace AIGirlsHubNext;

public sealed class RecSample
{
    public int T;
    public double CpuLoad, CpuTemp, CpuPow;
    public double MemPct, MemUsed, MemTotal;
    public double Fps, FpsLow;
    public double DiskRead, DiskWrite;
    public double NetRx, NetTx;
    public double[] GpuLoad = Array.Empty<double>();
    public double[] GpuTemp = Array.Empty<double>();
    public double[] GpuPow = Array.Empty<double>();
    public double[] GpuFan = Array.Empty<double>();
}

/// <summary>性能记录：1 秒一条，最多 1 小时；结束后交给 ReportWriter 出报告。</summary>
public sealed class Recorder
{
    private readonly List<RecSample> _samples = new();
    private readonly List<double> _fps = new();
    private DateTime _startedAt;
    private int _gpuCount;
    private string _source = "";
    private string _cpuName = "";
    private string[] _gpuNames = Array.Empty<string>();
    private double _memTotal = 0;

    public bool Running { get; private set; }
    public int Seconds => _samples.Count;
    public IReadOnlyList<RecSample> Samples => _samples;
    public string Source => _source;
    public string CpuName => _cpuName;
    public string[] GpuNames => _gpuNames;
    public double MemTotal => _memTotal;
    public int GpuCount => _gpuCount;
    public DateTime StartedAt => _startedAt;

    public static readonly TimeSpan Limit = TimeSpan.FromHours(1);

    public void Start()
    {
        _samples.Clear();
        _fps.Clear();
        _startedAt = DateTime.Now;
        Running = true;
        _gpuCount = 0;
    }

    public bool Add(Sample s, double fps = 0, double fpsLow = 0,
                    double diskRead = 0, double diskWrite = 0,
                    double netRx = 0, double netTx = 0)
    {
        if (!Running) return false;
        _gpuCount = Math.Max(_gpuCount, s.GpuLoad.Length);
        _source = s.Source;
        if (!string.IsNullOrEmpty(s.CpuName)) _cpuName = s.CpuName;
        if (s.GpuNames.Length > 0) _gpuNames = s.GpuNames;
        if (s.MemTotalMb > 0) _memTotal = s.MemTotalMb;

        if (fps > 0) _fps.Add(fps);
        var low = fpsLow > 0 ? fpsLow : ComputeOnePercentLow();

        _samples.Add(new RecSample
        {
            T = _samples.Count,
            CpuLoad = Math.Max(0, s.CpuLoad),
            CpuTemp = Math.Max(0, s.CpuTemp),
            CpuPow = Math.Max(0, s.CpuPower),
            MemPct = Math.Max(0, s.MemPct),
            MemUsed = Math.Max(0, s.MemUsedMb),
            MemTotal = Math.Max(0, s.MemTotalMb),
            Fps = Math.Max(0, fps),
            FpsLow = Math.Max(0, low),
            DiskRead = Math.Max(0, diskRead),
            DiskWrite = Math.Max(0, diskWrite),
            NetRx = Math.Max(0, netRx),
            NetTx = Math.Max(0, netTx),
            GpuLoad = Pad(s.GpuLoad, _gpuCount),
            GpuTemp = Pad(s.GpuTemp, _gpuCount),
            GpuPow = Pad(s.GpuPower, _gpuCount),
            GpuFan = Pad(s.GpuFan, _gpuCount),
        });
        if ((DateTime.Now - _startedAt) > Limit) { Stop(); return true; }
        return false;
    }

    /// <summary>1% Low：把已记录的每秒帧率排序，取最差 1% 的那一档。</summary>
    private double ComputeOnePercentLow()
    {
        if (_fps.Count == 0) return 0;
        var sorted = _fps.OrderBy(v => v).ToList();
        var idx = Math.Clamp((int)Math.Floor(sorted.Count * 0.01), 0, sorted.Count - 1);
        return Math.Round(sorted[idx], 1);
    }

    public void Stop() => Running = false;

    private static double[] Pad(double[] src, int n)
    {
        var a = new double[n];
        for (int i = 0; i < n; i++) a[i] = i < src.Length ? Math.Max(0, src[i]) : 0;
        return a;
    }
}
