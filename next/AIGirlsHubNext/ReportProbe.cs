using System;
using System.Linq;
using AIGirlsHubNext.Sensors;

namespace AIGirlsHubNext;

/// <summary>`--report-test`：用合成数据验证 HTML 报告生成（不依赖 UI/传感器）。</summary>
public static class ReportProbe
{
    public static int Run()
    {
        var rec = new Recorder();
        rec.Start();
        var rnd = new Random(7);
        for (int i = 0; i < 40; i++)
        {
            var fs2 = 60 - rnd.NextDouble() * 5;
            var sample = new Sample
            {
                CpuLoad = 10 + rnd.NextDouble() * 40,
                CpuTemp = 45 + rnd.NextDouble() * 15,
                CpuPower = 40 + rnd.NextDouble() * 30,
                MemPct = 38 + rnd.NextDouble() * 3,
                MemUsedMb = 13000,
                MemTotalMb = 32659,
                GpuLoad = new[] { 20 + rnd.NextDouble() * 50, 5 + rnd.NextDouble() * 20 },
                GpuTemp = new[] { 52.0, 48.0 },
                GpuPower = new[] { 30.0, 20.0 },
                GpuFan = new[] { 0.0, 0.0 },
                GpuNames = new[] { "AMD Radeon RX 5700 XT", "AMD Radeon RX 580 2048SP" },
                Source = "synthetic",
                CpuName = "AMD Ryzen 7 5700X",
            };
            rec.Add(sample, fs2, 45 + rnd.NextDouble() * 8,
                rnd.NextDouble() * 80 * 1024 * 1024, rnd.NextDouble() * 40 * 1024 * 1024,
                rnd.NextDouble() * 5 * 1024 * 1024, rnd.NextDouble() * 1024 * 1024);
        }
        rec.Stop();
        var path = ReportWriter.Write(rec);
        Console.WriteLine("report: " + path);
        return 0;
    }
}
