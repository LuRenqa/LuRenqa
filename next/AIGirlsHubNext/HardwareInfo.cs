using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Management;
using System.Text;

namespace AIGirlsHubNext;

/// <summary>专业模式硬件信息读取：WMI + 注册表 + LibreHardwareMonitor 传感器。</summary>
public static class HardwareInfo
{
    public sealed class DiskInfo
    {
        public int Index;
        public string Model = "";
        public string Interface = "";
        public string Firmware = "";
        public string Serial = "";
        public string MediaType = "";
        public string BusType = "";
        public string Health = "未知";
        public double SizeBytes;
        public double TempC = -1;
        public double PowerOnHours = -1;
        public double Wear = -1;
        public string DeviceId = "";
        public double ReadErrors = -1;
        public double WriteErrors = -1;
        public double SpindleRpm = -1;
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    /// <summary>瞬时读取内存状态（不依赖 LHM / 性能计数器）。</summary>
    public static (double UsedMb, double TotalMb, double Pct) MemoryStatus()
    {
        try
        {
            var m = new MEMORYSTATUSEX { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf<MEMORYSTATUSEX>() };
            if (GlobalMemoryStatusEx(ref m))
            {
                var total = m.ullTotalPhys / 1024.0 / 1024.0;
                var avail = m.ullAvailPhys / 1024.0 / 1024.0;
                return (Math.Round(total - avail, 0), Math.Round(total, 0), total > 0 ? Math.Round((total - avail) / total * 100, 1) : 0);
            }
        }
        catch { }
        return (-1, -1, -1);
    }

    public static string FmtBytes(double bytes)
    {
        if (bytes <= 0) return "—";
        var gb = bytes / 1024.0 / 1024.0 / 1024.0;
        return gb >= 1000 ? (gb / 1024).ToString("0.00") + " TB" : gb.ToString("0.0") + " GB";
    }

    public static List<Dictionary<string, object?>> Wmi(string query, string scope = "root\\cimv2")
    {
        var rows = new List<Dictionary<string, object?>>();
        try
        {
            using var searcher = new ManagementObjectSearcher(scope, query);
            foreach (var mo in searcher.Get())
            {
                var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in mo.Properties) row[p.Name] = p.Value;
                rows.Add(row);
                mo.Dispose();
            }
        }
        catch { }
        return rows;
    }

    public static string S(Dictionary<string, object?>? row, string key, string def = "—")
    {
        if (row is null) return def;
        if (!row.TryGetValue(key, out var v) || v is null) return def;
        var s = v.ToString();
        return string.IsNullOrWhiteSpace(s) ? def : s!.Trim();
    }

    public static string Registry(string subKey, string valueName)
    {
        try
        {
            using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(subKey);
            return k?.GetValue(valueName)?.ToString()?.Trim() ?? "—";
        }
        catch { return "—"; }
    }

    private static readonly object CacheLock = new();
    private static Dictionary<string, string>? _cpuCache, _boardCache, _displayCache;
    private static List<Dictionary<string, string>>? _gpuCache;
    private static (Dictionary<string, string> Info, List<Dictionary<string, string>> Modules)? _memCache;
    private static List<DiskInfo>? _diskCache;

    public static void InvalidateCache()
    {
        lock (CacheLock)
        {
            _cpuCache = null; _boardCache = null; _displayCache = null;
            _gpuCache = null; _memCache = null; _diskCache = null;
        }
    }

    /// <summary>后台预热全部静态信息，避免专业模式打开/切页时卡顿。</summary>
    public static void Warmup()
    {
        try { CpuStatic(); } catch { }
        try { Gpus(); } catch { }
        try { MainboardStatic(); } catch { }
        try { MemoryStatic(); } catch { }
        try { DisplayStatic(); } catch { }
        try { Disks(); } catch { }
    }

    private static Dictionary<string, string> CopyDict(Dictionary<string, string> d) => new(d, StringComparer.Ordinal);

    private static Dictionary<string, string> CopyDict(Dictionary<string, string> d, bool _) => new(d);

