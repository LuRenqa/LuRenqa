using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using System;

namespace AIGirlsHubNext;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    private Window? _window;
    private TrayIcon? _tray;

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _window = new PetWindow();
            desktop.MainWindow = _window;

            try
            {
                using var icon = AssetLoader.Open(new Uri("avares://AIGirlsHubNext/Assets/app.ico"));
                _tray = new TrayIcon
                {
                    Icon = new WindowIcon(icon),
                    ToolTipText = "AI娘集中营 F0.0.1-alpha",
                };
                var menu = new NativeMenu();
                var show = new NativeMenuItem("显示窗口");
                show.Click += (_, _) => { _window.Show(); _window.Activate(); };
                var hide = new NativeMenuItem("隐藏窗口");
                hide.Click += (_, _) => _window.Hide();
                var quit = new NativeMenuItem("退出");
                quit.Click += (_, _) => desktop.Shutdown();
                menu.Items.Add(show);
                menu.Items.Add(hide);
                menu.Items.Add(new NativeMenuItemSeparator());
                menu.Items.Add(quit);
                _tray.Menu = menu;
                _tray.IsVisible = true;
            }
            catch (Exception ex)
            {
                Console.WriteLine("tray failed: " + ex.Message);
            }
        }
        base.OnFrameworkInitializationCompleted();
    }
}
