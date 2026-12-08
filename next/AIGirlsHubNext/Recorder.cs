using System;
using System.Collections.Generic;
using System.Linq;
using AIGirlsHubNext.Sensors;

namespace AIGirlsHubNext;

public sealed class RecSample
{
    public int T;
    public double CpuLoad, CpuTemp, CpuPow;
    public double MemPct, MemUsed;
    public double[] GpuLoad = Array.Empty<double>();
    public double[] GpuTemp = Array.Empty<double>();
    public double[] GpuPow = Array.Empty<double>();
}

/// <summary>性能记录：1 秒一条，最多 1 小时；结束后交给 ReportWriter 出报告。</summary>
public sealed class Recorder
{
    private readonly List<RecSample> _samples = new();
    private DateTime _startedAt;
    private int _gpuCount;
    private string _source = "";
    private string _cpuName = "";

    public bool Running { get; private set; }
    public int Seconds => _samples.Count;
    public IReadOnlyList<RecSample> Samples => _samples;
    public string Source => _source;
    public string CpuName => _cpuName;
    public int GpuCount => _gpuCount;
    public DateTime StartedAt => _startedAt;

    public static readonly TimeSpan Limit = TimeSpan.FromHours(1);

    public void Start()
    {
        _samples.Clear();
        _startedAt = DateTime.Now;
        Running = true;
        _gpuCount = 0;
    }

    public bool Add(Sample s)
    {
        if (!Running) return false;
        _gpuCount = Math.Max(_gpuCount, s.GpuLoad.Length);
        _source = s.Source;
        if (!string.IsNullOrEmpty(s.CpuName)) _cpuName = s.CpuName;
        _samples.Add(new RecSample
        {
            T = _samples.Count,
            CpuLoad = Math.Max(0, s.CpuLoad),
            CpuTemp = Math.Max(0, s.CpuTemp),
            CpuPow = Math.Max(0, s.CpuPower),
            MemPct = Math.Max(0, s.MemPct),
            MemUsed = Math.Max(0, s.MemUsedMb),
            GpuLoad = Pad(s.GpuLoad, _gpuCount),
            GpuTemp = Pad(s.GpuTemp, _gpuCount),
            GpuPow = Pad(s.GpuPower, _gpuCount),
        });
        if ((DateTime.Now - _startedAt) > Limit) { Stop(); return true; }
        return false;
    }

    public void Stop() => Running = false;

    private static double[] Pad(double[] src, int n)
    {
        var a = new double[n];
        for (int i = 0; i < n; i++) a[i] = i < src.Length ? Math.Max(0, src[i]) : 0;
        return a;
    }
}