    // ── CPU ─────────────────────────────────────────────

    public static Dictionary<string, string> CpuStatic()
    {
        lock (CacheLock)
        {
            if (_cpuCache is not null) return CopyDict(_cpuCache);
        }
        var d = BuildCpuStatic();
        lock (CacheLock) _cpuCache = d;
        return CopyDict(d);
    }

    private static Dictionary<string, string> BuildCpuStatic()
    {
        var r = new Dictionary<string, string>();
        var cpu = Wmi("SELECT * FROM Win32_Processor").FirstOrDefault();
        r["名称"] = S(cpu, "Name", "—");
        var regName = Registry("HARDWARE\\DESCRIPTION\\System\\CentralProcessor\\0", "ProcessorNameString");
        if (regName != "—") r["完整名称"] = regName;
        r["厂商"] = S(cpu, "Manufacturer", "—");
        r["架构"] = S(cpu, "Architecture") switch { "0" => "x86", "5" => "ARM", "9" => "x64", "12" => "ARM64", _ => "x64" };
        r["插槽"] = S(cpu, "SocketDesignation", "—");
        r["核心数"] = S(cpu, "NumberOfCores", "—");
        r["线程数"] = S(cpu, "NumberOfLogicalProcessors", "—");
        r["最大频率"] = S(cpu, "MaxClockSpeed") is var mc and not "—" ? mc + " MHz" : "—";
        r["额定频率"] = Registry("HARDWARE\\DESCRIPTION\\System\\CentralProcessor\\0", "~MHz") is var mhz and not "—" ? mhz + " MHz" : "—";
        r["二级缓存"] = S(cpu, "L2CacheSize") is var l2 and not "—" ? l2 + " KB" : "—";
        r["三级缓存"] = S(cpu, "L3CacheSize") is var l3 and not "—" ? l3 + " KB" : "—";
        r["家族 / 型号"] = S(cpu, "Family") + " / " + S(cpu, "Stepping");
        r["修订"] = S(cpu, "Revision");
        r["处理器 ID"] = S(cpu, "ProcessorId");
        r["标识"] = Registry("HARDWARE\\DESCRIPTION\\System\\CentralProcessor\\0", "Identifier");
        r["指令集"] = InstructionSets();
        return r;
    }

    private static string InstructionSets()
    {
        var list = new List<string>();
        try
        {
            if (System.Runtime.Intrinsics.X86.Sse42.IsSupported) list.Add("SSE4.2");
            if (System.Runtime.Intrinsics.X86.Avx.IsSupported) list.Add("AVX");
            if (System.Runtime.Intrinsics.X86.Avx2.IsSupported) list.Add("AVX2");
            if (System.Runtime.Intrinsics.X86.Aes.IsSupported) list.Add("AES");
            if (System.Runtime.Intrinsics.X86.Fma.IsSupported) list.Add("FMA3");
            if (System.Runtime.Intrinsics.X86.Bmi2.IsSupported) list.Add("BMI2");
            if (System.Runtime.Intrinsics.X86.Popcnt.IsSupported) list.Add("POPCNT");
        }
        catch { }
        return list.Count > 0 ? string.Join(" / ", list) : System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString();
    }

    // ── 主板 / 内存 ──────────────────────────────────────
    public static Dictionary<string, string> MainboardStatic()
    {
        lock (CacheLock)
        {
            if (_boardCache is not null) return CopyDict(_boardCache);
        }
        var d = BuildMainboardStatic();
        lock (CacheLock) _boardCache = d;
        return CopyDict(d);
    }

