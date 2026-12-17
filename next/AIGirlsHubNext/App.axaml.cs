using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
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
    public static ProWindow? Pro { get; set; }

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

    public static void OpenPro()
    {
        try
        {
            if (Pro is { IsVisible: true }) { Pro.Activate(); return; }
            Pro = new ProWindow(Config);
            Pro.Show();
        }
        catch (Exception ex) { Console.WriteLine("pro failed: " + ex.Message); }
    }

    public static void OpenSettings()
    {
        try
        {
            if (Settings is { IsVisible: true }) { Settings.Activate(); return; }
            Settings = new SettingsWindow(Config);
            Settings.Show();
        }
        catch (Exception ex) { Console.WriteLine("settings failed: " + ex.Message); try { System.IO.File.AppendAllText(System.IO.Path.Combine(Metrics.DataDir, "settings-error.log"), DateTime.Now + " " + ex + Environment.NewLine); } catch { } }
    }
    public static string Lang => I18n.Normalize(Config.Lang);

    /// <summary>全局传感器服务：启动后后台预热 LHM，监控窗打开即用。</summary>
    public static AIGirlsHubNext.Sensors.SensorService SharedSensors { get; } = new();

    private System.Threading.Timer? _alertTimer;
    private static readonly long[] _alertAt = new long[3];

    /// <summary>每 5 秒看一次温度/内存，超阈值让所有开启提醒的桌宠冒一句。</summary>
    private void StartAlertLoop()
    {
        try
        {
            _alertTimer = new System.Threading.Timer(_ =>
            {
                try
                {
                    var cfg = Config;
                    if (cfg is null) return;
                    var s = SharedSensors.Sample();
                    var now = Environment.TickCount64;
                    string? msg = null; int slot = 0;
                    if (s.CpuTemp >= cfg.AlertCpu && now - _alertAt[0] > 120000)
                    { msg = "主人，CPU 有点烫啦（" + s.CpuTemp.ToString("0") + "°C），要不要先歇一会儿？"; slot = 0; }
                    else if (s.GpuTemp.Length > 0 && s.GpuTemp.Max() >= cfg.AlertGpu && now - _alertAt[1] > 120000)
                    { msg = "主人，显卡有点热啦（" + s.GpuTemp.Max().ToString("0") + "°C），注意散热哦！"; slot = 1; }
                    else if (s.MemPct >= 92 && now - _alertAt[2] > 120000)
                    { msg = "内存快用满啦（" + s.MemPct.ToString("0") + "%），要不要关掉点东西？"; slot = 2; }
                    if (msg is null) return;
                    _alertAt[slot] = now;
                    Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                    {
                        foreach (var w in _pets) w.ShowAlert(msg);
                    });
                }
                catch { }
            }, null, 8000, 5000);
        }
        catch { }
    }

    private static void WarmSensors()
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(2000);
                try { Thread.CurrentThread.Priority = ThreadPriority.BelowNormal; } catch { }
                SharedSensors.TryLoadLhm();
            }
            catch { }
        });
    }

    private PetWindow? _window;
    private readonly System.Collections.Generic.List<PetWindow> _pets = new();
    private IClassicDesktopStyleApplicationLifetime? _desktop;
    private TrayIcon? _tray;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        Config = ConfigStore.Load();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _desktop = desktop;
            if (!PetAssets.PetIds.Any(Config.IsPetEnabled))
            {
                Config.SetPetEnabled(string.IsNullOrWhiteSpace(Config.PetId) ? "neko" : Config.PetId, true);
                Config.Save();
            }
            SyncPetsInternal();
            TryInitTray(desktop, _window);
            WarmSensors();
            StartAlertLoop();
            if (Environment.GetEnvironmentVariable("F0_OPEN_PRO") == "1")
                Avalonia.Threading.Dispatcher.UIThread.Post(OpenPro, Avalonia.Threading.DispatcherPriority.Background);
            if (Environment.GetEnvironmentVariable("F0_OPEN_PERF") == "1")
                Avalonia.Threading.Dispatcher.UIThread.Post(OpenPerf, Avalonia.Threading.DispatcherPriority.Background);
            if (Environment.GetEnvironmentVariable("F0_OPEN_PET_SETTINGS") is { Length: > 0 } petSettingsId)
            {
                var w = new PetSettingsWindow(Config, petSettingsId);
                w.Show();
            }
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
                ToolTipText = I18n.T("appTitle", Lang) + " F0.0.5-alpha",
            };
            _tray.Menu = BuildTrayMenu(desktop, window);
            _tray.IsVisible = true;
        }
        catch (Exception ex)
        {
            Console.WriteLine("tray failed: " + ex.Message);
        }
    }

    private void SyncPetsInternal()
    {
        var cfg = Config!;
        // 严格按「启用」列表创建窗口；关掉最后一只就全部关闭
        var ids = PetAssets.PetIds.Where(cfg.IsPetEnabled).ToList();
        var current = string.IsNullOrWhiteSpace(cfg.PetId) ? "neko" : cfg.PetId;

        foreach (var w in _pets.Where(w => !ids.Contains(w.PetId)).ToList())
        {
            try { w.Close(); } catch { }
            _pets.Remove(w);
        }

        if (ids.Count > 0 && !ids.Contains(current))
        {
            cfg.PetId = ids[0];
            cfg.Save();
            current = ids[0];
        }

        for (int i = 0; i < ids.Count; i++)
        {
            if (_pets.Any(w => w.PetId == ids[i])) continue;
            var w = new PetWindow(cfg, ids[i], _pets.Count == 0);
            try
            {
                var scr = _window?.Screens.Primary ?? _pets.FirstOrDefault()?.Screens.Primary;
                if (scr is not null)
                    w.Position = new PixelPoint(scr.WorkingArea.X + 80 + i * 60, scr.WorkingArea.Y + 120 + i * 40);
            }
            catch { }
            w.Show();
            _pets.Add(w);
        }

        _window = _pets.FirstOrDefault();
        Pet = _window;
        if (_desktop is not null && _window is not null) _desktop.MainWindow = _window;
        RefreshTray();
    }

    public static void SyncPets() => (Application.Current as App)?.SyncPetsInternal();

    public static void RefreshPetsLook()
    {
        if (Application.Current is not App app) return;
        foreach (var w in app._pets) w.ApplyLook();
    }

    public static void RefreshPetsPersonal()
    {
        if (Application.Current is not App app) return;
        foreach (var w in app._pets) w.ApplyPersonalOnly();
    }

    public void RefreshTray()
    {
        try
        {
            if (_tray is null || _desktop is null || _window is null) return;
            _tray.ToolTipText = I18n.T("appTitle", Lang) + " F0.0.5-alpha";
            _tray.Menu = BuildTrayMenu(_desktop, _window);
        }
        catch { }
    }

    public void RebuildTrayMenu(IClassicDesktopStyleApplicationLifetime desktop, PetWindow window)
    {
        if (_tray is null) return;
        _tray.ToolTipText = I18n.T("appTitle", Lang) + " F0.0.5-alpha";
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
        var pro = new NativeMenuItem("专业模式 / Pro mode");
        pro.Click += (_, _) => OpenPro();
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
        if (Config.ProMode) menu.Items.Add(pro);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(quit);
        return menu;
    }
}
