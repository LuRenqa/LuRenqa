using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using AIGirlsHubNext.Core;

namespace AIGirlsHubNext;

public partial class App : Application
{
    public static ConfigStore Config { get; private set; } = null!;
    public static PetWindow? Pet { get; private set; }
    public static SettingsWindow? Settings { get; set; }
    public static PerfWindow? Perf { get; set; }

    public static void OpenPerf()
    {
        try
        {
            if (Perf is { IsVisible: true }) { Perf.Activate(); return; }
            Perf = new PerfWindow();
            Perf.Show();
        }
        catch (Exception ex) { Console.WriteLine("perf failed: " + ex.Message); }
    }

    public static void OpenSettings()
    {
        try
        {
            if (Settings is { IsVisible: true }) { Settings.Activate(); return; }
            SettingsWindow.PreLens = null;
            if (!Config.Glass && Config.UiBackground == "none")
            {
                try
                {
                    var pet = Pet;
                    var scr = pet?.Screens.Primary;
                    var scale = pet?.RenderScaling ?? 1;
                    if (scr is not null)
                    {
                        var w = (int)Math.Round(820 * scale);
                        var h = (int)Math.Round(680 * scale);
                        var wa = scr.WorkingArea;
                        SettingsWindow.PreLens = ScreenLens.Capture(wa.X + (wa.Width - w) / 2, wa.Y + (wa.Height - h) / 2, w, h);
                    }
                }
                catch { }
            }
            Settings = new SettingsWindow(Config);
            Settings.Show();
        }
        catch (Exception ex) { Console.WriteLine("settings failed: " + ex.Message); }
    }
    public static string Lang => I18n.Normalize(Config.Lang);

    private PetWindow? _window;
    private IClassicDesktopStyleApplicationLifetime? _desktop;
    private TrayIcon? _tray;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        Config = ConfigStore.Load();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _window = new PetWindow(Config);
            Pet = _window;
            desktop.MainWindow = _window;
            _desktop = desktop;
            TryInitTray(desktop, _window);
            if (Environment.GetEnvironmentVariable("F0_OPEN_PERF") == "1")
                Avalonia.Threading.Dispatcher.UIThread.Post(OpenPerf, Avalonia.Threading.DispatcherPriority.Background);
            if (Environment.GetEnvironmentVariable("F0_OPEN_SETTINGS") == "1")
                Avalonia.Threading.Dispatcher.UIThread.Post(OpenSettings, Avalonia.Threading.DispatcherPriority.Background);
        }
        base.OnFrameworkInitializationCompleted();
    }

    private void TryInitTray(IClassicDesktopStyleApplicationLifetime desktop, PetWindow window)
    {
        try
        {
            using var icon = AssetLoader.Open(new Uri("avares://AIGirlsHubNext/Assets/app.ico"));
            _tray = new TrayIcon
            {
                Icon = new WindowIcon(icon),
                ToolTipText = I18n.T("appTitle", Lang) + " F0.0.1-alpha",
            };
            _tray.Menu = BuildTrayMenu(desktop, window);
            _tray.IsVisible = true;
        }
        catch (Exception ex)
        {
            Console.WriteLine("tray failed: " + ex.Message);
        }
    }

    public void RefreshTray()
    {
        try
        {
            if (_tray is null || _desktop is null || _window is null) return;
            _tray.ToolTipText = I18n.T("appTitle", Lang) + " F0.0.1-alpha";
            _tray.Menu = BuildTrayMenu(_desktop, _window);
        }
        catch { }
    }

    public void RebuildTrayMenu(IClassicDesktopStyleApplicationLifetime desktop, PetWindow window)
    {
        if (_tray is null) return;
        _tray.ToolTipText = I18n.T("appTitle", Lang) + " F0.0.1-alpha";
        _tray.Menu = BuildTrayMenu(desktop, window);
    }

    private static NativeMenu BuildTrayMenu(IClassicDesktopStyleApplicationLifetime desktop, PetWindow window)
    {
        var menu = new NativeMenu();
        var show = new NativeMenuItem(I18n.T("menuShow", Lang));
        show.Click += (_, _) => { window.Show(); window.Activate(); };
        var click = new NativeMenuItem(Pet?.ClickThrough == true ? "关闭点击穿透 (Ctrl+Alt+F)" : "开启点击穿透 (Ctrl+Alt+F)");
        click.Click += (_, _) => Pet?.ToggleClickThrough();
        var settings = new NativeMenuItem("设置 / Settings");
        var perf = new NativeMenuItem("性能监控 / Monitor");
        perf.Click += (_, _) => OpenPerf();
        settings.Click += (_, _) => OpenSettings();
        var hide = new NativeMenuItem(I18n.T("menuHide", Lang));
        hide.Click += (_, _) => window.Hide();
        var quit = new NativeMenuItem(I18n.T("menuQuit", Lang));
        quit.Click += (_, _) => desktop.Shutdown();
        menu.Items.Add(show);
        menu.Items.Add(hide);
        menu.Items.Add(click);
        menu.Items.Add(settings);
        menu.Items.Add(perf);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(quit);
        return menu;
    }
}
