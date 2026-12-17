using System;
using System.Linq;
using Avalonia;
using Avalonia.Media;
using AIGirlsHubNext.Core;

namespace AIGirlsHubNext;

internal static class Program
{
    public static readonly DateTime StartedAtUtc = DateTime.UtcNow;
    private static SingleInstance? _single;

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Any(a => a.Equals("--probe-info", StringComparison.OrdinalIgnoreCase)))
        {
            foreach (var g in HardwareInfo.Gpus())
                foreach (var kv in g) Console.WriteLine("GPU " + kv.Key + " = " + kv.Value);
            var sensors = new Sensors.SensorService();
            sensors.TryLoadLhm();
            var list = sensors.ReadSensors(true);
            foreach (var sr in list.Where(x => x.HardwareType.Contains("Gpu", StringComparison.OrdinalIgnoreCase) || x.HardwareType.Contains("Storage", StringComparison.OrdinalIgnoreCase)))
                Console.WriteLine(sr.HardwareType + " | " + sr.Hardware + " | " + sr.SensorType + " | " + sr.Name + " = " + sr.Value);
            return 0;
        }
        if (args.Any(a => a.Equals("--capture-test", StringComparison.OrdinalIgnoreCase)))
            return CaptureProbe.Run(args);
        if (args.Any(a => a.Equals("--sound-test", StringComparison.OrdinalIgnoreCase)))
        {
            Sound.PlayClick(args.Length > 1 ? args[1] : "neko");
            System.Threading.Thread.Sleep(1200);
            return 0;
        }
        if (args.Any(a => a.Equals("--selftest", StringComparison.OrdinalIgnoreCase)))
            return SelfTest.Run();
        if (args.Any(a => a.Equals("--sensors", StringComparison.OrdinalIgnoreCase)))
            return SensorProbe.Run();
        if (args.Any(a => a.Equals("--sensor-stream", StringComparison.OrdinalIgnoreCase)))
            return SensorProbe.RunStream();
        if (args.Any(a => a.Equals("--sensors-json", StringComparison.OrdinalIgnoreCase)))
            return SensorProbe.RunJson();
        if (args.Any(a => a.Equals("--report-test", StringComparison.OrdinalIgnoreCase)))
            return ReportProbe.Run();

        _single = new SingleInstance(ConfigStore.MutexName);
        if (!_single.IsFirst)
        {
            Console.WriteLine("AI娘集中营 F0 已在运行");
            return 0;
        }

        Metrics.Start();
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            // ⚠ 默认字体必须是中文字体：Inter 没有中文字形，走回退时行高按 Inter 算，
            // 中文会被截掉字头（用户截图里的「字体显示不全」）。
            .With(new FontManagerOptions
            {
                DefaultFamilyName = "Microsoft YaHei UI",
                FontFallbacks = new[]
                {
                    new FontFallback { FontFamily = new FontFamily("Microsoft YaHei") },
                    new FontFallback { FontFamily = new FontFamily("Segoe UI") },
                },
            })
            .LogToTrace();
}