    private static Dictionary<string, string> BuildMainboardStatic()
    {
        var r = new Dictionary<string, string>();
        var board = Wmi("SELECT * FROM Win32_BaseBoard").FirstOrDefault();
        var bios = Wmi("SELECT * FROM Win32_BIOS").FirstOrDefault();
        var sys = Wmi("SELECT * FROM Win32_ComputerSystem").FirstOrDefault();
        r["主板厂商"] = S(board, "Manufacturer");
        r["主板型号"] = S(board, "Product");
        r["主板版本"] = S(board, "Version");
        r["BIOS 厂商"] = S(bios, "Manufacturer");
        r["BIOS 版本"] = S(bios, "SMBIOSBIOSVersion");
        var date = S(bios, "ReleaseDate");
        if (date.Length >= 8) date = date[..8];
        r["BIOS 日期"] = date;
        r["系统厂商"] = S(sys, "Manufacturer");
        r["系统型号"] = S(sys, "Model");
        return r;
    }

    public static (Dictionary<string, string> Info, List<Dictionary<string, string>> Modules) MemoryStatic()
    {
        lock (CacheLock)
        {
            if (_memCache is not null)
                return (CopyDict(_memCache.Value.Info), _memCache.Value.Modules.Select(m => CopyDict(m)).ToList());
        }
        var r = BuildMemoryStatic();
        lock (CacheLock) _memCache = r;
        return (CopyDict(r.Info), r.Modules.Select(m => CopyDict(m)).ToList());
    }

    private static (Dictionary<string, string> Info, List<Dictionary<string, string>> Modules) BuildMemoryStatic()
    {
        var r = new Dictionary<string, string>();
        var mods = new List<Dictionary<string, string>>();
        var mems = Wmi("SELECT * FROM Win32_PhysicalMemory");
        double total = 0;
        foreach (var m in mems)
        {
            double cap = 0;
            try { cap = Convert.ToDouble(m["Capacity"] ?? 0); } catch { }
            total += cap;
            var mod = new Dictionary<string, string>
            {
                ["插槽"] = S(m, "DeviceLocator", S(m, "BankLabel")),
                ["容量"] = FmtBytes(cap),
                ["频率"] = S(m, "ConfiguredClockSpeed", S(m, "Speed")) + " MT/s",
                ["厂商"] = S(m, "Manufacturer") is var mf && (mf == "Undefined" || mf == "—") ? "未识别" : mf,
                ["颗粒"] = S(m, "PartNumber"),
                ["序列号"] = S(m, "SerialNumber"),
                ["类型"] = MemoryTypeName(S(m, "SMBIOSMemoryType", S(m, "MemoryType"))),
            };
            mods.Add(mod);
        }
        var cs = Wmi("SELECT TotalPhysicalMemory FROM Win32_ComputerSystem").FirstOrDefault();
        if (total <= 0)
        {
            try { total = Convert.ToDouble(cs?["TotalPhysicalMemory"] ?? 0); } catch { }
        }
        r["内存总量"] = FmtBytes(total);
        r["内存条数"] = mems.Count.ToString();
        r["当前频率"] = mods.Count > 0 ? mods[0]["频率"] : "—";
        r["内存类型"] = mods.Count > 0 ? mods[0]["类型"] : "—";
        return (r, mods);
    }

    private static string MemoryTypeName(string code) => code switch
    {
        "20" => "DDR",
        "21" => "DDR2",
        "24" => "DDR3",
        "26" => "DDR4",
        "34" => "DDR5",
        "35" => "LPDDR4",
        "36" => "LPDDR5",
        "—" => "—",
        _ => code,
    };

    // ── GPU ─────────────────────────────────────────────
    public static List<Dictionary<string, string>> Gpus()
    {
        lock (CacheLock)
        {
            if (_gpuCache is not null) return _gpuCache.Select(CopyDict).ToList();
        }
        var list = BuildGpus();
        lock (CacheLock) _gpuCache = list;
        return list.Select(CopyDict).ToList();
    }

