using System;
using System.Linq;
using System.Threading;
using AIGirlsHubNext.Sensors;

namespace AIGirlsHubNext;

/// <summary>`--sensors`：不开 UI，验证传感器链路是否可用。</summary>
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
}
