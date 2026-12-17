using System;
using System.Collections.Generic;
using System.Linq;

namespace AIGirlsHubNext;

public sealed class ProSeriesMeta
{
    public string Label = "";
    public string Category = "";
    public string Group = "";
}

/// <summary>专业模式记录开始时冻结的静态信息。</summary>
public sealed class ProRecordContext
{
    public DateTime StartedAt;
    public Dictionary<string, string> Cpu = new();
    public List<Dictionary<string, string>> Gpus = new();
    public Dictionary<string, string> Board = new();
    public Dictionary<string, string> MemoryInfo = new();
    public List<Dictionary<string, string>> MemoryModules = new();
    public List<HardwareInfo.DiskInfo> Disks = new();
    public Dictionary<string, string> Display = new();
    public string SensorSource = "";
}

/// <summary>专业模式记录器：每秒记录所有模块的全部曲线，最多 2 小时。</summary>
public sealed class ProRecorder
{
    public static readonly TimeSpan Limit = TimeSpan.FromHours(2);

    public bool Running { get; private set; }
    public DateTime StartedAt { get; private set; }
    public int Ticks { get; private set; }
    public ProRecordContext Context { get; private set; } = new();
    public Dictionary<string, ProSeriesMeta> Meta { get; } = new();
    public Dictionary<string, List<double>> Series { get; } = new();
    public string? LastReportPath { get; private set; }

    public void Start(ProRecordContext ctx)
    {
        Context = ctx;
        StartedAt = DateTime.Now;
        Ticks = 0;
        Meta.Clear();
        Series.Clear();
        LastReportPath = null;
        Running = true;
    }

    public void AddFrame(Dictionary<string, double> values, Dictionary<string, ProSeriesMeta> meta)
    {
        if (!Running) return;
        foreach (var kv in meta)
            if (!Meta.ContainsKey(kv.Key)) Meta[kv.Key] = kv.Value;

        foreach (var key in meta.Keys.Concat(values.Keys).Distinct())
        {
            if (!Series.ContainsKey(key))
            {
                var list = new List<double>(Ticks);
                for (int i = 0; i < Ticks; i++) list.Add(double.NaN);
                Series[key] = list;
            }
        }
        foreach (var kv in Series)
        {
            if (values.TryGetValue(kv.Key, out var v) && !double.IsNaN(v) && !double.IsInfinity(v)) kv.Value.Add(v);
            else kv.Value.Add(double.NaN);
        }
        Ticks++;
    }

    public void Stop() => Running = false;

    public string StopAndSave()
    {
        Stop();
        foreach (var kv in Meta)
            if (kv.Value.Label.Length == 0) kv.Value.Label = kv.Key;
        LastReportPath = ProReportWriter.Write(this);
        return LastReportPath;
    }
}
