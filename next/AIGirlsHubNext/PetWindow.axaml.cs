using System;
using System.Diagnostics;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using AIGirlsHubNext.Native;

namespace AIGirlsHubNext;

public partial class PetWindow : Window
{
    private readonly DispatcherTimer _hud = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private TimeSpan _last;
    private IntPtr _hwnd;
    private bool _clickThrough;
    private Point _dragStart;
    private bool _dragging;
    private int _particles = 500;

    public PetWindow()
    {
        InitializeComponent();
        Opened += OnOpened;
        Closing += (_, _) => Metrics.Write("closing");
        _hud.Tick += (_, _) => UpdateHud();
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
        _hud.Start();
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
    }

    private void UpdateHud()
    {
        var mode = _clickThrough ? "穿透 ON" : "穿透 OFF";
        Hud.Text =
            "版本 F0.0.1-alpha（Avalonia / Skia）\n" +
            $"冷启动 {Metrics.StartupMs:F0} ms   常驻 {Metrics.WorkingSetMb} MB\n" +
            $"帧率 {Metrics.FpsAvg:F1} fps（最低 {Metrics.FpsWorst:F1}）  粒子 {_particles}\n" +
            $"磨砂 {Metrics.GlassMode}   {mode}\n" +
            "右键：穿透 / 粒子 / 复制指标 / 退出";
        if (DateTime.Now.Second % 5 == 0) Metrics.Write("hud");
    }

    private void BuildMenu()
    {
        var menu = new ContextMenu();
        var items = new (string Text, Action Run)[]
        {
            ("切换点击穿透", () =>
            {
                _clickThrough = !_clickThrough;
                Glass.SetClickThrough(_hwnd, _clickThrough);
                Metrics.ClickThrough = _clickThrough;
                UpdateHud();
            }),
            ("粒子 100", () => SetParticles(100)),
            ("粒子 500", () => SetParticles(500)),
            ("粒子 1000", () => SetParticles(1000)),
            ("复制指标到剪贴板", async () =>
            {
                var txt = $"F0.0.1-alpha startup={Metrics.StartupMs:F0}ms ws={Metrics.WorkingSetMb}MB fps={Metrics.FpsAvg}/{Metrics.FpsWorst} glass={Metrics.GlassMode}";
                if (Clipboard is { } cb) await cb.SetTextAsync(txt);
            }),
            ("退出", () => Environment.Exit(0)),
        };
        foreach (var (text, run) in items)
        {
            var mi = new MenuItem { Header = text };
            mi.Click += (_, _) => run();
            menu.Items.Add(mi);
        }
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
        Position = new PixelPoint(
            Position.X + (int)(cur.X - _dragStart.X),
            Position.Y + (int)(cur.Y - _dragStart.Y));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragging = false;
        e.Pointer.Capture(null);
    }
}
