using System;
using System.Management;

namespace AIGirlsHubNext;

/// <summary>
/// 磁盘吞吐：绕开会卡死的 PerformanceCounter，改用 WMI 性能类
/// （Win32_PerfFormattedData_PerfDisk_PhysicalDisk，_Total）。
/// </summary>
public static class DiskSampler
{
    public static bool TryRead(out double readBytes, out double writeBytes)
    {
        readBytes = 0;
        writeBytes = 0;
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT DiskReadBytesPerSec, DiskWriteBytesPerSec FROM Win32_PerfFormattedData_PerfDisk_PhysicalDisk WHERE Name='_Total'");
            using var results = searcher.Get();
            foreach (ManagementObject mo in results)
            {
                readBytes = ToDouble(mo["DiskReadBytesPerSec"]);
                writeBytes = ToDouble(mo["DiskWriteBytesPerSec"]);
                return true;
            }
        }
        catch { }
        return false;
    }

    private static double ToDouble(object? v)
    {
        try { return v is null ? 0 : Convert.ToDouble(v); } catch { return 0; }
    }
}
