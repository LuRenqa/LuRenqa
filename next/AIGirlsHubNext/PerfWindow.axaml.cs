using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Threading;
using SkiaSharp;
using AIGirlsHubNext.Native;
using AIGirlsHubNext.Sensors;

namespace AIGirlsHubNext;

public partial class PerfWindow : Window
{
    private readonly SensorService _svc = App.SharedSensors;
    private readonly FpsMonitor _fps = new();
    private readonly SamplerStream _stream = new();
    private Sample? _last;
    private readonly CancellationTokenSource _cts = new();
    private readonly Recorder _rec = new();
    private readonly Dictionary<string, Card> _map = new();

    private readonly StackPanel _host;
    private readonly ComboBox _target;
    private readonly ComboBox _disk;
    private readonly TextBlock _sub;

    private double _peakPower;
    private long _prevRx, _prevTx;
    private PerformanceCounter? _diskRead, _diskWrite;

    private string? _lastReport;

    private static void Trace(string m)
    {
        if (Environment.GetEnvironmentVariable("F0_PERF_TRACE") != "1") return;
        try
        {
            var d = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AI娘集中营-F0");
            System.IO.Directory.CreateDirectory(d);
            System.IO.File.AppendAllText(System.IO.Path.Combine(d, "perf-trace.log"), DateTime.Now.ToString("HH:mm:ss.fff") + "  " + m + Environment.NewLine);
        }
        catch { }
    }

