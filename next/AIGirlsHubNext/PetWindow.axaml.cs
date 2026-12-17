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
    private readonly DispatcherTimer _mutterTimer = new() { Interval = TimeSpan.FromSeconds(60) };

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
        Title = I18n.T("appTitle", Lang) + " F0.0.5-alpha";
        Opened += OnOpened;
        Closing += (_, _) => Metrics.Write("closing");
        _hud.Tick += (_, _) => UpdateHud();
        _hud.Start();
        _hotkey.Tick += (_, _) => PollHotkey();
        _hotkey.Start();
        _mutterTimer.Tick += (_, _) => AutoMutter();
        _mutterTimer.Start();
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
            _effParticles = (glass && _cfg.GetPetParticles(_petId)) ? _particles : 0;
            GlassCard.Background = Avalonia.Media.SolidColorBrush.Parse(glass ? "#26FFFFFF" : "#00FFFFFF");
            GlassCard.BorderBrush = Avalonia.Media.SolidColorBrush.Parse(glass ? "#55FFFFFF" : "#00FFFFFF");
            GlassCard.BorderThickness = new Avalonia.Thickness(glass ? 1 : 0);
            ApplyPet(_petId);
            SetParticles(_effParticles);
            ApplyGlassMode();
            ApplyPersonal();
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


    /// <summary>只刷新大小/字体/节奏，不重载立绘（滑块拖动时用这个，避免卡顿）。</summary>
    public void ApplyPersonalOnly() => ApplyPersonal();

    /// <summary>每只角色的个性外观：大小、气泡字号/字体、自动碎碎念节奏。</summary>
    private void ApplyPersonal()
    {
        try
        {
            var f = Math.Clamp(_cfg.GetPetSize(_petId) / 340.0, 0.5, 2.3);
            Width = 360 * f;
            Height = 560 * f;

            var ts = _cfg.GetPetTextScale(_petId);
            BubbleText.FontSize = 13 * ts;
            BubbleText.MaxWidth = 230 * ts;
            var font = _cfg.GetPetMutterFont(_petId);
            if (!string.IsNullOrWhiteSpace(font))
            {
                try { BubbleText.FontFamily = new Avalonia.Media.FontFamily(font); } catch { }
            }
            else
            {
                BubbleText.ClearValue(TextBlock.FontFamilyProperty);
            }

            _mutterTimer.Stop();
            _mutterTimer.Interval = TimeSpan.FromSeconds(_cfg.GetPetMutterWait(_petId));
            _mutterTimer.Start();
        }
        catch { }
    }

    private string[] EnabledLines()
    {
        var off = _cfg.GetPetMutterOff(_petId);
        return _lines.Where(l => !off.Contains(l)).ToArray();
    }

    private void AutoMutter()
    {
        try
        {
            if (!_cfg.GetPetMutter(_petId)) return;
            var lines = EnabledLines();
            if (lines.Length == 0) return;
            ShowBubble(lines[_rnd.Next(lines.Length)], 4.5);
        }
        catch { }
    }

    /// <summary>性能告警（温度阈值）由 App 定时调用。</summary>
    public void ShowAlert(string message)
    {
        try
        {
            if (!_cfg.GetPetAlertOn(_petId)) return;
            ShowBubble(message, 5);
        }
        catch { }
    }

    private int VariantIndex => (_cfg.GetPetVariant(_petId) ?? "form1") switch { "form2" => 1, "esports" => 2, _ => 0 };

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
        if ((_cfg.PetBg ?? "glass") == "none" || !_cfg.GetPetParticles(_petId)) n = 0;
        _effParticles = n;
        Particles.Seed(n);
        UpdateHud();
    }

    private void UpdateHud()
    {
        var l = Lang;
        var mode = _clickThrough ? I18n.T("hudClickOn", l) : I18n.T("hudClickOff", l);
        Hud.Text =
            $"{I18n.T("hudVersion", l)} F0.0.5-alpha（Avalonia / Skia）· {_petId}\n" +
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

        Add("角色设置 / Pet settings", () =>
        {
            try { new PetSettingsWindow(_cfg, _petId).ShowDialog(this); }
            catch { }
        });
        Add("切换角色 / Switch pet", () =>
        {
            var list = PetAssets.PetIds;
            var idx = Array.IndexOf(list, _petId);
            ApplyPet(list[(idx + 1 + list.Length) % list.Length]);
            ApplyLook();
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
            if (_cfg.GetPetSound(_petId)) Sound.PlayClick(_petId, _cfg.GetPetSoundPick(_petId), _cfg.GetPetVolume(_petId));
            var enabled = EnabledLines();
            if (_cfg.GetPetMutter(_petId) && enabled.Length > 0) ShowBubble(enabled[_rnd.Next(enabled.Length)]);
        }
        e.Handled = true;
    }
}
