using System;
using System.Linq;
using Avalonia;
using AIGirlsHubNext.Core;

namespace AIGirlsHubNext;

internal static class Program
{
    public static readonly DateTime StartedAtUtc = DateTime.UtcNow;
    private static SingleInstance? _single;

    [STAThread]
    public static int Main(string[] args)
    {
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
            .LogToTrace();
}
