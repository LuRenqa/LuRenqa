using System;
using System.Collections.Generic;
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
    private int _particles = 500;
    private int _effParticles = 500;
    private Bitmap? _petBitmap;
    private string _petId;
    private bool _withParticles = true;
    private double _bubbleLeft;
    private readonly Random _rnd = new();
    private string[] _lines = Array.Empty<string>();
    private ScaleTransform _scale = new(1, 1);
    private TranslateTransform _move = new(0, 0);
    private readonly TranslateTransform _bubbleMove = new(0, 8);
    private double _pulse = 1;   // 点击时压一下再弹回

    private string Lang => I18n.Normalize(_cfg.Lang);

    // XAML 运行时加载器要求无参构造（正常启动走带参构造）
    public PetWindow() : this(App.Config ?? ConfigStore.Load()) { }

    public PetWindow(ConfigStore cfg) : this(cfg, null) { }

    public PetWindow(ConfigStore cfg, string? petId) : this(cfg, petId, true) { }

    public PetWindow(ConfigStore cfg, string? petId, bool withParticles)
    {
        _cfg = cfg;
        _withParticles = withParticles;
        _petId = !string.IsNullOrWhiteSpace(petId) ? petId! : (string.IsNullOrWhiteSpace(cfg.PetId) ? "neko" : cfg.PetId);
        InitializeComponent();
        Icon = Icons.Load();
        PetImage.RenderTransformOrigin = new RelativePoint(0.5, 1, RelativeUnit.Relative);
        PetImage.RenderTransform = new TransformGroup { Children = { _scale, _move } };
        Bubble.RenderTransform = _bubbleMove;
        Motion.PopIn(this, Motion.Slow, fromScale: 0.98);
        Title = I18n.T("appTitle", Lang) + " F0.0.3-alpha";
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
        ApplyGlassMode();
        _lines = PetAssets.MutterLines().ToArray();
        ApplyLook();
        Particles.CountsFrames = _withParticles;
        SetParticles(_withParticles ? _particles : 0);
        _last = _clock.Elapsed;
        RequestNextFrame();
        UpdateHud();
        Metrics.Write("opened");
        if (Environment.GetEnvironmentVariable("F0_CLICKTHROUGH") == "1") SetClickThrough(true);
        if (Environment.GetEnvironmentVariable("F0_SHOW_BUBBLE") == "1" && _lines.Length > 0)
            { var sec = double.TryParse(Environment.GetEnvironmentVariable("F0_BUBBLE_SEC"), out var sv) ? sv : 6; ShowBubble(_lines[_rnd.Next(_lines.Length)], sec); }
    }

    public string PetId => _petId;

    /// <summary>按配置刷新外观（无背景 / 液态玻璃卡片）。</summary>
    public void ApplyLook()
    {
        try
        {
            var glass = (_cfg.PetBg ?? "glass") != "none";
            _effParticles = (glass && _cfg.ParticlesOn) ? _particles : 0;
            GlassCard.Background = Avalonia.Media.SolidColorBrush.Parse(glass ? "#26FFFFFF" : "#00FFFFFF");
            GlassCard.BorderBrush = Avalonia.Media.SolidColorBrush.Parse(glass ? "#55FFFFFF" : "#00FFFFFF");
            GlassCard.BorderThickness = new Avalonia.Thickness(glass ? 1 : 0);
            ApplyPet(_petId);
            SetParticles(_effParticles);
            ApplyGlassMode();
        }
        catch { }
    }

    private void ApplyGlassMode()
    {
        try
        {
            if (_hwnd == IntPtr.Zero) return;
            var glass = (_cfg.PetBg ?? "glass") != "none";
            if (glass) Metrics.GlassMode = Glass.Apply(_hwnd);
            else { Glass.Disable(_hwnd); Metrics.GlassMode = "none"; }
        }
        catch { }
    }

    private int VariantIndex => (_cfg.PetVariant ?? "form1") switch { "form2" => 1, "esports" => 2, _ => 0 };

    private void ApplyPet(string id)
    {
        _petId = id;
        _petBitmap?.Dispose();
        _petBitmap = PetAssets.LoadVariant(id, VariantIndex) ?? PetAssets.LoadEsports(id);
        PetImage.Source = _petBitmap;
        PetMissing.IsVisible = _petBitmap is null;
        _cfg.PetId = id;
        _cfg.Save();
    }

    private static void DragLog(string m)
    {
        if (Environment.GetEnvironmentVariable("F0_DRAG_DEBUG") != "1") return;
        try
        {
            var d = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AI娘集中营-F0");
            System.IO.Directory.CreateDirectory(d);
            System.IO.File.AppendAllText(System.IO.Path.Combine(d, "drag.log"), DateTime.Now.ToString("HH:mm:ss.fff") + "  " + m + Environment.NewLine);
        }
        catch { }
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

    private int _skip;

    private void RequestNextFrame() => FrameStep();

    private void FrameStep()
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
        _scale.ScaleY = breath * _pulse;
        _scale.ScaleX = (1 + (breath - 1) * 0.35) * (1 + (1 - _pulse) * 0.6);
        _move.Y = 2.6 * Math.Sin(_t * 1.15);

        // 气泡：淡入淡出 + 上浮 8px（不是硬出现）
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
        _bubbleMove.Y = 8 * (1 - Bubble.Opacity);

        Particles.Tick(dt);
        RequestNextFrame();
    }

    /// <summary>点一下：卡通式的压扁—回弹。</summary>
    private void ClickBounce()
    {
        Motion.Run(0.34, Motion.Linear, k => _pulse = 1 - 0.10 * Math.Sin(Math.PI * k), () => _pulse = 1);
    }

    private void ShowBubble(string text, double seconds = 2.8)
    {
        BubbleText.Text = text;
        _bubbleLeft = seconds;
    }

    private void SetParticles(int n)
    {
        _particles = n;
        if ((_cfg.PetBg ?? "glass") == "none" || !_cfg.ParticlesOn) n = 0;
        _effParticles = n;
        Particles.Seed(n);
        UpdateHud();
    }

    private void UpdateHud()
    {
        var l = Lang;
        var mode = _clickThrough ? I18n.T("hudClickOn", l) : I18n.T("hudClickOff", l);
        Hud.Text =
            $"{I18n.T("hudVersion", l)} F0.0.3-alpha（Avalonia / Skia）· {_petId}\n" +
            $"{I18n.T("hudStartup", l)} {Metrics.StartupMs:F0} ms   {I18n.T("hudMemory", l)} {Metrics.WorkingSetMb} MB\n" +
            $"{I18n.T("hudFps", l)} {Metrics.FpsAvg:F1} fps（{I18n.T("hudWorst", l)} {Metrics.FpsWorst:F1}）  {I18n.T("hudParticles", l)} {_effParticles}\n" +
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

        void Select(string header, bool on, Action run)
        {
            var mi = new MenuItem { Header = header, ToggleType = MenuItemToggleType.Radio, IsChecked = on };
            mi.Click += (_, _) => { run(); BuildMenu(); UpdateHud(); };
            menu.Items.Add(mi);
        }

        void Toggle(string header, bool on, Action<bool> set)
        {
            var mi = new MenuItem { Header = header, ToggleType = MenuItemToggleType.CheckBox, IsChecked = on };
            mi.Click += (_, _) =>
            {
                set(!on);
                _cfg.Save();
                BuildMenu();
                UpdateHud();
            };
            menu.Items.Add(mi);
        }

        var variant = _cfg.PetVariant ?? "form1";
        Select("状态1", variant == "form1", () => { _cfg.PetVariant = "form1"; _cfg.Save(); ApplyPet(_petId); });
        Select("状态2", variant == "form2", () => { _cfg.PetVariant = "form2"; _cfg.Save(); ApplyPet(_petId); });

        menu.Items.Add(new Separator());
        Toggle("电竞", variant == "esports", v =>
        {
            _cfg.PetVariant = v ? "esports" : "form1";
            _cfg.Save();
            ApplyPet(_petId);
        });
        Toggle("粒子", _cfg.ParticlesOn, v => { _cfg.ParticlesOn = v; SetParticles(_particles); });
        Toggle("音效", _cfg.SoundOn, v => { _cfg.SoundOn = v; });
        Toggle("碎碎念", _cfg.MutterOn, v => { _cfg.MutterOn = v; });

        menu.Items.Add(new Separator());
        Add("切换角色 / Switch pet", () =>
        {
            var list = PetAssets.PetIds;
            var idx = Array.IndexOf(list, _petId);
            ApplyPet(list[(idx + 1 + list.Length) % list.Length]);
        });
        Add(I18n.T("menuClick", l), () =>
        {
            _clickThrough = !_clickThrough;
            Glass.SetClickThrough(_hwnd, _clickThrough);
            Metrics.ClickThrough = _clickThrough;
        });

        menu.Items.Add(new Separator());
        Add("设置 / Settings", () => App.OpenSettings());
        Add("性能监控 / Monitor", () => App.OpenPerf());
        Add(I18n.T("menuQuit", l), () => Environment.Exit(0));

        Root.ContextMenu = menu;
        menu.Opened += (_, _) =>
            Dispatcher.UIThread.Post(() => StaggerMenu(menu), DispatcherPriority.Loaded);
    }

    /// <summary>菜单逐项入场（容器可能还没实例化，拿不到就安静跳过）。</summary>
    private static void StaggerMenu(ItemsControl menu)
    {
        if (!Motion.Enabled) return;
        try
        {
            var items = new List<Control>();
            for (int i = 0; i < menu.ItemCount; i++)
            {
                if (menu.ContainerFromIndex(i) is Control c) items.Add(c);
            }
            Motion.Stagger(items, 0.02, Motion.Fast, 6);
        }
        catch { }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_clickThrough) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        // 交给系统窗口拖动：原生平滑、无 DPI 换算、无相对坐标反馈抖动
        GlobalCursor.TryGet(out var sx, out var sy);
        try { BeginMoveDrag(e); } catch { }
        GlobalCursor.TryGet(out var ex, out var ey);
        if (Math.Abs(ex - sx) + Math.Abs(ey - sy) <= 4)
        {
            ClickBounce();
            if (_cfg.SoundOn) Sound.PlayClick(_petId);
            if (_cfg.MutterOn && _lines.Length > 0) ShowBubble(_lines[_rnd.Next(_lines.Length)]);
        }
        e.Handled = true;
    }
}
