using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;

namespace AIGirlsHubNext.Sensors;

public sealed class Sample
{
    public double CpuLoad = -1, CpuTemp = -1, CpuPower = -1;
    public double[] GpuLoad = Array.Empty<double>();
    public double[] GpuTemp = Array.Empty<double>();
    public double[] GpuPower = Array.Empty<double>();
    public double[] GpuFan = Array.Empty<double>();
    public double MemUsedMb = -1, MemTotalMb = -1, MemPct = -1;
    public string CpuName = "", GpuName = "";
    public string[] GpuNames = Array.Empty<string>();
    public string Source = "none";
    public string Error = "";
}

/// <summary>
/// 传感器采样：优先用安装目录里的 LibreHardwareMonitorLib（反射加载，不硬依赖），
/// 失败则退回 CIM/性能计数器。
/// </summary>
public sealed class SensorService : IDisposable
{
    private readonly object _gate = new();
    private bool _storageOn;
    private object? _computer;
    private Type? _type;
    private string _mode = "none";
    private readonly List<object> _hardware = new();

    public string Mode => _mode;

    public bool TryLoadLhm() { lock (_gate) return TryLoadLhmCore(); }

    private bool TryLoadLhmCore()
    {
        // 先试 NuGet 包（0.9.6，自带 net8 目标，支持新硬件），再退回素材目录里的旧版
        if (TryInit(LoadPackaged())) return true;
        if (TryInit(LoadFromAssets())) return true;
        if (string.IsNullOrEmpty(_mode) || _mode == "none")
            _mode = "lhm-failed: not-found";
        return false;
    }

    private static System.Reflection.Assembly? LoadPackaged()
    {
        try { return System.Reflection.Assembly.Load("LibreHardwareMonitorLib"); }
        catch { return null; }
    }

    private System.Reflection.Assembly? LoadFromAssets()
    {
        try
        {
            var root = PetAssets.Root;
            if (root is null) return null;
            var dll = Path.Combine(root, "lhm", "LibreHardwareMonitorLib.dll");
            if (!File.Exists(dll)) return null;
            var dir = Path.GetDirectoryName(dll)!;
            var alc = new AssemblyLoadContext("lhm", isCollectible: false);
            alc.Resolving += (ctx, name) =>
            {
                var p2 = Path.Combine(dir, name.Name + ".dll");
                return File.Exists(p2) ? ctx.LoadFromAssemblyPath(p2) : null;
            };
            return alc.LoadFromAssemblyPath(dll);
        }
        catch (Exception ex)
        {
            _mode = "lhm-failed: " + ex.GetType().Name + " " + ex.Message;
            return null;
        }
    }

    private bool TryInit(System.Reflection.Assembly? asm)
    {
        if (asm is null) return false;
        try
        {
            _type = asm.GetType("LibreHardwareMonitor.Hardware.Computer")
                    ?? asm.GetTypes().FirstOrDefault(t => t.Name == "Computer");
            if (_type is null) return false;
            _computer = Activator.CreateInstance(_type);
            if (_computer is null) return false;
            foreach (var prop in new[] { "IsCpuEnabled", "IsGpuEnabled", "IsMemoryEnabled", "IsMotherboardEnabled", "IsStorageEnabled" })
                _type.GetProperty(prop)?.SetValue(_computer, true);
            _type.GetMethod("Open")?.Invoke(_computer, null);
            _mode = "lhm";
            return true;
        }
        catch (Exception ex)
        {
            var inner = ex.InnerException?.InnerException ?? ex.InnerException ?? ex;
            _mode = "lhm-failed: " + inner.GetType().Name + " " + inner.Message;
            try { _computer = null; } catch { }
            return false;
        }
    }

    public Sample Sample() { lock (_gate) return SampleCore(); }

    private Sample SampleCore()
    {
        if (_computer is not null && _type is not null)
        {
            try { return SampleLhm(); }
            catch (Exception ex) { _mode = "lhm-sample-failed: " + ex.Message; }
        }
        return SampleCim();
    }

