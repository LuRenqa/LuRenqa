const fs = require('fs');
const p = 'Sensors/SensorService.cs';
let s = fs.readFileSync(p, 'utf8');
const start = s.indexOf('    public bool TryLoadLhm()');
const end = s.indexOf('    public Sample Sample()');
if (start < 0 || end < 0) { console.log('anchor missing'); process.exit(1); }

const neo = `    public bool TryLoadLhm()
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
            foreach (var prop in new[] { "IsCpuEnabled", "IsGpuEnabled", "IsMemoryEnabled", "IsMotherboardEnabled" })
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

`;

s = s.substring(0, start) + neo + s.substring(end);

// CIM fallback: fill CPU/GPU names
const cimStart = s.indexOf('    private Sample SampleCim()');
const cimEnd = s.indexOf('\n    }', s.indexOf('return s;', cimStart)) + 6;
if (cimStart >= 0 && cimEnd > cimStart) {
  const cim = `    private Sample SampleCim()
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
    }`;
  s = s.substring(0, cimStart) + cim + s.substring(cimEnd);
}

fs.writeFileSync(p, s);
console.log('sensor service patched');
