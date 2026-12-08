using System;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using AIGirlsHubNext.Core;
using AIGirlsHubNext.Native;

namespace AIGirlsHubNext;

public partial class PetWindow : Window
{
    private readonly ConfigStore _cfg;
    private readonly DispatcherTimer _hud = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private TimeSpan _last;
    private IntPtr _hwnd;
    private bool _clickThrough;
    private Point _dragStart;
    private bool _dragging;
    private int _particles = 500;

    private string Lang => I18n.Normalize(_cfg.Lang);

    // XAML 运行时加载器要求无参构造（正常启动走带参构造）
    public PetWindow() : this(App.Config ?? ConfigStore.Load()) { }

    public PetWindow(ConfigStore cfg)
    {
        _cfg = cfg;
        InitializeComponent();
        Title = I18n.T("appTitle", Lang) + " F0.0.1-alpha";
        Opened += OnOpened;
        Closing += (_, _) => Metrics.Write("closing");
        _hud.Tick += (_, _) => { UpdateHud(); };
        _hud.Start();
        BuildMenu();
    }

    private void OnOpened(object? sender, EventArgs e)
    {
        Metrics.StopStartup();
        try { _hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero; } catch { _hwnd = IntPtr.Zero; }
        Metrics.GlassMode = Glass.Apply(_hwnd);
        SetParticles(_particles);
        _last = _clock.Elapsed;
        RequestNextFrame();
        UpdateHud();
        Metrics.Write("opened");
    }

    private void RequestNextFrame()
    {
        var top = GetTopLevel(this);
        if (top is null) { Dispatcher.UIThread.Post(RequestNextFrame); return; }
        top.RequestAnimationFrame(OnFrame);
    }

    private void OnFrame(TimeSpan ts)
    {
        var now = _clock.Elapsed;
        var dt = Math.Min(0.05, (now - _last).TotalSeconds);
        _last = now;
        Particles.Tick(dt);
        RequestNextFrame();
    }

    private void SetParticles(int n)
    {
        _particles = n;
        Particles.Seed(n);
        UpdateHud();
    }

    private void UpdateHud()
    {
        var l = Lang;
        var mode = _clickThrough ? I18n.T("hudClickOn", l) : I18n.T("hudClickOff", l);
        Hud.Text =
            $"{I18n.T("hudVersion", l)} F0.0.1-alpha（Avalonia / Skia）\n" +
            $"{I18n.T("hudStartup", l)} {Metrics.StartupMs:F0} ms   {I18n.T("hudMemory", l)} {Metrics.WorkingSetMb} MB\n" +
            $"{I18n.T("hudFps", l)} {Metrics.FpsAvg:F1} fps（{I18n.T("hudWorst", l)} {Metrics.FpsWorst:F1}）  {I18n.T("hudParticles", l)} {_particles}\n" +
            $"{I18n.T("hudGlass", l)} {Metrics.GlassMode}   {mode}\n" +
            $"{I18n.T("hudHint", l)}   ·  lang={l}";
        if (DateTime.Now.Second % 5 == 0) Metrics.Write("hud");
    }

    private void BuildMenu()
    {
        var l = Lang;
        var menu = new ContextMenu();
        void Add(string header, Action run)
        {
            var mi = new MenuItem { Header = header };
            mi.Click += (_, _) => { run(); BuildMenu(); UpdateHud(); };
            menu.Items.Add(mi);
        }

        Add(I18n.T("menuClick", l), () =>
        {
            _clickThrough = !_clickThrough;
            Glass.SetClickThrough(_hwnd, _clickThrough);
            Metrics.ClickThrough = _clickThrough;
        });
        Add(I18n.T("menuP100", l), () => SetParticles(100));
        Add(I18n.T("menuP500", l), () => SetParticles(500));
        Add(I18n.T("menuP1000", l), () => SetParticles(1000));

        var langMenu = new MenuItem { Header = "Language / 语言" };
        foreach (var (code, name) in new[] { ("zh-CN", "简体中文"), ("zh-TW", "繁體中文"), ("en", "English") })
        {
            var mi = new MenuItem { Header = name, ToggleType = MenuItemToggleType.Radio, IsChecked = l == code };
            mi.Click += (_, _) =>
            {
                _cfg.Lang = code;
                _cfg.Save();
                Title = I18n.T("appTitle", Lang) + " F0.0.1-alpha";
                BuildMenu();
                UpdateHud();
            };
            langMenu.Items.Add(mi);
        }
        menu.Items.Add(langMenu);

        Add("复制指标 / Copy", async () =>
        {
            var txt = $"F0.0.1-alpha startup={Metrics.StartupMs:F0}ms ws={Metrics.WorkingSetMb}MB fps={Metrics.FpsAvg}/{Metrics.FpsWorst} glass={Metrics.GlassMode} lang={Lang}";
            try { if (Clipboard is { } cb) await cb.SetTextAsync(txt); } catch { }
        });

        Add(I18n.T("menuQuit", l), () => Environment.Exit(0));

        Root.ContextMenu = menu;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_clickThrough) return;
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _dragging = true;
            _dragStart = e.GetPosition(this);
            e.Pointer.Capture(this);
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_dragging) return;
        var cur = e.GetPosition(this);
        Position = new PixelPoint(Position.X + (int)(cur.X - _dragStart.X), Position.Y + (int)(cur.Y - _dragStart.Y));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragging = false;
        e.Pointer.Capture(null);
    }
}