    private Sample SampleLhm()
    {
        var s = new Sample { Source = "lhm" };
        var hwProp = _type!.GetProperty("Hardware");
        var hwList = hwProp?.GetValue(_computer) as System.Collections.IEnumerable;
        if (hwList is null) throw new InvalidOperationException("no Hardware property");

        var gLoads = new List<double>();
        var gTemps = new List<double>();
        var gPowers = new List<double>();
        var gFans = new List<double>();
        var gNames = new List<string>();

        foreach (var hw in hwList)
        {
            if (hw is null) continue;
            var hwType = hw.GetType();
            var name = hwType.GetProperty("Name")?.GetValue(hw) as string ?? "";
            var typeName = hwType.GetProperty("HardwareType")?.GetValue(hw)?.ToString() ?? "";
            try { hwType.GetMethod("Update")?.Invoke(hw, null); } catch { }

            var sensors = hwType.GetProperty("Sensors")?.GetValue(hw) as System.Collections.IEnumerable;
            if (sensors is null) continue;

            var isCpu = typeName.Contains("Cpu", StringComparison.OrdinalIgnoreCase);
            var isGpu = typeName.Contains("Gpu", StringComparison.OrdinalIgnoreCase);
            double localLoad = -1, localTemp = -1, localPower = -1, localFan = -1;
            foreach (var sn in sensors)
            {
                if (sn is null) continue;
                var st = sn.GetType();
                var stName = st.GetProperty("SensorType")?.GetValue(sn)?.ToString() ?? "";
                var sName = st.GetProperty("Name")?.GetValue(sn) as string ?? "";
                var valObj = st.GetProperty("Value")?.GetValue(sn);
                if (valObj is null) continue;
                var val = Convert.ToDouble(valObj);
                if (double.IsNaN(val)) continue;

                switch (stName)
                {
                    case "Load":
                        if (sName.Contains("CPU Total", StringComparison.OrdinalIgnoreCase) || sName.Contains("CPU Package")) localLoad = Math.Max(localLoad, val);
                        else if (sName.Contains("GPU Core", StringComparison.OrdinalIgnoreCase)) localLoad = Math.Max(localLoad, val);
                        break;
                    case "Temperature":
                        if (isCpu) { if (val > 0 && val < 125) localTemp = Math.Max(localTemp, val); }
                        else if (sName.Contains("CPU Package") || sName.Contains("Core (Tctl")) localTemp = Math.Max(localTemp, val);
                        else if (sName.Contains("GPU Core", StringComparison.OrdinalIgnoreCase) || sName.Contains("GPU Hot Spot", StringComparison.OrdinalIgnoreCase)) localTemp = Math.Max(localTemp, val);
                        break;
                    case "Power":
                        if (isCpu)
                        {
                            if (sName.Contains("Package", StringComparison.OrdinalIgnoreCase) || sName.Contains("PPT", StringComparison.OrdinalIgnoreCase)
                                || sName.Contains("SoC", StringComparison.OrdinalIgnoreCase) || sName.Contains("Cores", StringComparison.OrdinalIgnoreCase)
                                || sName.Contains("CPU", StringComparison.OrdinalIgnoreCase))
                                localPower = Math.Max(localPower, val);
                        }
                        else if (sName.Contains("Package", StringComparison.OrdinalIgnoreCase) || sName.Contains("CPU", StringComparison.OrdinalIgnoreCase)) localPower = Math.Max(localPower, val);
                        else if (sName.Contains("GPU", StringComparison.OrdinalIgnoreCase)) localPower = Math.Max(localPower, val);
                        break;
                    case "Fan":
                        localFan = Math.Max(localFan, val);
                        break;
                }
            }

            if (isCpu && (localTemp <= 0 || localPower <= 0))
            {
                // LHM 常把每核心温度/功耗挂在 SubHardware 下，顶层可能只有占用率
                try
                {
                    var subs = hwType.GetProperty("SubHardware")?.GetValue(hw) as System.Collections.IEnumerable;
                    if (subs is not null)
                    {
                        foreach (var sub in subs)
                        {
                            if (sub is null) continue;
                            var st2 = sub.GetType();
                            try { st2.GetMethod("Update")?.Invoke(sub, null); } catch { }
                            var sens2 = st2.GetProperty("Sensors")?.GetValue(sub) as System.Collections.IEnumerable;
                            if (sens2 is null) continue;
                            foreach (var sn2 in sens2)
                            {
                                if (sn2 is null) continue;
                                var t2 = sn2.GetType();
                                var ty2 = t2.GetProperty("SensorType")?.GetValue(sn2)?.ToString() ?? "";
                                var nm2 = t2.GetProperty("Name")?.GetValue(sn2) as string ?? "";
                                var vo2 = t2.GetProperty("Value")?.GetValue(sn2);
                                if (vo2 is null) continue;
                                var v2 = Convert.ToDouble(vo2);
                                if (double.IsNaN(v2)) continue;
                                if (ty2 == "Temperature" && v2 > 0 && v2 < 125) localTemp = Math.Max(localTemp, v2);
                                else if (ty2 == "Power" && v2 > 0 && (nm2.Contains("Package") || nm2.Contains("PPT") || nm2.Contains("Cores"))) localPower = Math.Max(localPower, v2);
                            }
                        }
                    }
                }
                catch { }
            }

            if (typeName.Contains("Cpu", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrEmpty(s.CpuName)) s.CpuName = name;
                if (localLoad >= 0) s.CpuLoad = localLoad;
                if (localTemp > 0) s.CpuTemp = localTemp;
                if (localPower > 0) s.CpuPower = localPower;
            }
            else if (typeName.Contains("Gpu", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrEmpty(s.GpuName)) s.GpuName = name;
                gNames.Add(name);
                gLoads.Add(localLoad > 0 ? localLoad : 0);
                gTemps.Add(localTemp > 0 ? localTemp : 0);
                gPowers.Add(localPower > 0 ? localPower : 0);
                gFans.Add(localFan > 0 ? localFan : 0);
            }
            else if (typeName.Contains("Memory", StringComparison.OrdinalIgnoreCase))
            {
                // 内存传感器：Used/Total (GB 或 MB) 由 CIM 兜底更稳，这里只取可用数据
            }
        }

        s.GpuNames = gNames.ToArray();
        s.GpuLoad = gLoads.ToArray();
        s.GpuTemp = gTemps.ToArray();
        s.GpuPower = gPowers.ToArray();
        s.GpuFan = gFans.ToArray();
        FillMemory(s);
        return s;
    }

