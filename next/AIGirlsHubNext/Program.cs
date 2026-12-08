using System;
using Avalonia;

namespace AIGirlsHubNext;

internal static class Program
{
    // 冷启动计时起点：进程 Main 刚进入
    public static readonly DateTime StartedAtUtc = DateTime.UtcNow;

    [STAThread]
    public static void Main(string[] args)
    {
        Metrics.Start();
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