    public PerfWindow()
    {
        Trace("ctor-enter");
        InitializeComponent();
        Trace("xaml-loaded");
        Icon = Icons.Load();
        _glassFx = this.FindControl<GlassLayer>("GlassFx")!;
        _shell = this.FindControl<Border>("Shell")!;
        _veil = this.FindControl<Border>("Veil")!;
        _bgImage = this.FindControl<Avalonia.Controls.Image>("BgImage")!;
        Motion.PopIn(this);
        Specular.Attach(this, this.FindControl<Canvas>("SpecLayer")!, this.FindControl<Ellipse>("SpecBlob")!);
        _host = this.FindControl<StackPanel>("Cards")!;
        _target = this.FindControl<ComboBox>("TargetCombo")!;
        _disk = this.FindControl<ComboBox>("DiskCombo")!;
        _sub = this.FindControl<TextBlock>("SubText")!;

        this.FindControl<Button>("CloseBtn")!.Click += (_, _) => Motion.CloseAnimated(this);
        this.FindControl<Button>("MinBtn")!.Click += (_, _) => WindowState = WindowState.Minimized;
        this.FindControl<Button>("MaxBtn")!.Click += (_, _) => ToggleMax();
        this.FindControl<Button>("MiniBtn")!.Click += (_, _) => ToggleMini();
        this.FindControl<Button>("RefreshBtn")!.Click += (_, _) => PopulateTargets();
        this.FindControl<Button>("RecBtn")!.Click += (_, _) => StartRecording();
        this.FindControl<Button>("StopBtn")!.Click += (_, _) => StopRecording();
        this.FindControl<Button>("OpenBtn")!.Click += (_, _) => OpenLastReport();

        Opened += OnOpened;
        PropertyChanged += (_, e) => { if (e.Property == WindowStateProperty) AnimateChrome(); };
        PointerMoved += OnGlassPointer;
        PointerExited += (_, _) => { _glassFx.Pointer = null; };
        this.FindControl<Grid>("Header")!.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) BeginMoveDrag(e);
        };
        Trace("ctor-done");
        Closed += (_, _) =>
        {
            try { _feeder?.Stop(); } catch { }
            _cts.Cancel();
            _fps.Dispose();

            _diskRead?.Dispose();
            _diskWrite?.Dispose();
        };
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private IntPtr _perfHwnd;
    private Border _shell = null!;
    private Border _veil = null!;
    private Avalonia.Controls.Image _bgImage = null!;
    private GlassLayer _glassFx = null!;
    private DesktopFeeder? _feeder;

    private DesktopFeeder Feeder => _feeder ??= new DesktopFeeder(GlassFx, () => LensRect());

    /// <summary>折射开启 = 实时桌面液态玻璃（壁纸模式也一样，玻璃折射的是活的桌面）。</summary>
    private void UpdateGlass()
    {
        try
        {
            var cfg = App.Config;
            var on = cfg?.Refract == true;

            _glassFx.CornerRadius = _shell.CornerRadius;
            if (!on)
            {
                try { _feeder?.Stop(); } catch { }
                _glassFx.IsVisible = false;
                _glassFx.Source = null;
                _glassFx.FillImage = null;
                var ui0 = cfg?.UiBackground ?? "none";
                _bgImage.IsVisible = ui0 is not ("none" or "black" or "white");
                return;
            }

            var ui = cfg?.UiBackground ?? "none";
            var lv = cfg?.GlassLevel ?? "normal";
            _glassFx.Tint = Backdrop.TintColor(lv, cfg?.Glass ?? true);
            _glassFx.RefractionHeight = 46;
            _glassFx.RefractionAmount = 30;
            _glassFx.DepthEffect = 0.4;
            _glassFx.Dispersion = 0.75;
            _glassFx.HighlightOpacity = 0.9;
            _glassFx.HighlightWidth = 1.1;
            _glassFx.HighlightFalloff = 1.15;
            _glassFx.IsVisible = true;
            _glassFx.FillImage = null;
            _bgImage.IsVisible = false;
            _shell.Background = Avalonia.Media.Brushes.Transparent;
            _shell.BorderThickness = new Thickness(0);

            var hwnd = _perfHwnd;
            if (hwnd != IntPtr.Zero && !Feeder.Running) Feeder.Start(hwnd);
        }
        catch { }
    }

    private PixelRect? LensRect()
    {
        try
        {
            if (!IsVisible || _perfHwnd == IntPtr.Zero) return null;
            if (_shell.Bounds.Width < 8 || _shell.Bounds.Height < 8) return null;
            var p = _shell.PointToScreen(new Point(0, 0));
            var sc = RenderScaling <= 0 ? 1 : RenderScaling;
            return new PixelRect(p.X, p.Y,
                (int)Math.Round(_shell.Bounds.Width * sc),
                (int)Math.Round(_shell.Bounds.Height * sc));
        }
        catch { return null; }
    }

    private void OnGlassPointer(object? sender, Avalonia.Input.PointerEventArgs e)
    {
        if (_glassFx.IsVisible) _glassFx.Pointer = e.GetPosition(GlassFx);
    }

    private void ToggleMax()
    {
        if (WindowState == WindowState.Maximized) { WindowState = WindowState.Normal; Width = 880; Height = 980; }
        else WindowState = WindowState.Maximized;
    }

    /// <summary>最大化/还原时圆角与外边距补间（原来是硬切）。</summary>
    private void AnimateChrome()
    {
        var max = WindowState == WindowState.Maximized;
        var fromMargin = _shell.Margin;
        var fromRadius = _shell.CornerRadius;
        var toMargin = new Thickness(max ? 0 : 10);
        var toRadius = new CornerRadius(max ? 0 : 18);
        Motion.Run(Motion.Base, Motion.OutCubic, k =>
        {
            _shell.Margin = Motion.Lerp(fromMargin, toMargin, k);
            _shell.CornerRadius = Motion.Lerp(fromRadius, toRadius, k);
        });
    }

    private void ToggleMini()
    {
        var small = Width < 700;
        Width = small ? 880 : 480;
        Height = small ? 980 : 820;
        WindowState = WindowState.Normal;
    }

    private void OnOpened(object? sender, EventArgs e)
    {
        Trace("opened");
        try { Backdrop.Apply(_bgImage, _veil, App.Config?.UiBackground ?? "none", Shell, App.Config?.Glass ?? true, true, App.Config?.GlassLevel ?? "normal"); } catch { }
        UpdateGlass();
        try
        {
            var hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            _perfHwnd = hwnd;
            if (hwnd != IntPtr.Zero) { if (App.Config?.Glass ?? true) Glass.Apply(hwnd); else Glass.Disable(hwnd); }
        }
        catch { }


        PopulateTargets();
        PopulateDisks();
        BuildCards();
        NetDelta(); // 预热网络计数，避免首帧巨大数值

        _target.SelectionChanged += (_, _) =>
        {
            _fps.SetTarget(SelectedPid());
            if (_map.TryGetValue("fps", out var c)) c.Sub.Text = SelectedPid() > 0 ? "目标软件" : "当前界面";
        };
        _disk.SelectionChanged += (_, _) => HookDiskCounter();

        _fps.Start();
        _ = Task.Run(async () =>
        {
            while (!_cts.IsCancellationRequested)
            {
                try
                {
                    var ok = DiskSampler.TryRead(out var r, out var w);
                    if (ok) { _diskOk = true; _dr = r; _dw = w; }
                }
                catch { }
                try { await Task.Delay(2000, _cts.Token); } catch { break; }
            }
        });
        // LHM 初始化较慢（5-8s）：先跑 CIM 采样，LHM 好了再自动切过去
        _ = Loop();
    }

    private void EportsStyle()
    {
        _shell.Background = Avalonia.Media.SolidColorBrush.Parse("#FF0B1220");
        _shell.BorderBrush = Avalonia.Media.SolidColorBrush.Parse("#33E0FFFF");
        _shell.BorderThickness = new Avalonia.Thickness(1);
        Veil.Background = Avalonia.Media.SolidColorBrush.Parse("#00000000");
        _bgImage.IsVisible = false;
        try
        {
            var hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (hwnd != IntPtr.Zero) Glass.Disable(hwnd);
        }
        catch { }
    }

    private int SelectedPid() => _target.SelectedItem is TargetItem t ? t.Pid : 0;

    private void PopulateTargets()
    {
        var chosen = _target.SelectedIndex;
        var list = new List<TargetItem> { new() { Pid = 0, Name = "无（当前界面）" } };
        try
        {
            foreach (var p in Process.GetProcesses().Where(p => p.MainWindowHandle != IntPtr.Zero).OrderBy(p => p.ProcessName))
            {
                try { list.Add(new TargetItem { Pid = p.Id, Name = p.ProcessName }); } catch { }
            }
        }
        catch { }
        _target.Items.Clear();
        foreach (var it in list) _target.Items.Add(it);
        _target.SelectedIndex = chosen >= 0 && chosen < list.Count ? chosen : 0;
    }

    private void PopulateDisks()
    {
        _disk.Items.Clear();
        try
        {
            foreach (var d in System.IO.DriveInfo.GetDrives().Where(d => d.DriveType == System.IO.DriveType.Fixed))
                _disk.Items.Add(d.Name.TrimEnd('\\'));
        }
        catch { }
        if (_disk.ItemCount > 0) _disk.SelectedIndex = 0;
    }

    private void HookDiskCounter()
    {
        try
        {
            _diskRead?.Dispose();
            _diskWrite?.Dispose();
            var pick = (string?)_disk.SelectedItem ?? "C:";
            var tag = pick.Replace(":", ":");
            string inst = "_Total";
            try
            {
                var cat = new PerformanceCounterCategory("PhysicalDisk");
                inst = cat.GetInstanceNames().FirstOrDefault(n => n.EndsWith(tag, StringComparison.OrdinalIgnoreCase)) ?? "_Total";
            }
            catch { }
            _diskRead = new PerformanceCounter("PhysicalDisk", "Disk Read Bytes/sec", inst);
            _diskWrite = new PerformanceCounter("PhysicalDisk", "Disk Write Bytes/sec", inst);
            _diskRead.NextValue();
            _diskWrite.NextValue();
        }
        catch { _diskRead = null; _diskWrite = null; }
    }

    private void BuildCards()
    {
        AddCard("fps", "帧率", "当前界面", "#1D9E75");
        AddCard("cpu", "CPU", "", "#2E8AE6");
        AddCard("mem", "内存", "", "#5B8DEF");
        AddCard("displays", "显示器", "", "#8E6BD9");
        if (_map.TryGetValue("displays", out var dispCard))
        {
            dispCard.Line.IsVisible = false;
            dispCard.Value.FontSize = 26;
            dispCard.Value.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;
        }
        AddCard("disk", "磁盘", "", "#D9822B");
        AddCard("net", "网络", "", "#2AA198");
        AddCard("power", "功耗", "", "#E0533D");
    }

    private void AddCard(string key, string title, string sub, string color, int insertIndex = -1)
    {
        var line = new Sparkline { Height = 44, Max = 100, Stroke = Color.Parse(color) };
        var value = new TextBlock { FontSize = 16, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(Color.Parse("#16202E")), Text = "—" };
        var subText = new TextBlock { FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#5A6B80")), Text = sub };
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        header.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 13,
            Foreground = new SolidColorBrush(Color.Parse("#43536A")),
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
        });
        Grid.SetColumn(subText, 1);
        header.Children.Add(subText);

        var stack = new StackPanel { Spacing = 6, Margin = new Thickness(14, 10, 14, 10) };
        stack.Children.Add(header);
        stack.Children.Add(value);
        stack.Children.Add(line);

        var border = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#4DFFFFFF")),
            BorderBrush = new SolidColorBrush(Color.Parse("#26FFFFFF")),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Child = stack,
        };
        if (insertIndex >= 0 && insertIndex < _host.Children.Count) _host.Children.Insert(insertIndex, border);
        else _host.Children.Add(border);
        _map[key] = new Card(border, value, subText, line);

        // 卡片入场：淡入 + 上移 10px（GPU 卡片后建，自然错峰）
        if (Motion.Enabled)
        {
            var mv = new TranslateTransform(0, 10);
            border.RenderTransform = mv;
            border.Opacity = 0;
            Motion.Run(Motion.Base, Motion.OutCubic, k =>
            {
                border.Opacity = k;
                mv.Y = 10 * (1 - k);
            }, () => { border.Opacity = 1; border.RenderTransform = null; });
        }
    }

    private sealed record Card(Border Box, TextBlock Value, TextBlock Sub, Sparkline Line);

    private async Task Loop()
    {
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                var s = await Task.Run(() => _svc.Sample());
                PerfLog("sampled cpu=" + s.CpuLoad.ToString("F1"));
                var pid = SelectedPid();
                var targetFps = pid > 0 ? await _fps.MeasureAsync(_cts.Token) : -1;
                var ownFps = pid > 0 ? -1 : (int)Math.Round(Metrics.FpsAvg);
                var (rx, tx) = NetDelta();
                double dRead = 0, dWrite = 0;
                dRead = _dr; dWrite = _dw;
                await Dispatcher.UIThread.InvokeAsync(() => Apply(s, pid, targetFps, ownFps, dRead, dWrite, rx, tx));
                PerfLog("applied");
            }
            catch (Exception ex)
            {
                try
                {
                    var d = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AI娘集中营-F0");
                    System.IO.Directory.CreateDirectory(d);
                    System.IO.File.AppendAllText(System.IO.Path.Combine(d, "perf-error.log"), DateTime.Now.ToString("HH:mm:ss") + "  " + ex + Environment.NewLine);
                }
                catch { }
                await Dispatcher.UIThread.InvokeAsync(() => _sub.Text = "采样失败：" + ex.Message);
            }
            try { await Task.Delay(1000, _cts.Token); } catch { break; }
        }
    }

    private (long rx, long tx) NetDelta()
    {
        long rx = 0, tx = 0;
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                try { var st = ni.GetIPStatistics(); rx += st.BytesReceived; tx += st.BytesSent; } catch { }
            }
        }
        catch { }
        var dr = Math.Max(0, rx - _prevRx);
        var dt = Math.Max(0, tx - _prevTx);
        _prevRx = rx; _prevTx = tx;
        return (dr, dt);
    }

    private bool _diskOk;
    private double _dr, _dw;

    private void Apply(Sample s, int pid, int targetFps, int ownFps, double dRead, double dWrite, long rx, long tx)
    {
        _sub.Text = $"采样：{_svc.Mode} · {DateTime.Now:HH:mm:ss}" + (_rec.Running ? $" · 记录中 {_rec.Seconds}s" : "");

        if (_map.TryGetValue("fps", out var fpsCard))
        {
            var fps = pid > 0 ? targetFps : ownFps;
            fpsCard.Value.Text = fps > 0 ? $"{fps} 帧" : "—";
            fpsCard.Sub.Text = pid > 0 ? "目标软件" : "当前界面";
            fpsCard.Line.Push(Math.Clamp(fps, 0, 100));
        }

        if (_map.TryGetValue("cpu", out var cpu))
        {
            cpu.Value.Text = $"{s.CpuLoad:F0}%  {s.CpuTemp:F0}°C  {s.CpuPower:F1}W";
            cpu.Sub.Text = s.CpuName;
            cpu.Line.Push(Math.Clamp(s.CpuLoad, 0, 100));
        }

        for (int i = 0; i < s.GpuLoad.Length; i++)
        {
            var key = "gpu" + (i + 1);
            if (!_map.ContainsKey(key)) AddCard(key, $"GPU{i + 1}", "", "#8E6BD9", 2 + i);
            var g = _map[key];
            g.Value.Text = $"{s.GpuLoad[i]:F0}%  {s.GpuTemp[i]:F0}°C  {s.GpuPower[i]:F0}W";
            g.Sub.Text = i < s.GpuNames.Length ? s.GpuNames[i] : "";
            g.Line.Push(Math.Clamp(s.GpuLoad[i], 0, 100));
        }

        if (_map.TryGetValue("mem", out var mem))
        {
            mem.Value.Text = $"{s.MemUsedMb:F0} / {s.MemTotalMb:F0} MB  {s.MemPct:F0}%";
            mem.Line.Push(Math.Clamp(s.MemPct, 0, 100));
        }

        if (_map.TryGetValue("displays", out var disp))
        {
            try
            {
                var screens = Screens.All;
                var primary = Screens.Primary ?? screens.FirstOrDefault();
                disp.Value.Text = primary is null ? "—" : $"{primary.Bounds.Width}×{primary.Bounds.Height}";
                disp.Sub.Text = $"共 {screens.Count} 台";
                disp.Line.Push(Math.Min(100, screens.Count * 10));

            }
            catch { disp.Value.Text = "—"; }
        }

        if (_map.TryGetValue("disk", out var disk))
        {
            disk.Value.Text = _diskOk ? $"{Fmt(dRead)}/s ↓   {Fmt(dWrite)}/s ↑" : "计数不可用";
            disk.Sub.Text = (_disk.SelectedItem as string ?? "C:") + " 读写";
            disk.Line.Push(Math.Clamp((dRead + dWrite) / 1024 / 1024, 0, 100));
        }

        if (_map.TryGetValue("net", out var net))
            net.Value.Text = $"{Fmt(rx)}/s ↓   {Fmt(tx)}/s ↑";
            net.Line.Push(Math.Clamp((rx + tx) / 1024.0 / 1024.0, 0, 100));

        if (_map.TryGetValue("power", out var pow))
        {
            var gpuW = s.GpuPower.Length > 0 ? s.GpuPower.Sum() : 0;
            var total = s.CpuPower + gpuW;
            _peakPower = Math.Max(_peakPower, total);
            pow.Value.Text = $"合计 {total:F0} W（CPU {s.CpuPower:F0} + GPU {gpuW:F0}）";
            pow.Sub.Text = $"峰值 {_peakPower:F0} W";
            pow.Line.Push(Math.Clamp(total, 0, 400) / 4);
        }

        if (_rec.Running)
        {
            var fpsNow = pid > 0 ? targetFps : ownFps;
            var lowNow = pid > 0 ? 0 : (Metrics.FpsWorst == double.MaxValue ? 0 : Metrics.FpsWorst);
            _rec.Add(s, fpsNow, lowNow, dRead, dWrite, rx, tx);
        }
    }

    private static void PerfLog(string m)
    {
        if (Environment.GetEnvironmentVariable("F0_PERF_TRACE") != "1") return;
        try
        {
            var d = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AI娘集中营-F0");
            System.IO.Directory.CreateDirectory(d);
            System.IO.File.AppendAllText(System.IO.Path.Combine(d, "perf-trace.log"), DateTime.Now.ToString("HH:mm:ss.fff") + "  " + m + Environment.NewLine);
        }
        catch { }
    }

    private static string Fmt(double b) => b >= 1024 * 1024 ? $"{b / 1024 / 1024:F1} MB" : $"{b / 1024:F0} KB";

    private void StartRecording()
    {
        if (_rec.Running) return;
        _rec.Start();
    }

    private void StopRecording()
    {
        if (!_rec.Running) return;
        _rec.Stop();
        _lastReport = ReportWriter.Write(_rec);
        _sub.Text = "报告已保存";
    }

    private void OpenLastReport()
    {
        if (!string.IsNullOrEmpty(_lastReport) && System.IO.File.Exists(_lastReport))
        {
            try { Process.Start(new ProcessStartInfo(_lastReport) { UseShellExecute = true }); } catch { }
        }
    }
}

public sealed class TargetItem
{
    public int Pid { get; init; }
    public string Name { get; init; } = "";
    public override string ToString() => Pid <= 0 ? Name : $"{Name} ({Pid})";
}