    /// <summary>读出全部硬件传感器（专业模式用）。includeStorage=true 会尝试顺便打开磁盘传感器。</summary>
    public List<SensorReading> ReadSensors(bool includeStorage)
    {
        lock (_gate)
        {
            var list = new List<SensorReading>();
            if (_computer is null || _type is null) return list;
            try
            {
                if (includeStorage && !_storageOn)
                {
                    try
                    {
                        _type.GetProperty("IsStorageEnabled")?.SetValue(_computer, true);
                        _type.GetMethod("Close")?.Invoke(_computer, null);
                        _type.GetMethod("Open")?.Invoke(_computer, null);
                        _storageOn = true;
                    }
                    catch { }
                }
                var hwList = _type.GetProperty("Hardware")?.GetValue(_computer) as System.Collections.IEnumerable;
                if (hwList is null) return list;
                CollectSensors(hwList, list, 0);
            }
            catch { }
            return list;
        }
    }

    private static void CollectSensors(System.Collections.IEnumerable hwList, List<SensorReading> list, int depth)
    {
        if (depth > 2) return;
        foreach (var hw in hwList)
        {
            if (hw is null) continue;
            var hwType = hw.GetType();
            var name = hwType.GetProperty("Name")?.GetValue(hw) as string ?? "";
            var typeName = hwType.GetProperty("HardwareType")?.GetValue(hw)?.ToString() ?? "";
            try { hwType.GetMethod("Update")?.Invoke(hw, null); } catch { }
            var sensors = hwType.GetProperty("Sensors")?.GetValue(hw) as System.Collections.IEnumerable;
            if (sensors is not null)
            {
                foreach (var sn in sensors)
                {
                    if (sn is null) continue;
                    var st = sn.GetType();
                    var stName = st.GetProperty("SensorType")?.GetValue(sn)?.ToString() ?? "";
                    var sName = st.GetProperty("Name")?.GetValue(sn) as string ?? "";
                    var vo = st.GetProperty("Value")?.GetValue(sn);
                    if (vo is null) continue;
                    double val;
                    try { val = Convert.ToDouble(vo); } catch { continue; }
                    if (double.IsNaN(val)) continue;
                    list.Add(new SensorReading { HardwareType = typeName, Hardware = name, SensorType = stName, Name = sName, Value = val });
                }
            }
            var subs = hwType.GetProperty("SubHardware")?.GetValue(hw) as System.Collections.IEnumerable;
            if (subs is not null) CollectSensors(subs, list, depth + 1);
        }
    }

