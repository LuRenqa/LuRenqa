using System;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using AIGirlsHubNext.Sensors;

namespace AIGirlsHubNext;

/// <summary>
/// 把传感器采样放到独立进程（--sensors-json），
/// 避免 LibreHardwareMonitor 扫描硬件时占满一个核心、拖慢 UI。
/// </summary>
public static class ExternalSampler
{
    private static readonly Regex Num = new(@"[-+]?\d+(\.\d+)?", RegexOptions.Compiled);

    public static Sample? Sample()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return null;
            using var p = new Process
            {
                StartInfo = new ProcessStartInfo(exe)
                {
                    Arguments = "--sensors-json",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                },
            };
            p.Start();
            var text = p.StandardOutput.ReadToEnd();
            if (!p.WaitForExit(12000))
            {
                try { p.Kill(true); } catch { }
                return null;
            }
            var line = FirstJsonLine(text);
            if (line is null) return null;
            return Parse(line);
        }
        catch { return null; }
    }

    private static string? FirstJsonLine(string s)
    {
        foreach (var l in s.Split('\n'))
        {
            var t = l.Trim();
            if (t.StartsWith("{\"src\"")) return t;
        }
        return null;
    }

    private static double D(string json, string key, double def = -1)
    {
        var m = Regex.Match(json, "\"" + Regex.Escape(key) + "\":(-?[0-9.]+)");
        return m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : def;
    }

    private static double[] Arr(string json, string key)
    {
        var m = Regex.Match(json, "\"" + Regex.Escape(key) + "\":\\[([^\\]]*)\\]");
        if (!m.Success) return Array.Empty<double>();
        var parts = m.Groups[1].Value.Split(',', StringSplitOptions.RemoveEmptyEntries);
        var res = new double[parts.Length];
        for (int i = 0; i < parts.Length; i++)
            double.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out res[i]);
        return res;
    }

    private static string[] Names(string json)
    {
        var m = Regex.Match(json, "\"gn\":\\[([^\\]]*)\\]");
        if (!m.Success) return Array.Empty<string>();
        var parts = m.Groups[1].Value.Split(",\"", StringSplitOptions.RemoveEmptyEntries);
        var res = new string[parts.Length];
        for (int i = 0; i < parts.Length; i++)
            res[i] = parts[i].Trim('"', ' ', ',');
        return res;
    }

    private static Sample Parse(string json)
    {
        var s = new Sample
        {
            Source = Regex.Match(json, "\"src\":\"([^\"]*)\"").Groups[1].Value,
            CpuLoad = D(json, "cpu"),
            CpuTemp = D(json, "ct"),
            CpuPower = D(json, "cp"),
            MemUsedMb = D(json, "mu"),
            MemTotalMb = D(json, "mt"),
            MemPct = D(json, "mp"),
            CpuName = Regex.Match(json, "\"cn\":\"([^\"]*)\"").Groups[1].Value,
            GpuLoad = Arr(json, "gl"),
            GpuTemp = Arr(json, "gt"),
            GpuPower = Arr(json, "gp"),
            GpuFan = Arr(json, "gf"),
            GpuNames = Names(json),
        };
        return s;
    }
}