    private static List<Dictionary<string, string>> BuildGpus()
    {
        var list = new List<Dictionary<string, string>>();
        var smi = NvidiaSmi();
        foreach (var g in Wmi("SELECT * FROM Win32_VideoController"))
        {
            var name = S(g, "Name");
            var r = new Dictionary<string, string>
            {
                ["名称"] = name,
                ["显存"] = FmtBytes(VramBytes(name, SafeDouble(g["AdapterRAM"]))),
                ["驱动版本"] = S(g, "DriverVersion"),
                ["驱动日期"] = S(g, "DriverDate"),
                ["厂商"] = S(g, "AdapterCompatibility"),
                ["设备 ID"] = S(g, "PNPDeviceID"),
            };
            if (smi is not null && name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase))
            {
                r["VBIOS"] = smi["vbios"];
                r["总线接口"] = smi["bus"];
                r["显存总量"] = smi["mem"];
            }
            list.Add(r);
        }
        return list;
    }

    /// <summary>显存大小：优先显示适配器注册表的 QWORD 值（WMI AdapterRAM 对 &gt;4GB 会溢出）。</summary>
    private static double VramBytes(string name, double fallback)
    {
        try
        {
            using var baseKey = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (baseKey is not null)
            {
                double best = 0;
                foreach (var sub in baseKey.GetSubKeyNames())
                {
                    try
                    {
                        using var k = baseKey.OpenSubKey(sub);
                        if (k is null) continue;
                        var desc = k.GetValue("DriverDesc") as string ?? "";
                        if (desc.Length == 0 || !(desc.Equals(name, StringComparison.OrdinalIgnoreCase) || desc.Contains(name, StringComparison.OrdinalIgnoreCase) || name.Contains(desc, StringComparison.OrdinalIgnoreCase))) continue;
                        var qw = k.GetValue("HardwareInformation.qwMemorySize");
                        if (qw is null) continue;
                        var v = Convert.ToDouble(qw);
                        if (v > best) best = v;
                    }
                    catch { }
                }
                if (best > fallback) return best;
            }
        }
        catch { }
        return fallback;
    }

    private static double SafeDouble(object? v)
    {
        try { return Convert.ToDouble(v ?? 0); } catch { return 0; }
    }

    private static Dictionary<string, string>? NvidiaSmi()
    {
        try
        {
            var psi = new ProcessStartInfo("nvidia-smi",
                "--query-gpu=name,vbios_version,memory.total,pci.bus_id --format=csv,noheader,nounits")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using var p = Process.Start(psi);
            if (p is null) return null;
            var text = p.StandardOutput.ReadToEnd();
            if (!p.WaitForExit(2500)) { try { p.Kill(true); } catch { } }
            var line = text.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            if (string.IsNullOrWhiteSpace(line)) return null;
            var parts = line.Split(',').Select(x => x.Trim()).ToArray();
            if (parts.Length < 4) return null;
            return new Dictionary<string, string>
            {
                ["name"] = parts[0],
                ["vbios"] = parts[1],
                ["mem"] = parts[2] + " MB",
                ["bus"] = parts[3],
            };
        }
        catch { return null; }
    }

    // ── 显示器 ───────────────────────────────────────────
    public static Dictionary<string, string> DisplayStatic()
    {
        lock (CacheLock)
        {
            if (_displayCache is not null) return CopyDict(_displayCache);
        }
        var d = BuildDisplayStatic();
        lock (CacheLock) _displayCache = d;
        return CopyDict(d);
    }

    private static Dictionary<string, string> BuildDisplayStatic()
    {
        var r = new Dictionary<string, string>();
        try
        {
            var vcs = Wmi("SELECT * FROM Win32_VideoController");
            var vc = vcs.FirstOrDefault(x => S(x, "CurrentHorizontalResolution") != "—") ?? vcs.FirstOrDefault();
            if (vc is not null && S(vc, "CurrentHorizontalResolution") != "—")
            {
                r["分辨率（WMI）"] = S(vc, "CurrentHorizontalResolution") + " × " + S(vc, "CurrentVerticalResolution");
                r["刷新率（WMI）"] = S(vc, "CurrentRefreshRate") + " Hz";
                r["色彩模式"] = S(vc, "VideoModeDescription");
            }
            var dm = Wmi("SELECT * FROM Win32_DesktopMonitor").FirstOrDefault();
            if (dm is not null)
            {
                r["显示器名称"] = S(dm, "Name");
                r["显示器设备 ID"] = S(dm, "PNPDeviceID");
            }
            r["显卡"] = S(vc, "Name");
            r["显卡驱动"] = S(vc, "DriverVersion");
        }
        catch { }
        return r;
    }

    // ── 磁盘 ─────────────────────────────────────────────
    public static List<DiskInfo> Disks()
    {
        lock (CacheLock)
        {
            if (_diskCache is not null) return _diskCache.ToList();
        }
        var list = BuildDisks();
        lock (CacheLock) _diskCache = list;
        return list.ToList();
    }

    private static List<DiskInfo> BuildDisks()
    {
        var list = new List<DiskInfo>();
        var drives = Wmi("SELECT * FROM Win32_DiskDrive");
        var physical = Wmi("SELECT * FROM MSFT_PhysicalDisk", "root\\Microsoft\\Windows\\Storage");
        var reliability = Wmi("SELECT * FROM MSFT_StorageReliabilityCounter", "root\\Microsoft\\Windows\\Storage");

        var physById = new Dictionary<string, Dictionary<string, object?>>();
        foreach (var ph in physical)
        {
            var id = S(ph, "DeviceId", "");
            if (!string.IsNullOrEmpty(id)) physById[id] = ph;
        }

        for (int i = 0; i < drives.Count; i++)
        {
            var d = drives[i];
            var dk = new DiskInfo
            {
                Index = i,
                Model = S(d, "Model"),
                Interface = S(d, "InterfaceType"),
                Firmware = S(d, "FirmwareRevision"),
                Serial = S(d, "SerialNumber").Trim(),
                MediaType = S(d, "MediaType"),
                SizeBytes = SafeDouble(d["Size"]),
                DeviceId = S(d, "DeviceID", ""),
            };
            var idxStr = S(d, "Index", i.ToString());
            if (physById.TryGetValue(idxStr, out var ph))
            {
                var bus = S(ph, "BusType", "");
                dk.BusType = bus switch
                {
                    "7" => "USB", "11" => "SATA", "17" => "NVMe", "10" => "SAS", "8" => "RAID", "19" => "UFS", _ => bus,
                };
                var h = S(ph, "HealthStatus", "");
                dk.Health = h switch { "0" => "健康", "1" => "警告", "2" => "不健康", _ => "未知" };
                var mt = S(ph, "MediaType", "");
                dk.MediaType = mt switch { "3" => "HDD", "4" => "SSD", "5" => "SCM", _ => dk.MediaType };
                var rpm = S(ph, "SpindleSpeed", "");
                if (double.TryParse(rpm, out var rpmV) && rpmV > 0) dk.SpindleRpm = rpmV;
                if (dk.Serial == "—" || string.IsNullOrEmpty(dk.Serial)) dk.Serial = S(ph, "SerialNumber");
                if (dk.Firmware == "—") dk.Firmware = S(ph, "FirmwareVersion");
                if (string.IsNullOrEmpty(dk.BusType)) dk.BusType = dk.Interface;
            }
            if (string.IsNullOrEmpty(dk.BusType)) dk.BusType = dk.Interface;

            foreach (var rc in reliability)
            {
                if (S(rc, "DeviceId", "") != idxStr) continue;
                var t = SafeDouble(rc["Temperature"]);
                if (t > 0) dk.TempC = t;
                var pwr = SafeDouble(rc["PowerOnHours"]);
                if (pwr > 0) dk.PowerOnHours = pwr;
                var w = SafeDouble(rc["Wear"]);
                if (w >= 0) dk.Wear = w;
                var re = SafeDouble(rc["ReadErrorsTotal"]);
                if (re >= 0) dk.ReadErrors = re;
                var we = SafeDouble(rc["WriteErrorsTotal"]);
                if (we >= 0) dk.WriteErrors = we;
                if (t > 0 && dk.Health == "未知") dk.Health = "健康";
            }
            list.Add(dk);
        }
        return list;
    }
}
