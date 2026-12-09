using System;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using AIGirlsHubNext.Sensors;

namespace AIGirlsHubNext;

/// <summary>`--sensors`：验证传感器链路；`--sensors-json`：单次采样；`--sensor-stream`：每秒一行 JSON。</summary>
public static class SensorProbe
{
    public static int Run()
    {
        Console.WriteLine("F0 sensor probe");
        Console.WriteLine("asset root: " + (PetAssets.Root ?? "(none)"));
        using var svc = new SensorService();
        var ok = svc.TryLoadLhm();
        Console.WriteLine("LHM load: " + ok + "  mode=" + svc.Mode);
        if (!ok) Console.WriteLine("  → 将退回 CIM/PerformanceCounter");

        if (Environment.GetEnvironmentVariable("F0_SENSOR_DUMP") == "1")
        {
            var dump = typeof(SensorService).GetMethod("DumpSensors", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            dump?.Invoke(svc, null);
        }

        for (int i = 0; i < 3; i++)
        {
            var s = svc.Sample();
            Console.WriteLine($"[{i}] source={s.Source} cpu={s.CpuName} load={s.CpuLoad}% temp={s.CpuTemp}°C pow={s.CpuPower}W");
            Console.WriteLine($"     gpu={s.GpuName} loads=[{string.Join(",", s.GpuLoad)}] temps=[{string.Join(",", s.GpuTemp)}] powers=[{string.Join(",", s.GpuPower)}] fans=[{string.Join(",", s.GpuFan)}]");
            Console.WriteLine($"     mem used={s.MemUsedMb}MB / {s.MemTotalMb}MB ({s.MemPct}%)");
            Thread.Sleep(1000);
        }
        return 0;
    }

    public static int RunJson()
    {
        try
        {
            using var svc = new SensorService();
            svc.TryLoadLhm();
            var line = Json(svc.Sample());
            var bytes = Encoding.UTF8.GetBytes(line + "\n");
            using var stdout = Console.OpenStandardOutput();
            stdout.Write(bytes, 0, bytes.Length);
            stdout.Flush();
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine("{\"src\":\"error\",\"err\":\"" + Esc(ex.Message) + "\"}");
            return 1;
        }
    }

    /// <summary>常驻采样：每 1 秒输出一行 JSON，供监控窗流式读取。</summary>
    public static int RunStream()
    {
        using var svc = new SensorService();
        svc.TryLoadLhm();
        using var stdout = Console.OpenStandardOutput();
        while (true)
        {
            try
            {
                var bytes = Encoding.UTF8.GetBytes(Json(svc.Sample()) + "\n");
                stdout.Write(bytes, 0, bytes.Length);
                stdout.Flush();
            }
            catch { }
            Thread.Sleep(1000);
        }
    }

    private static string Json(Sample s)
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append("{\"src\":\"").Append(Esc(s.Source)).Append("\",");
        sb.Append("\"cpu\":").Append(s.CpuLoad.ToString("0.##", ci)).Append(',');
        sb.Append("\"ct\":").Append(s.CpuTemp.ToString("0.##", ci)).Append(',');
        sb.Append("\"cp\":").Append(s.CpuPower.ToString("0.##", ci)).Append(',');
        sb.Append("\"mu\":").Append(s.MemUsedMb.ToString("0", ci)).Append(',');
        sb.Append("\"mt\":").Append(s.MemTotalMb.ToString("0", ci)).Append(',');
        sb.Append("\"mp\":").Append(s.MemPct.ToString("0.##", ci)).Append(',');
        sb.Append("\"cn\":\"").Append(Esc(s.CpuName)).Append("\",");
        sb.Append("\"gn\":[").Append(string.Join(",", s.GpuNames.Select(n => "\"" + Esc(n) + "\""))).Append("],");
        sb.Append("\"gl\":[").Append(string.Join(",", s.GpuLoad.Select(v => v.ToString("0.##", ci)))).Append("],");
        sb.Append("\"gt\":[").Append(string.Join(",", s.GpuTemp.Select(v => v.ToString("0.##", ci)))).Append("],");
        sb.Append("\"gp\":[").Append(string.Join(",", s.GpuPower.Select(v => v.ToString("0.##", ci)))).Append("],");
        sb.Append("\"gf\":[").Append(string.Join(",", s.GpuFan.Select(v => v.ToString("0.##", ci)))).Append("]}");
        return sb.ToString();
    }

    private static string Esc(string s) => (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
}
