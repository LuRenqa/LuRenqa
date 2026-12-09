using System;
using System.Diagnostics;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using AIGirlsHubNext.Core;
using AIGirlsHubNext.Native;

namespace AIGirlsHubNext;

public partial class PetWindow : Window
{
    private readonly ConfigStore _cfg;
    private readonly DispatcherTimer _hud = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly DispatcherTimer _hotkey = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private bool _hotPrev;
    private TimeSpan _last;
    private double _t;
    private IntPtr _hwnd;
    private bool _clickThrough;
    private Point _dragStartDip;
    private PixelPoint _dragStartWin;
    private double _dpiScale = 1;
    private bool _dragging;
    private bool _moved;
    private int _particles = 500;
    private Bitmap? _petBitmap;
    private string _petId;
    private double _bubbleLeft;
    private readonly Random _rnd = new();
    private string[] _lines = Array.Empty<string>();
    private ScaleTransform _scale = new(1, 1);
    private TranslateTransform _move = new(0, 0);

    private string Lang => I18n.Normalize(_cfg.Lang);

    // XAML 运行时加载器要求无参构造（正常启动走带参构造）
    public PetWindow() : this(App.Config ?? ConfigStore.Load()) { }

    public PetWindow(ConfigStore cfg)
    {
        _cfg = cfg;
        _petId = string.IsNullOrWhiteSpace(cfg.PetId) ? "neko" : cfg.PetId;
        InitializeComponent();
        PetImage.RenderTransformOrigin = new RelativePoint(0.5, 1, RelativeUnit.Relative);
        PetImage.RenderTransform = new TransformGroup { Children = { _scale, _move } };
        Title = I18n.T("appTitle", Lang) + " F0.0.1-alpha";
        Opened += OnOpened;
        Closing += (_, _) => Metrics.Write("closing");
        _hud.Tick += (_, _) => UpdateHud();
        _hud.Start();
        _hotkey.Tick += (_, _) => PollHotkey();
        _hotkey.Start();
        BuildMenu();
    }

    private void OnOpened(object? sender, EventArgs e)
    {
        Metrics.StopStartup();
        try { _hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero; } catch { _hwnd = IntPtr.Zero; }
        Metrics.GlassMode = Glass.Apply(_hwnd);
        _lines = PetAssets.MutterLines().ToArray();
        ApplyPet(_petId);
        SetParticles(_particles);
        _last = _clock.Elapsed;
        RequestNextFrame();
        UpdateHud();
        Metrics.Write("opened");
        if (Environment.GetEnvironmentVariable("F0_CLICKTHROUGH") == "1") SetClickThrough(true);
        if (Environment.GetEnvironmentVariable("F0_SHOW_BUBBLE") == "1" && _lines.Length > 0)
            { var sec = double.TryParse(Environment.GetEnvironmentVariable("F0_BUBBLE_SEC"), out var sv) ? sv : 6; ShowBubble(_lines[_rnd.Next(_lines.Length)], sec); }
    }

    private void ApplyPet(string id)
    {
        _petId = id;
        _petBitmap?.Dispose();
        _petBitmap = PetAssets.LoadEsports(id);
        PetImage.Source = _petBitmap;
        PetMissing.IsVisible = _petBitmap is null;
        _cfg.PetId = id;
        _cfg.Save();
    }

    private void PollHotkey()
    {
        // Ctrl+Alt+F：穿透状态下也能把穿透关掉
        var now = Keys.CtrlAltF;
        if (now && !_hotPrev && _clickThrough)
        {
            SetClickThrough(false);
            ShowBubble("穿透已关闭（Ctrl+Alt+F）", 2.5);
        }
        _hotPrev = now;
    }

    public bool ClickThrough => _clickThrough;

    public void ToggleClickThrough() => SetClickThrough(!_clickThrough);

    public void SetClickThrough(bool on)
    {
        _clickThrough = on;
        Glass.SetClickThrough(_hwnd, on);
        Metrics.ClickThrough = on;
        UpdateHud();
        try { (Application.Current as App)?.RefreshTray(); } catch { }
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
        _t += dt;

        // 呼吸：轻微纵向缩放 + 缓慢上下浮动（围绕底边）
        var breath = 1 + 0.012 * Math.Sin(_t * 1.9);
        _scale.ScaleY = breath;
        _scale.ScaleX = 1 + (breath - 1) * 0.35;
        _move.Y = 2.6 * Math.Sin(_t * 1.15);

        // 气泡淡入/淡出
        if (_bubbleLeft > 0)
        {
            _bubbleLeft -= dt;
            var target = _bubbleLeft > 0.35 ? 1.0 : Math.Max(0, _bubbleLeft / 0.35);
            Bubble.Opacity += (target - Bubble.Opacity) * Math.Min(1, dt * 14);
        }
        else if (Bubble.Opacity > 0.01)
        {
            Bubble.Opacity += (0 - Bubble.Opacity) * Math.Min(1, dt * 10);
        }

        Particles.Tick(dt);
        RequestNextFrame();
    }

    private void ShowBubble(string text, double seconds = 2.8)
    {
        BubbleText.Text = text;
        _bubbleLeft = seconds;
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
            $"{I18n.T("hudVersion", l)} F0.0.1-alpha（Avalonia / Skia）· {_petId}\n" +
            $"{I18n.T("hudStartup", l)} {Metrics.StartupMs:F0} ms   {I18n.T("hudMemory", l)} {Metrics.WorkingSetMb} MB\n" +
            $"{I18n.T("hudFps", l)} {Metrics.FpsAvg:F1} fps（{I18n.T("hudWorst", l)} {Metrics.FpsWorst:F1}）  {I18n.T("hudParticles", l)} {_particles}\n" +
            $"{I18n.T("hudGlass", l)} {Metrics.GlassMode}   {mode}   lang={l}";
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

        Add("切换形象 / Switch pet", () =>
        {
            var list = PetAssets.PetIds;
            var idx = Array.IndexOf(list, _petId);
            ApplyPet(list[(idx + 1 + list.Length) % list.Length]);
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

        Add("说一句 / Speak", () =>
        {
            if (_lines.Length == 0) return;
            ShowBubble(_lines[_rnd.Next(_lines.Length)]);
        });

        Add("设置 / Settings", () => App.OpenSettings());
        Add("性能监控 / Monitor", () => App.OpenPerf());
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
            _moved = false;
            _dragStartDip = e.GetPosition(this);
            _dragStartWin = Position;
            _dpiScale = RenderScaling > 0 ? RenderScaling : 1;
            e.Pointer.Capture(this);
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_dragging) return;
        var cur = e.GetPosition(this);
        var dxDip = cur.X - _dragStartDip.X;
        var dyDip = cur.Y - _dragStartDip.Y;
        if (Math.Abs(dxDip) + Math.Abs(dyDip) > 3) _moved = true;
        // DIP → 物理像素：否则高 DPI 下窗口跟不上鼠标
        Position = new PixelPoint(
            _dragStartWin.X + (int)Math.Round(dxDip * _dpiScale),
            _dragStartWin.Y + (int)Math.Round(dyDip * _dpiScale));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragging = false;
        e.Pointer.Capture(null);
        // 单击（没拖动）→ 说一句
        if (!_moved && _lines.Length > 0) ShowBubble(_lines[_rnd.Next(_lines.Length)]);
    }
}