    private static void FillMemory(Sample s)
    {
        try
        {
            var mi = GC.GetGCMemoryInfo();
            s.MemTotalMb = Math.Round(mi.TotalAvailableMemoryBytes / 1024.0 / 1024.0, 0);
            // 更准的用 PerformanceCounter 兜底
            try
            {
                using var pc = new PerformanceCounter("Memory", "Available MBytes");
                var avail = pc.NextValue();
                s.MemUsedMb = Math.Round(s.MemTotalMb - avail, 0);
                s.MemPct = Math.Round(s.MemUsedMb / s.MemTotalMb * 100, 0);
                return;
            }
            catch { }
            // 最后兜底：用进程 WorkingSet 当已用（不准确，但好过空）
            s.MemUsedMb = Math.Round(Process.GetCurrentProcess().WorkingSet64 / 1024.0 / 1024.0, 0);
            s.MemPct = 0;
        }
        catch { }
    }

    private Sample SampleCim()
    {
        var s = new Sample { Source = "cim" };
        try
        {
            using var cpu = new PerformanceCounter("Processor", "% Processor Time", "_Total");
            cpu.NextValue();
            System.Threading.Thread.Sleep(60);
            s.CpuLoad = Math.Round(cpu.NextValue(), 0);
        }
        catch { }
        try { FillMemory(s); } catch { }
        try
        {
            using var searcher = new System.Management.ManagementObjectSearcher(
                "SELECT Name FROM Win32_Processor");
            foreach (System.Management.ManagementObject mo in searcher.Get())
            {
                var name = mo["Name"] as string;
                if (!string.IsNullOrWhiteSpace(name)) { s.CpuName = name!.Trim(); break; }
            }
        }
        catch { }
        try
        {
            var names = new System.Collections.Generic.List<string>();
            using var searcher = new System.Management.ManagementObjectSearcher(
                "SELECT Name FROM Win32_VideoController");
            foreach (System.Management.ManagementObject mo in searcher.Get())
            {
                var name = mo["Name"] as string;
                if (string.IsNullOrWhiteSpace(name)) continue;
                if (name!.Contains("Microsoft Basic", StringComparison.OrdinalIgnoreCase)) continue;
                names.Add(name.Trim());
            }
            if (names.Count > 0)
            {
                s.GpuNames = names.ToArray();
                s.GpuName = names[0];
            }
        }
        catch { }
        return s;
    }

    internal void DumpSensors()
    {
        if (_computer is null || _type is null) { Console.WriteLine("no lhm"); return; }
        var hwProp = _type.GetProperty("Hardware");
        if (hwProp?.GetValue(_computer) is not System.Collections.IEnumerable list) return;
        foreach (var hw in list)
        {
            if (hw is null) continue;
            var ht = hw.GetType();
            var name = ht.GetProperty("Name")?.GetValue(hw) as string ?? "";
            var type = ht.GetProperty("HardwareType")?.GetValue(hw)?.ToString() ?? "";
            Console.WriteLine($"HW [{type}] {name}");
            try { ht.GetMethod("Update")?.Invoke(hw, null); } catch { }
            if (ht.GetProperty("Sensors")?.GetValue(hw) is not System.Collections.IEnumerable sensors) continue;
            foreach (var sn in sensors)
            {
                if (sn is null) continue;
                var st = sn.GetType();
                var t = st.GetProperty("SensorType")?.GetValue(sn)?.ToString() ?? "";
                var n = st.GetProperty("Name")?.GetValue(sn) as string ?? "";
                var v = st.GetProperty("Value")?.GetValue(sn);
                if (t is "Temperature" or "Fan" or "Load" or "Power" or "Control")
                    Console.WriteLine($"   {t,-12} {n} = {v}");
            }
        }
    }

    public void Dispose()
    {
        try { _type?.GetMethod("Close")?.Invoke(_computer, null); } catch { }
        _computer = null;
    }
}

public sealed class SensorReading
{
    public string HardwareType = "";
    public string Hardware = "";
    public string SensorType = "";
    public string Name = "";
    public double Value;
}
