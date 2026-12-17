using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using AIGirlsHubNext.Core;
using AIGirlsHubNext.Sensors;

namespace AIGirlsHubNext;

/// <summary>专业模式：深色硬件检测界面（CPU-Z / GPU-Z / CrystalDiskInfo 风格）。</summary>
public sealed class ProWindow : Window
{
    private const string CBack = "#0A0F1A";
    private const string CPanel = "#111827";
    private const string CPanel2 = "#0F172A";
    private const string CLine = "#1F2937";
    private const string CText = "#E5EDF7";
    private const string CMuted = "#8A9BB3";
    private const string CAccent = "#39D5FF";
    private const string CAccent2 = "#F59E0B";
    private const string CGood = "#4ADE80";
    private const string CWarn = "#FBBF24";
    private const string CBad = "#F87171";

    private readonly ConfigStore _cfg;
    private int _tab; // 0 CPU 1 GPU 2 主板 3 内存 4 磁盘 5 显示器 6 键鼠
    private readonly Button[] _tabBtns = new Button[7];
    private readonly Panel _content = new StackPanel { Spacing = 14 };
    private StackPanel _livePane = new() { Spacing = 4 };
    private readonly TextBlock _status = new() { FontSize = 11, Foreground = Brushes.Gray };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private const int HistMax = 120;
    private readonly Dictionary<string, List<double>> _hist = new();
    private readonly Dictionary<string, Sparkline> _sumCharts = new();
    private readonly Dictionary<string, TextBlock> _sumVals = new();
    private readonly Dictionary<string, (TextBlock Val, Sparkline Chart, string Type)> _detailRows = new();
    private bool _gpuDetail, _memDetail;
    private double _inKps, _inCps, _inMps, _inWps;
    private StackPanel _cpuSummaryHost = new();
    private StackPanel _curveHost = new() { Spacing = 2 };
    private readonly Dictionary<string, TextBlock> _inputVals = new();
    private long _inKeys, _inClicks, _inWheel;
    private double _inMove;
    private readonly System.Diagnostics.Stopwatch _inClock = System.Diagnostics.Stopwatch.StartNew();
    private double _inLastSec;
    private StackPanel _detailHost = new() { Spacing = 2 };
    private string _detailSig = "";
    private bool _cpuDetail;
    private bool _cpuBuilt;
    private List<SensorReading> _sensors = new();
    private int _busy;
    private bool _firstLoad = true;
    private List<HardwareInfo.DiskInfo> _disks = new();
    private int _selectedDisk;
    private StackPanel? _diskDetail;
    private readonly ProRecorder _rec = new();
    private Button? _recBtn;
    private string _notify = "";
    private Task? _warmTask;
    private static ProWindow? _active;
    private static bool _exitHooked;

    public ProWindow() : this(App.Config ?? ConfigStore.Load()) { }

    public ProWindow(ConfigStore cfg)
    {
        _cfg = cfg;
        Title = "AI娘集中营 · 专业模式";
        Width = 1080;
        Height = 760;
        MinWidth = 900;
        MinHeight = 620;
        SystemDecorations = SystemDecorations.None;
        Background = new SolidColorBrush(Color.Parse(CBack));
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;

        var grid = new Grid { RowDefinitions = new RowDefinitions("48,*,26") };

        // 顶栏
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto"), Background = new SolidColorBrush(Color.Parse("#0D1524")) };
        header.PointerPressed += (_, e) => { if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) BeginMoveDrag(e); };

        var titleStack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(18, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        titleStack.Children.Add(new Border
        {
            Width = 8, Height = 22, CornerRadius = new CornerRadius(2),
            Background = new SolidColorBrush(Color.Parse(CAccent)),
        });
        titleStack.Children.Add(new TextBlock { Text = "AI娘集中营 · 专业模式", FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(Color.Parse(CText)), VerticalAlignment = VerticalAlignment.Center });
        titleStack.Children.Add(new TextBlock { Text = "HARDWARE INSPECTOR · 硬件检测", FontSize = 10, Foreground = new SolidColorBrush(Color.Parse(CAccent)), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(4, 0, 0, 5) });
        header.Children.Add(titleStack);

        var recBtn = new Button { Content = "开始记录", Height = 28, FontSize = 12, Margin = new Thickness(0, 0, 8, 0), Background = new SolidColorBrush(Color.Parse("#172033")), Foreground = new SolidColorBrush(Color.Parse(CText)) };
        recBtn.Click += (_, _) => { if (_rec.Running) StopRecording(); else StartRecording(); };
        _recBtn = recBtn;
        Grid.SetColumn(recBtn, 1);
        recBtn.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(recBtn);

        var refresh = new Button { Content = "刷新", Height = 28, FontSize = 12, Margin = new Thickness(0, 0, 8, 0), Background = new SolidColorBrush(Color.Parse("#172033")), Foreground = new SolidColorBrush(Color.Parse(CText)) };
        refresh.Click += async (_, _) =>
        {
            _firstLoad = true;
            HardwareInfo.InvalidateCache();
            try { await Task.Run(() => HardwareInfo.Warmup()); } catch { }
            BuildTab();
        };
        Grid.SetColumn(refresh, 2);
        refresh.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(refresh);

        var close = new Button { Content = "✕", Width = 40, Height = 28, FontSize = 13, Margin = new Thickness(0, 0, 12, 0), Background = new SolidColorBrush(Color.Parse("#172033")), Foreground = new SolidColorBrush(Color.Parse(CText)) };
        close.Click += (_, _) => Close();
        Grid.SetColumn(close, 3);
        close.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(close);
        grid.Children.Add(header);

        // 主体
        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("140,*") };
        Grid.SetRow(body, 1);
        grid.Children.Add(body);

        var side = new StackPanel { Background = new SolidColorBrush(Color.Parse("#0C1322")), Spacing = 4, Margin = new Thickness(0) };
        var tabs = new[] { "处理器 CPU", "显卡 GPU", "主板", "内存", "磁盘 SMART · 健康检测", "显示器", "键鼠" };
        for (int i = 0; i < 7; i++)
        {
            int idx = i;
            var b = MakeTabButton(tabs[i]);
            b.Click += (_, _) => { _tab = idx; HighlightTabs(); _firstLoad = true; BuildTab(); };
            _tabBtns[i] = b;
            side.Children.Add(b);
        }
        side.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.Parse(CLine)), Margin = new Thickness(12, 8) });
        var legend = new TextBlock
        {
            Text = "读取来源：\n· WMI / 注册表\n· LibreHardwareMonitor\n· nvidia-smi",
            FontSize = 10, Foreground = new SolidColorBrush(Color.Parse(CMuted)),
            Margin = new Thickness(16, 4), TextWrapping = TextWrapping.Wrap,
        };
        side.Children.Add(legend);
        body.Children.Add(side);

        var scroll = new ScrollViewer
        {
            Content = _content,
            Padding = new Thickness(18, 14, 18, 14),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        Grid.SetColumn(scroll, 1);
        body.Children.Add(scroll);

        // 状态栏
        _status.Margin = new Thickness(18, 0);
        _status.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetRow(_status, 2);
        grid.Children.Add(_status);

        Content = grid;

        if (int.TryParse(Environment.GetEnvironmentVariable("F0_PRO_TAB"), out var initTab)) _tab = Math.Clamp(initTab, 0, 6);
        if (Environment.GetEnvironmentVariable("F0_PRO_TOPMOST") == "1") Topmost = true;
        if (Environment.GetEnvironmentVariable("F0_PRO_CPU_DETAIL") == "1") _cpuDetail = true;
        if (Environment.GetEnvironmentVariable("F0_PRO_DETAIL") == "1") { _cpuDetail = _gpuDetail = _memDetail = true; }
        HighlightTabs();
        _warmTask = Task.Run(() => { try { HardwareInfo.Warmup(); } catch { } });
        _active = this;
        if (!_exitHooked)
        {
            _exitHooked = true;
            AppDomain.CurrentDomain.ProcessExit += (_, _) =>
            {
                try { _active?.SaveOnExit(); } catch { }
            };
        }
        Opened += async (_, _) =>
        {
            _content.Children.Add(new TextBlock { Text = "正在读取硬件信息…", FontSize = 13, Foreground = new SolidColorBrush(Color.Parse(CMuted)) });
            try { if (_warmTask is not null) await _warmTask; } catch { }
            BuildTab();
            if (Environment.GetEnvironmentVariable("F0_PRO_AUTOREC") == "1")
            {
                StartRecording();
                if (int.TryParse(Environment.GetEnvironmentVariable("F0_PRO_AUTOCLOSE"), out var closeSec) && closeSec > 0)
                    _ = Task.Delay(closeSec * 1000).ContinueWith(_ => Dispatcher.UIThread.Post(Close));
            }
            _timer.Tick += (_, _) => Tick();
            _timer.Start();
            InputMonitor.Install();
        };
        Closed += (_, _) =>
        {
            _timer.Stop();
            InputMonitor.Uninstall();
            try { if (_rec.Running) _rec.StopAndSave(); } catch { }
            if (ReferenceEquals(_active, this)) _active = null;
        };
    }

    private Button MakeTabButton(string text)
    {
        var b = new Button
        {
            Content = text,
            Height = 40,
            FontSize = 12.5,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(16, 0, 8, 0),
            Margin = new Thickness(8, 4, 8, 0),
            CornerRadius = new CornerRadius(8),
            Background = Brushes.Transparent,
            Foreground = new SolidColorBrush(Color.Parse(CMuted)),
            BorderThickness = new Thickness(0),
        };
        return b;
    }

    private void HighlightTabs()
    {
        for (int i = 0; i < _tabBtns.Length; i++)
        {
            _tabBtns[i].Background = i == _tab ? new SolidColorBrush(Color.Parse("#1B2A42")) : Brushes.Transparent;
            _tabBtns[i].Foreground = i == _tab ? new SolidColorBrush(Color.Parse(CAccent)) : new SolidColorBrush(Color.Parse(CMuted));
        }
    }

    // ── 刷新 ──────────────────────────────────────────────
    private void Tick()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        Task.Run(() =>
        {
            try
            {
                // 每次读取全部硬件（含磁盘），保证所有模块的曲线从进入专业模式就开始记录
                var list = App.SharedSensors.ReadSensors(false);
                Dispatcher.UIThread.Post(() =>
                {
                    _sensors = list;
                    RecordAll();
                    UpdateLive(false);
                    if (_rec.Running && DateTime.Now - _rec.StartedAt >= ProRecorder.Limit) StopRecording();
                    StatusMenu();
                    Interlocked.Exchange(ref _busy, 0);
                });
            }
            catch
            {
                Interlocked.Exchange(ref _busy, 0);
            }
        });
    }

    private void StatusMenu()
    {
        var mode = App.SharedSensors.Mode;
        var recTxt = _rec.Running
            ? "   ·   记录中 " + (DateTime.Now - _rec.StartedAt).ToString(@"hh\:mm\:ss") + " / 02:00:00"
            : "";
        var note = _notify.Length > 0 ? "   ·   " + _notify : "";
        _status.Text = "传感器数据源：" + mode + "   ·   每 1 秒刷新   ·   专业模式下已禁用透明背景 / 折射 / 高斯模糊" + recTxt + note;
    }

    private void StartRecording()
    {
        if (_rec.Running) return;
        try
        {
            var (mem, mods) = HardwareInfo.MemoryStatic();
            var ctx = new ProRecordContext
            {
                StartedAt = DateTime.Now,
                Cpu = HardwareInfo.CpuStatic(),
                Gpus = HardwareInfo.Gpus(),
                Board = HardwareInfo.MainboardStatic(),
                MemoryInfo = mem,
                MemoryModules = mods,
                Disks = HardwareInfo.Disks(),
                Display = HardwareInfo.DisplayStatic(),
                SensorSource = App.SharedSensors.Mode,
            };
            try
            {
                var primary = Screens.Primary;
                if (primary is not null)
                {
                    ctx.Display["主屏分辨率"] = primary.Bounds.Width + " × " + primary.Bounds.Height;
                    ctx.Display["工作区"] = primary.WorkingArea.Width + " × " + primary.WorkingArea.Height;
                    ctx.Display["缩放比例"] = (primary.Scaling * 100).ToString("0") + " %";
                }
            }
            catch { }
            _rec.Start(ctx);
            _notify = "";
            if (_recBtn is not null) _recBtn.Content = "停止记录";
            StatusMenu();
        }
        catch { }
    }

    private void StopRecording()
    {
        if (!_rec.Running) return;
        try
        {
            var path = _rec.StopAndSave();
            _notify = "报告已保存：" + System.IO.Path.GetFileName(path);
        }
        catch (Exception ex)
        {
            _notify = "保存失败：" + ex.Message;
        }
        if (_recBtn is not null) _recBtn.Content = "开始记录";
        StatusMenu();
    }

    private void SaveOnExit()
    {
        if (!_rec.Running) return;
        try { _rec.StopAndSave(); } catch { }
    }

    private void BuildTab()
    {
        _content.Children.Clear();
        _livePane = new StackPanel { Spacing = 4 };
        _cpuBuilt = false;
        _curveHost = new StackPanel { Spacing = 2 };
        _sumCharts.Clear();
        _sumVals.Clear();
        _detailRows.Clear();
        _detailSig = "";
        try
        {
            switch (_tab)
            {
                case 0: BuildCpu(); break;
                case 1: BuildGpu(); break;
                case 2: BuildBoard(); break;
                case 3: BuildMemory(); break;
                case 4: BuildDisk(); break;
                case 5: BuildDisplay(); break;
                default: BuildInput(); break;
            }
        }
        catch (Exception ex)
        {
            _content.Children.Add(InfoCard("错误", new Dictionary<string, string> { ["读取失败"] = ex.Message }, CAccent2));
        }
        UpdateLive(false);
        StatusMenu();
    }

    // ── UI 构件 ──────────────────────────────────────────
    private Border Card(string title, Control body, string accent = CAccent)
    {
        var panel = new StackPanel { Spacing = 8 };
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        head.Children.Add(new Border { Width = 4, Height = 14, Background = new SolidColorBrush(Color.Parse(accent)), CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center });
        head.Children.Add(new TextBlock { Text = title, FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(Color.Parse(CText)) });
        panel.Children.Add(head);
        panel.Children.Add(body);
        return new Border
        {
            Background = new SolidColorBrush(Color.Parse(CPanel)),
            BorderBrush = new SolidColorBrush(Color.Parse(CLine)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(16, 12, 16, 14),
            Child = panel,
        };
    }

    private static Border InfoCard(string title, Dictionary<string, string> rows, string accent)
    {
        var panel = new StackPanel { Spacing = 8 };
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        head.Children.Add(new Border { Width = 4, Height = 14, Background = new SolidColorBrush(Color.Parse(accent)), CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center });
        head.Children.Add(new TextBlock { Text = title, FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(Color.Parse(CText)) });
        panel.Children.Add(head);
        panel.Children.Add(KeyGrid(rows));
        return new Border
        {
            Background = new SolidColorBrush(Color.Parse(CPanel)),
            BorderBrush = new SolidColorBrush(Color.Parse(CLine)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(16, 12, 16, 14),
            Child = panel,
        };
    }

    private static Grid KeyGrid(Dictionary<string, string> rows)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("170,*") };
        int r = 0;
        foreach (var kv in rows)
        {
            g.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var lbl = new TextBlock { Text = kv.Key, FontSize = 12, Foreground = new SolidColorBrush(Color.Parse(CMuted)), Margin = new Thickness(0, 3, 0, 3) };
            var val = new TextBlock { Text = kv.Value, FontSize = 12.5, Foreground = new SolidColorBrush(Color.Parse(CText)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 3) };
            Grid.SetRow(lbl, r); Grid.SetColumn(lbl, 0);
            Grid.SetRow(val, r); Grid.SetColumn(val, 1);
            g.Children.Add(lbl); g.Children.Add(val);
            r++;
        }
        return g;
    }

    private Border LiveCard(string title)
    {
        return Card(title, _livePane, CAccent2);
    }

    // ── CPU ──────────────────────────────────────────────
    private void BuildCpu()
    {
        _content.Children.Add(InfoCard("处理器信息", HardwareInfo.CpuStatic(), CAccent));

        // 实时状态卡片（带「详细」按钮）
        _cpuSummaryHost = new StackPanel { Spacing = 10 };
        _detailHost = new StackPanel { Spacing = 2 };
        var liveBody = new StackPanel { Spacing = 10 };
        _livePane = liveBody;
        _cpuBuilt = true;

        // 2×2 关键指标曲线
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), RowDefinitions = new RowDefinitions("Auto,Auto") };
        void AddStat(int row, int col, string key, string title, string unit, string color, double min, double max)
        {
            var panel = new StackPanel { Spacing = 2, Margin = new Thickness(col == 0 ? 0 : 6, row == 0 ? 0 : 6, col == 0 ? 6 : 0, 0) };
            var head = new DockPanel();
            var label = new TextBlock { Text = title, FontSize = 12, Foreground = new SolidColorBrush(Color.Parse(CMuted)) };
            var val = new TextBlock { Text = "—", FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(Color.Parse(color)), HorizontalAlignment = HorizontalAlignment.Right };
            DockPanel.SetDock(label, Dock.Left);
            head.Children.Add(label);
            head.Children.Add(val);
            panel.Children.Add(head);
            var chart = new Sparkline { Height = 62, Stroke = Color.Parse(color), Min = min, Max = max };
            panel.Children.Add(chart);
            Grid.SetRow(panel, row);
            Grid.SetColumn(panel, col);
            grid.Children.Add(panel);
            _sumCharts[key] = chart;
            _sumVals[key] = val;
        }
        AddStat(0, 0, "sum:temp", "温度", "°C", "#F59E0B", 20, 100);
        AddStat(0, 1, "sum:power", "功耗", "W", "#F87171", 0, 200);
        AddStat(1, 0, "sum:load", "占用", "%", CAccent, 0, 100);
        AddStat(1, 1, "sum:freq", "频率", "GHz", CGood, 0, 6);
        _cpuSummaryHost.Children.Add(grid);

        // 详细 / 收起
        var detailBtn = new Button
        {
            Content = _cpuDetail ? "收起详细" : "详细",
            Height = 26, FontSize = 12, Padding = new Thickness(14, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            Background = new SolidColorBrush(Color.Parse("#172033")),
            Foreground = new SolidColorBrush(Color.Parse(_cpuDetail ? CAccent : CText)),
        };
        detailBtn.Click += (_, _) => { _cpuDetail = !_cpuDetail; _cpuBuilt = false; _detailRows.Clear(); _detailSig = ""; BuildCpuTabRefresh(); };
        _cpuSummaryHost.Children.Add(detailBtn);
        _cpuSummaryHost.Children.Add(_detailHost);

        liveBody.Children.Add(_cpuSummaryHost);
        _content.Children.Add(Card("实时状态（LibreHardwareMonitor）", liveBody, CAccent2));
    }

    /// <summary>仅重建 CPU 页（切换「详细」时用，保留历史曲线）。</summary>
    private void BuildCpuTabRefresh()
    {
        if (_tab != 0) return;
        BuildTab();
    }

    // ── GPU ──────────────────────────────────────────────
    private void BuildGpu()
    {
        var gpus = HardwareInfo.Gpus();
        if (gpus.Count == 0)
            _content.Children.Add(InfoCard("显卡", new Dictionary<string, string> { ["状态"] = "未检测到显卡" }, CAccent2));
        for (int i = 0; i < gpus.Count; i++)
            _content.Children.Add(InfoCard(gpus.Count > 1 ? "显卡 #" + (i + 1) : "显卡信息", gpus[i], CAccent));

        var body = new StackPanel { Spacing = 8 };
        _livePane = body;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), RowDefinitions = new RowDefinitions("Auto,Auto") };
        AddChartCell(grid, 0, 0, "gpu:temp", "核心温度", "#F59E0B");
        AddChartCell(grid, 0, 1, "gpu:power", "显卡功耗", "#F87171");
        AddChartCell(grid, 1, 0, "gpu:load", "占用率", CAccent);
        AddChartCell(grid, 1, 1, "gpu:vram", "显存使用", CGood);
        body.Children.Add(grid);
        var detailBtn = new Button
        {
            Content = _gpuDetail ? "收起详细" : "详细",
            Height = 26, FontSize = 12, Padding = new Thickness(14, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            Background = new SolidColorBrush(Color.Parse("#172033")),
            Foreground = new SolidColorBrush(Color.Parse(_gpuDetail ? CAccent : CText)),
        };
        detailBtn.Click += (_, _) => { _gpuDetail = !_gpuDetail; _detailSig = ""; _detailRows.Clear(); BuildTab(); };
        body.Children.Add(detailBtn);
        _curveHost = new StackPanel { Spacing = 2 };
        if (_gpuDetail)
        {
            body.Children.Add(new TextBlock { Text = "全部 GPU 传感器曲线", FontSize = 12, Foreground = new SolidColorBrush(Color.Parse(CAccent)), Margin = new Thickness(0, 6, 0, 2) });
            body.Children.Add(_curveHost);
        }
        _content.Children.Add(Card("实时状态 / 传感器", body, CAccent2));
    }

    // ── 主板 ─────────────────────────────────────────────
    private void BuildBoard()
    {
        _content.Children.Add(InfoCard("主板 / BIOS", HardwareInfo.MainboardStatic(), CAccent));
        var body = new StackPanel { Spacing = 6 };
        _livePane = body;
        body.Children.Add(new TextBlock { Text = "主板传感器曲线（温度 / 电压 / 风扇等）", FontSize = 12, Foreground = new SolidColorBrush(Color.Parse(CAccent)), Margin = new Thickness(0, 2, 0, 2) });
        _curveHost = new StackPanel { Spacing = 2 };
        body.Children.Add(_curveHost);
        _content.Children.Add(Card("实时传感器（主板）", body, CAccent2));
    }

    // ── 内存 ─────────────────────────────────────────────
    private void BuildMemory()
    {
        var (mem, mods) = HardwareInfo.MemoryStatic();
        _content.Children.Add(InfoCard("内存概况", mem, CAccent2));
        for (int i = 0; i < mods.Count; i++)
        {
            var title = "内存条 #" + (i + 1) + (mods[i].TryGetValue("插槽", out var slot) ? " · " + slot : "");
            var dict = mods[i].Where(x => x.Key != "插槽").ToDictionary(x => x.Key, x => x.Value);
            _content.Children.Add(InfoCard(title, dict, CAccent));
        }

        var body = new StackPanel { Spacing = 8 };
        _livePane = body;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), RowDefinitions = new RowDefinitions("Auto,Auto") };
        AddChartCell(grid, 0, 0, "mem:pct", "内存占用", CAccent);
        AddChartCell(grid, 0, 1, "mem:used", "已用内存", "#F59E0B");
        AddChartCell(grid, 1, 0, "mem:avail", "可用内存", CGood);
        body.Children.Add(grid);
        var detailBtn = new Button
        {
            Content = _memDetail ? "收起详细" : "详细",
            Height = 26, FontSize = 12, Padding = new Thickness(14, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            Background = new SolidColorBrush(Color.Parse("#172033")),
            Foreground = new SolidColorBrush(Color.Parse(_memDetail ? CAccent : CText)),
        };
        detailBtn.Click += (_, _) => { _memDetail = !_memDetail; _detailSig = ""; _detailRows.Clear(); BuildTab(); };
        body.Children.Add(detailBtn);
        _curveHost = new StackPanel { Spacing = 2 };
        if (_memDetail)
        {
            body.Children.Add(new TextBlock { Text = "内存传感器曲线", FontSize = 12, Foreground = new SolidColorBrush(Color.Parse(CAccent)), Margin = new Thickness(0, 6, 0, 2) });
            body.Children.Add(_curveHost);
        }
        _content.Children.Add(Card("实时状态", body, CAccent2));
    }

    private void AddChartCell(Grid grid, int row, int col, string key, string title, string color)
    {
        var panel = new StackPanel { Spacing = 2, Margin = new Thickness(col == 0 ? 0 : 6, row == 0 ? 0 : 6, col == 0 ? 6 : 0, 0) };
        var head = new DockPanel();
        var label = new TextBlock { Text = title, FontSize = 12, Foreground = new SolidColorBrush(Color.Parse(CMuted)) };
        var val = new TextBlock { Text = "—", FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(Color.Parse(color)), HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(label, Dock.Left);
        head.Children.Add(label);
        head.Children.Add(val);
        panel.Children.Add(head);
        var chart = new Sparkline { Height = 62, Stroke = Color.Parse(color) };
        panel.Children.Add(chart);
        Grid.SetRow(panel, row);
        Grid.SetColumn(panel, col);
        grid.Children.Add(panel);
        _sumCharts[key] = chart;
        _sumVals[key] = val;
    }

    // ── 磁盘 ─────────────────────────────────────────────
    private void BuildDisk()
    {
        _disks = HardwareInfo.Disks();
        if (_disks.Count == 0)
        {
            _content.Children.Add(InfoCard("磁盘", new Dictionary<string, string> { ["状态"] = "未检测到物理磁盘" }, CAccent2));
            _diskDetail = null;
            return;
        }
        if (_selectedDisk >= _disks.Count) _selectedDisk = 0;

        // 磁盘列表
        var table = new StackPanel { Spacing = 4 };
        // 表头
        var head = DiskRowGrid("状态", "温度", "容量", "型号", "接口", "序列号", true);
        table.Children.Add(head);
        for (int i = 0; i < _disks.Count; i++)
        {
            int idx = i;
            var d = _disks[i];
            var row = DiskRowGrid(
                d.Health,
                DiskTemp(d) > 0 ? DiskTemp(d).ToString("0") + "°C" : "—",
                HardwareInfo.FmtBytes(d.SizeBytes),
                d.Model,
                string.IsNullOrEmpty(d.BusType) ? d.Interface : d.BusType,
                d.Serial);
            row.Background = idx == _selectedDisk ? new SolidColorBrush(Color.Parse("#17263E")) : Brushes.Transparent;
            row.PointerPressed += (_, _) => { _selectedDisk = idx; BuildTab(); };
            table.Children.Add(row);
        }
        _content.Children.Add(Card("物理磁盘（点击查看详情）", table, CAccent));

        // 详情
        _diskDetail = new StackPanel { Spacing = 4 };
        _content.Children.Add(Card("磁盘详情 · S.M.A.R.T. / 可靠性", _diskDetail, CAccent2));

        var curveBody = new StackPanel { Spacing = 6 };
        curveBody.Children.Add(new TextBlock { Text = "选中磁盘的实时曲线（温度 / 寿命 / 累计读写等）", FontSize = 12, Foreground = new SolidColorBrush(Color.Parse(CAccent)) });
        _curveHost = new StackPanel { Spacing = 2 };
        curveBody.Children.Add(_curveHost);
        _content.Children.Add(Card("磁盘实时曲线", curveBody, CAccent2));
        FillDiskDetail();
    }

    private static Grid DiskRowGrid(string status, string temp, string size, string model, string bus, string serial, bool header = false)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("90,70,90,*,90,*"), Height = 30 };
        var color = header ? CMuted : CText;
        var sizeF = header ? 11 : 12;
        var vals = new[] { status, temp, size, model, bus, serial };
        for (int c = 0; c < vals.Length; c++)
        {
            var tb = new TextBlock
            {
                Text = vals[c], FontSize = sizeF, Foreground = new SolidColorBrush(Color.Parse(color)),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 6, 0),
            };
            if (!header && c == 0)
            {
                tb.Foreground = new SolidColorBrush(Color.Parse(status == "健康" ? CGood : status == "警告" ? CWarn : status == "不健康" ? CBad : CMuted));
                tb.FontWeight = FontWeight.SemiBold;
            }
            Grid.SetColumn(tb, c);
            g.Children.Add(tb);
        }
        if (!header)
            g.Background = new SolidColorBrush(Color.Parse("#0E1627"));
        return g;
    }

    private static double FindSensor(List<SensorReading> list, string name, double fallback = -1)
    {
        foreach (var s in list)
        {
            if (s.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && s.Value >= 0) return s.Value;
        }
        return fallback;
    }

    private static double FindSensorContain(List<SensorReading> list, string part, double fallback = -1)
    {
        foreach (var s in list)
        {
            if (s.Name.Contains(part, StringComparison.OrdinalIgnoreCase) && s.Value >= 0) return s.Value;
        }
        return fallback;
    }

    private List<SensorReading> DiskSensors(HardwareInfo.DiskInfo d)
    {
        var all = _sensors.Where(s => s.HardwareType.Contains("Storage", StringComparison.OrdinalIgnoreCase)).ToList();
        if (all.Count == 0) return all;
        var model = (d.Model ?? "").Trim();
        if (string.IsNullOrEmpty(model)) return all;
        var first = model.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
        var exact = all.Where(s => s.Hardware.Equals(model, StringComparison.OrdinalIgnoreCase)
                                   || (first.Length >= 4 && s.Hardware.Contains(first, StringComparison.OrdinalIgnoreCase))).ToList();
        return exact.Count > 0 ? exact : all;
    }

    private double DiskTemp(HardwareInfo.DiskInfo d)
    {
        if (d.TempC > 0) return d.TempC;
        return FindSensor(DiskSensors(d), "Temperature");
    }

    private void FillDiskDetail()
    {
        if (_diskDetail is null || _selectedDisk < 0 || _selectedDisk >= _disks.Count) return;
        var d = _disks[_selectedDisk];
        var sensors = DiskSensors(d);
        var tempS = DiskTemp(d);
        var hours = d.PowerOnHours >= 0 ? d.PowerOnHours : FindSensor(sensors, "Power On Hours", FindSensorContain(sensors, "PowerOn"));
        var life = FindSensor(sensors, "Life");
        var wear = d.Wear >= 0 ? d.Wear : -1;
        var readErr = d.ReadErrors >= 0 ? d.ReadErrors : FindSensorContain(sensors, "Read Error");
        var writeErr = d.WriteErrors >= 0 ? d.WriteErrors : FindSensorContain(sensors, "Write Error");
        var dataRead = FindSensor(sensors, "Data Read");
        var dataWritten = FindSensor(sensors, "Data Written");

        _diskDetail.Children.Clear();
        var rows = new Dictionary<string, string>
        {
            ["型号"] = d.Model,
            ["容量"] = HardwareInfo.FmtBytes(d.SizeBytes),
            ["接口 / 总线"] = string.IsNullOrEmpty(d.BusType) ? d.Interface : d.BusType,
            ["固件"] = d.Firmware,
            ["序列号"] = d.Serial,
            ["介质类型"] = d.MediaType,
            ["健康状态"] = d.Health,
            ["温度"] = tempS > 0 ? tempS.ToString("0") + " °C" : "—（需要管理员 / 驱动支持）",
            ["通电时间"] = hours >= 0 ? hours.ToString("0") + " 小时" : "—",
            ["剩余寿命"] = life >= 0 ? life.ToString("0") + " %"
                : (wear >= 0 ? (wear <= 100 ? (100 - wear).ToString("0") + " %" : wear.ToString("0") + " %") : "—"),
            ["读取错误"] = readErr >= 0 ? readErr.ToString("0") : "—",
            ["写入错误"] = writeErr >= 0 ? writeErr.ToString("0") : "—",
            ["累计读取"] = dataRead >= 0 ? dataRead.ToString("0.0") + " GB" : "—",
            ["累计写入"] = dataWritten >= 0 ? dataWritten.ToString("0.0") + " GB" : "—",
            ["转速"] = d.SpindleRpm > 0 ? d.SpindleRpm.ToString("0") + " RPM" : "—",
        };
        _diskDetail.Children.Add(KeyGrid(rows));
        var sensorHost = new StackPanel { Spacing = 2, Margin = new Thickness(0, 6, 0, 0) };
        var diskSensors = sensors.GroupBy(s => s.Name).Select(g => g.First()).Take(30).ToList();
        if (diskSensors.Count > 0)
        {
            sensorHost.Children.Add(new TextBlock { Text = "传感器读数（LibreHardwareMonitor / Storage）", FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse(CAccent)) });
            foreach (var s in diskSensors)
                sensorHost.Children.Add(LiveRow(TranslateSensorName(s.Name), FormatSensor(s)));
        }
        else
        {
            sensorHost.Children.Add(new TextBlock { Text = "未读到该磁盘的额外传感器（温度/寿命通常需要管理员权限）", FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse(CMuted)) });
        }
        _diskDetail.Children.Add(sensorHost);
    }

    private void UpdateLive(bool record = false)
    {
        switch (_tab)
        {
            case 4: FillDiskDetail(); UpdateDiskCurves(record); return;
            case 0: UpdateCpuLive(record); return;
            case 1: UpdateGpuLive(record); return;
            case 2: UpdateBoardLive(record); return;
            case 3: UpdateMemoryLive(record); return;
            case 5: UpdateDisplayLive(record); return;
            case 6: UpdateInputLive(record); return;
        }
    }

    private static (double mn, double mx) TightRange(List<double> data)
    {
        if (data.Count == 0) return (0, 1);
        var lo = data.Min(); var hi = data.Max();
        var span = hi - lo;
        double pad;
        if (span < 1e-9) pad = Math.Max(Math.Abs(hi) * 0.02, 0.5);
        else pad = Math.Max(span * 0.15, Math.Max(Math.Abs(hi) * 0.002, 0.02));
        return (lo - pad, hi + pad);
    }

    private static void SetTight(Sparkline chart, List<double> data)
    {
        if (data.Count == 0) { chart.Set(data, 0, 1); return; }
        var (mn, mx) = TightRange(data);
        chart.Set(data, mn, mx);
    }

    private void UpdateChartStat(string key, string fmt, double? fixedMin = null, double? fixedMax = null)
    {
        var data = Snapshot(key);
        if (_sumCharts.TryGetValue(key, out var chart)) SetTight(chart, data);
        if (_sumVals.TryGetValue(key, out var val))
            val.Text = data.Count > 0 ? data[^1].ToString(fmt) : "—";
    }

    private void UpdateGpuLive(bool record)
    {
        UpdateChartStat("gpu:temp", "0.0 °C");
        UpdateChartStat("gpu:power", "0.0 W");
        UpdateChartStat("gpu:load", "0.0' %'");
        UpdateChartStat("gpu:vram", "0.00 GB");
        if (_gpuDetail) UpdateSensorCurveRows(_curveHost, "gpu:", "Gpu");
    }

    private void UpdateBoardLive(bool record)
    {
        UpdateSensorCurveRows(_curveHost, "mb:", "Motherboard");
    }

    private void UpdateMemoryLive(bool record)
    {
        UpdateChartStat("mem:pct", "0.0' %'");
        UpdateChartStat("mem:used", "0.0 GB");
        UpdateChartStat("mem:avail", "0.0 GB");
        if (_memDetail) UpdateSensorCurveRows(_curveHost, "mem:", "Memory");
    }

    /// <summary>通用传感器曲线列表（按类型分组，每项数值 + 小曲线）。</summary>
    private void UpdateSensorCurveRows(StackPanel host, string prefix, string hwKeyword)
    {
        var list = _sensors.Where(s => s.HardwareType.Contains(hwKeyword, StringComparison.OrdinalIgnoreCase)).ToList();
        var readings = list.GroupBy(s => s.Hardware + "|" + s.SensorType + "|" + s.Name)
            .Select(g => (g.First().Hardware, g.First().SensorType, g.First().Name, g.First().Value)).ToList();
        UpdateCurveRowsFromReadings(host, prefix, readings, false);
    }

    private void UpdateDiskCurves(bool record)
    {
        if (_selectedDisk < 0 || _selectedDisk >= _disks.Count) return;
        var d = _disks[_selectedDisk];
        var sensors = DiskSensors(d);
        var readings = sensors.GroupBy(s => s.Hardware + "|" + s.SensorType + "|" + s.Name)
            .Select(g => (g.First().Hardware, g.First().SensorType, g.First().Name, g.First().Value)).ToList();
        UpdateCurveRowsFromReadings(_curveHost, "disk:", readings, true);
    }

    private void UpdateCurveRowsFromReadings(StackPanel host, string prefix, List<(string Hardware, string SensorType, string Name, double Value)> readings, bool includeHardware)
    {
        string KeyOf((string Hardware, string SensorType, string Name, double Value) r)
            => prefix + (includeHardware ? r.Hardware + "|" : "") + r.SensorType + "|" + r.Name;

        var sig = string.Join(";", readings.Select(r => KeyOf(r)).OrderBy(x => x));
        if (sig != _detailSig)
        {
            _detailSig = sig;
            host.Children.Clear();
            _detailRows.Clear();
            if (readings.Count == 0)
            {
                host.Children.Add(new TextBlock { Text = "未读到该硬件的实时传感器（LibreHardwareMonitor 不支持或驱动未加载）", FontSize = 12, Foreground = new SolidColorBrush(Color.Parse(CMuted)), Margin = new Thickness(0, 4) });
            }
            foreach (var g in readings.GroupBy(r => r.SensorType).OrderBy(g => TypeOrder(g.Key)))
            {
                host.Children.Add(new TextBlock
                {
                    Text = TypeTitle(g.Key), FontSize = 12, FontWeight = FontWeight.SemiBold,
                    Foreground = new SolidColorBrush(Color.Parse(CAccent)), Margin = new Thickness(0, 8, 0, 2),
                });
                foreach (var r in g.OrderBy(x => x.Name))
                {
                    var row = new Grid { ColumnDefinitions = new ColumnDefinitions("260,80,*"), Height = 30 };
                    var name = new TextBlock { Text = TranslateSensorName(r.Name), FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse(CText)), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                    var val = new TextBlock { Text = FormatSensor(new SensorReading { SensorType = r.SensorType, Value = r.Value }), FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse(CText)), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 6, 0) };
                    var chart = new Sparkline { Height = 22, Stroke = Color.Parse(TypeColor(r.SensorType)), VerticalAlignment = VerticalAlignment.Center };
                    Grid.SetColumn(val, 1);
                    Grid.SetColumn(chart, 2);
                    row.Children.Add(name); row.Children.Add(val); row.Children.Add(chart);
                    host.Children.Add(row);
                    _detailRows[KeyOf(r)] = (val, chart, r.SensorType);
                }
            }
        }

        foreach (var kv in _detailRows)
        {
            var hist = Snapshot(kv.Key);
            SetTight(kv.Value.Chart, hist);
            if (hist.Count > 0)
                kv.Value.Val.Text = FormatSensor(new SensorReading { SensorType = kv.Value.Type, Value = hist[^1] });
        }
    }

    /// <summary>每秒记录所有模块历史（进入专业模式即开始，切换页签不会丢曲线）。</summary>
    private void RecordAll()
    {
        var vals = new Dictionary<string, double>();
        var metas = new Dictionary<string, ProSeriesMeta>();
        void Put(string key, string label, string cat, string group, double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return;
            vals[key] = v;
            metas[key] = new ProSeriesMeta { Label = label, Category = cat, Group = group };
        }

        // 显示器：桌宠帧率
        var fps = Metrics.FpsAvg;
        if (fps > 0)
        {
            AppendHist("disp:fps", fps);
            AppendHist("disp:frame", 1000.0 / fps);
            Put("disp:fps", "实时帧率 (FPS)", "显示器", "帧率", fps);
            Put("disp:frame", "帧时间 (ms)", "显示器", "帧率", 1000.0 / fps);
        }

        RecordInputRates();
        Put("in:kps", "按键 / 秒", "键鼠", "输入速率", _inKps);
        Put("in:cps", "点击 / 秒", "键鼠", "输入速率", _inCps);
        Put("in:mps", "鼠标移动 (px/秒)", "键鼠", "输入速率", _inMps);
        Put("in:wps", "滚轮 / 秒", "键鼠", "输入速率", _inWps);

        // CPU 汇总
        var cpu = _sensors.Where(s => s.HardwareType.Contains("Cpu", StringComparison.OrdinalIgnoreCase)).ToList();
        if (cpu.Count > 0)
        {
            var temps = cpu.Where(s => s.SensorType == "Temperature" && s.Value > 0 && s.Value < 125).Select(s => s.Value).ToList();
            var powers = cpu.Where(s => s.SensorType == "Power" && s.Value > 0).Select(s => s.Value).ToList();
            var loads = cpu.Where(s => s.SensorType == "Load" && s.Value >= 0 && s.Value <= 100).Select(s => s.Value).ToList();
            var clocks = cpu.Where(s => s.SensorType == "Clock" && s.Value > 0).Select(s => s.Value).ToList();
            if (temps.Count > 0) { var v = temps.Max(); AppendHist("sum:temp", v); Put("sum:temp", "CPU 温度 (°C)", "CPU", "汇总", v); }
            if (powers.Count > 0) { var v = powers.Max(); AppendHist("sum:power", v); Put("sum:power", "CPU 功耗 (W)", "CPU", "汇总", v); }
            var totalLoad = cpu.FirstOrDefault(s => s.SensorType == "Load" && s.Name.Equals("CPU Total", StringComparison.OrdinalIgnoreCase));
            if (totalLoad is not null && totalLoad.Value >= 0 && totalLoad.Value <= 100) { AppendHist("sum:load", totalLoad.Value); Put("sum:load", "CPU 占用 (%)", "CPU", "汇总", totalLoad.Value); }
            else if (loads.Count > 0) { var v = loads.Max(); AppendHist("sum:load", v); Put("sum:load", "CPU 占用 (%)", "CPU", "汇总", v); }
            if (clocks.Count > 0) { var v = clocks.Average() / 1000.0; AppendHist("sum:freq", v); Put("sum:freq", "CPU 频率 (GHz)", "CPU", "汇总", v); }
        }

        // GPU 汇总
        var gpu = _sensors.Where(s => s.HardwareType.Contains("Gpu", StringComparison.OrdinalIgnoreCase)).ToList();
        if (gpu.Count > 0)
        {
            var temps = gpu.Where(s => s.SensorType == "Temperature" && s.Value > 0).Select(s => s.Value).ToList();
            var powers = gpu.Where(s => s.SensorType == "Power" && s.Value > 0).Select(s => s.Value).ToList();
            var loads = gpu.Where(s => s.SensorType == "Load" && s.Value >= 0 && s.Value <= 100).Select(s => s.Value).ToList();
            if (temps.Count > 0) { var v = temps.Max(); AppendHist("gpu:temp", v); Put("gpu:temp", "GPU 核心温度 (°C)", "GPU", "汇总", v); }
            if (powers.Count > 0) { var v = powers.Max(); AppendHist("gpu:power", v); Put("gpu:power", "GPU 功耗 (W)", "GPU", "汇总", v); }
            if (loads.Count > 0) { var v = loads.Max(); AppendHist("gpu:load", v); Put("gpu:load", "GPU 占用 (%)", "GPU", "汇总", v); }
            var memUsed = gpu.FirstOrDefault(s => s.Value > 0 && (s.Name.Contains("Dedicated Memory Used", StringComparison.OrdinalIgnoreCase) || s.Name.Equals("GPU Memory Used", StringComparison.OrdinalIgnoreCase)));
            if (memUsed is not null) { var v = memUsed.Value / 1024.0; AppendHist("gpu:vram", v); Put("gpu:vram", "GPU 显存使用 (GB)", "GPU", "汇总", v); }
        }

        // 内存（GlobalMemoryStatusEx，瞬时且不占 LHM 锁）
        var ms = HardwareInfo.MemoryStatus();
        if (ms.Pct >= 0) { AppendHist("mem:pct", ms.Pct); Put("mem:pct", "内存占用 (%)", "内存", "汇总", ms.Pct); }
        if (ms.UsedMb > 0) { var v = ms.UsedMb / 1024.0; AppendHist("mem:used", v); Put("mem:used", "已用内存 (GB)", "内存", "汇总", v); }
        if (ms.TotalMb > 0) { var v = Math.Max(0, (ms.TotalMb - ms.UsedMb) / 1024.0); AppendHist("mem:avail", v); Put("mem:avail", "可用内存 (GB)", "内存", "汇总", v); }

        // 全部传感器历史 + 录制帧
        void RecordSensorGroup(string prefix, string hw, string cat, bool includeHardware)
        {
            foreach (var g in _sensors.Where(s => s.HardwareType.Contains(hw, StringComparison.OrdinalIgnoreCase))
                         .GroupBy(s => (includeHardware ? s.Hardware + "|" : "") + s.SensorType + "|" + s.Name))
            {
                var v = g.First();
                var key = prefix + (includeHardware ? v.Hardware + "|" : "") + v.SensorType + "|" + v.Name;
                AppendHist(key, v.Value);
                Put(key, (includeHardware ? v.Hardware + " · " : "") + TranslateSensorName(v.Name), cat, TypeTitle(v.SensorType), v.Value);
            }
        }
        RecordSensorGroup("cpu:", "Cpu", "CPU", false);
        RecordSensorGroup("gpu:", "Gpu", "GPU", false);
        RecordSensorGroup("mem:", "Memory", "内存", false);
        RecordSensorGroup("mb:", "Motherboard", "主板", false);
        RecordSensorGroup("disk:", "Storage", "磁盘", true);

        if (_rec.Running) _rec.AddFrame(vals, metas);
    }

    private void RecordSensors(string prefix, List<SensorReading> list, bool includeHardware)
    {
        foreach (var g in list.GroupBy(s => (includeHardware ? s.Hardware + "|" : "") + s.SensorType + "|" + s.Name))
        {
            var v = g.First();
            AppendHist(prefix + (includeHardware ? v.Hardware + "|" : "") + v.SensorType + "|" + v.Name, v.Value);
        }
    }

    private void RecordInputRates()
    {
        var now = _inClock.Elapsed.TotalSeconds;
        var dt = Math.Max(0.2, now - _inLastSec);
        _inLastSec = now;
        var keys = InputMonitor.Keys;
        var clicks = InputMonitor.Clicks;
        var wheel = InputMonitor.WheelSteps;
        var move = InputMonitor.MovePxTotal;
        _inKps = (keys - _inKeys) / dt;
        _inCps = (clicks - _inClicks) / dt;
        _inWps = (wheel - _inWheel) / dt;
        _inMps = (move - _inMove) / dt;
        _inKeys = keys; _inClicks = clicks; _inWheel = wheel; _inMove = move;
        AppendHist("in:kps", _inKps);
        AppendHist("in:cps", _inCps);
        AppendHist("in:mps", _inMps);
        AppendHist("in:wps", _inWps);
    }

    private static readonly Dictionary<string, string> SensorZh = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Temperature"] = "温度",
        ["Life"] = "剩余寿命",
        ["Data Read"] = "累计读取",
        ["Data Written"] = "累计写入",
        ["Power On Hours"] = "通电时间",
        ["Read Error Total"] = "读取错误总数",
        ["Write Error Total"] = "写入错误总数",
        ["GPU Core"] = "GPU 核心",
        ["GPU Hot Spot"] = "GPU 热点",
        ["GPU Memory"] = "GPU 显存",
        ["GPU Memory Total"] = "GPU 显存总量",
        ["GPU Memory Used"] = "GPU 显存已用",
        ["GPU Memory Free"] = "GPU 显存空闲",
        ["GPU Package"] = "GPU 封装功耗",
        ["GPU Fan"] = "GPU 风扇",
        ["Fullscreen FPS"] = "全屏帧率",
        ["D3D 3D"] = "Direct3D 3D 引擎",
        ["D3D Copy"] = "Direct3D 复制引擎",
        ["D3D Dedicated Memory Total"] = "专用显存总量",
        ["D3D Dedicated Memory Used"] = "专用显存已用",
        ["D3D Dedicated Memory Free"] = "专用显存空闲",
        ["D3D Shared Memory Total"] = "共享显存总量",
        ["D3D Shared Memory Used"] = "共享显存已用",
        ["D3D Shared Memory Free"] = "共享显存空闲",
        ["CPU Total"] = "CPU 总占用",
        ["CPU Core Max"] = "CPU 核心最高",
        ["Package"] = "封装功耗",
        ["Cores (Average)"] = "核心平均",
        ["Cores (Average Effective)"] = "核心平均有效",
        ["Memory Used"] = "内存已用",
        ["Memory Available"] = "内存可用",
        ["Memory Total"] = "内存总量",
        ["CPU Package"] = "CPU 封装",
        ["CPU Cores"] = "CPU 核心",
        ["CPU Core"] = "CPU 核心",
        ["Tdie"] = "核心温度",
        ["Tctl"] = "控制温度",
        ["Vcore"] = "核心电压",
        ["VID"] = "电压标识",
        ["DRAM"] = "内存电压",
        ["SoC"] = "SoC 电压",
        ["GPU"] = "显卡",
        ["CPU"] = "处理器",
        ["System"] = "系统",
        ["Temperature #1"] = "温度传感器 1",
        ["Temperature #2"] = "温度传感器 2",
        ["Fan #1"] = "风扇 1",
        ["Fan #2"] = "风扇 2",
        ["Fan #3"] = "风扇 3",
        ["Fan #4"] = "风扇 4",
        ["Voltage #1"] = "电压 1",
        ["Voltage #2"] = "电压 2",
    };

    private static string TranslateSensorName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return name;
        if (SensorZh.TryGetValue(name, out var zh)) return name + "（" + zh + "）";
        try
        {
            if (name.StartsWith("CPU Core #", StringComparison.OrdinalIgnoreCase))
                return name + "（CPU 核心 " + name.Substring(10) + "）";
            if (name.StartsWith("Core #", StringComparison.OrdinalIgnoreCase))
            {
                var rest = name.Substring(6).Trim();
                var idx = 0; while (idx < rest.Length && char.IsDigit(rest[idx])) idx++;
                var num = rest.Substring(0, idx);
                var tail = rest.Substring(idx).Trim().ToLowerInvariant();
                var cn = tail switch
                {
                    "(effective)" => "核心 " + num + "（有效）",
                    "(smu)" => "核心 " + num + "（SMU）",
                    "vid" => "核心 " + num + "（电压）",
                    _ => "核心 " + num,
                };
                return name + "（" + cn + "）";
            }
            if (name.StartsWith("D3D ", StringComparison.OrdinalIgnoreCase))
            {
                var rest = name.Substring(4);
                if (rest.StartsWith("Compute", StringComparison.OrdinalIgnoreCase)) return name + "（Direct3D 计算引擎）";
                if (rest.StartsWith("Video", StringComparison.OrdinalIgnoreCase)) return name + "（Direct3D 视频引擎）";
                if (rest.StartsWith("High Priority", StringComparison.OrdinalIgnoreCase)) return name + "（Direct3D 高优先级引擎）";
                if (rest.StartsWith("Timer", StringComparison.OrdinalIgnoreCase)) return name + "（Direct3D 计时器）";
                if (rest.StartsWith("Security", StringComparison.OrdinalIgnoreCase)) return name + "（Direct3D 安全引擎）";
                if (rest.StartsWith("True Audio", StringComparison.OrdinalIgnoreCase)) return name + "（Direct3D 音频引擎）";
                return name + "（Direct3D 引擎）";
            }
            if (name.StartsWith("Temperature #", StringComparison.OrdinalIgnoreCase)) return name + "（温度传感器 " + name.Substring(13) + "）";
            if (name.StartsWith("Fan #", StringComparison.OrdinalIgnoreCase)) return name + "（风扇 " + name.Substring(5) + "）";
            if (name.StartsWith("Voltage #", StringComparison.OrdinalIgnoreCase)) return name + "（电压 " + name.Substring(9) + "）";
            if (name.StartsWith("Thread #", StringComparison.OrdinalIgnoreCase)) return name + "（线程 " + name.Substring(8) + "）";
        }
        catch { }
        return name;
    }

    // ── 显示器 ───────────────────────────────────────────
    private void BuildDisplay()
    {
        var d = HardwareInfo.DisplayStatic();
        try
        {
            var primary = Screens.Primary;
            if (primary is not null)
            {
                d["主屏分辨率"] = primary.Bounds.Width + " × " + primary.Bounds.Height;
                d["工作区"] = primary.WorkingArea.Width + " × " + primary.WorkingArea.Height;
                d["缩放比例"] = (primary.Scaling * 100).ToString("0") + " %";
            }
        }
        catch { }
        _content.Children.Add(InfoCard("显示器 / 基础数据", d, CAccent));

        var body = new StackPanel { Spacing = 8 };
        _livePane = body;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), RowDefinitions = new RowDefinitions("Auto") };
        AddChartCell(grid, 0, 0, "disp:fps", "实时帧率", CAccent);
        AddChartCell(grid, 0, 1, "disp:frame", "帧时间", "#F59E0B");
        body.Children.Add(grid);
        body.Children.Add(new TextBlock { Text = "帧率来自桌宠渲染主循环（Metrics，每秒统计）；曲线为最近 120 秒。", FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse(CMuted)) });
        _content.Children.Add(Card("实时帧率", body, CAccent2));
    }

    private void UpdateDisplayLive(bool record)
    {
        var fps = Metrics.FpsAvg;
        UpdateChartStat("disp:fps", "0.0 FPS");
        UpdateChartStat("disp:frame", "0.0 ms");
        if (_sumVals.TryGetValue("disp:fps", out var fpsVal) && fps > 0)
            fpsVal.Text = fps.ToString("0.0") + " FPS  ·  最低 " + (Metrics.FpsWorst == double.MaxValue ? "—" : Metrics.FpsWorst.ToString("0.0"));
    }

    // ── 键鼠 ─────────────────────────────────────────────
    private Control InputValue(string label, string init)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("150,*") };
        var l = new TextBlock { Text = label, FontSize = 12, Foreground = new SolidColorBrush(Color.Parse(CMuted)), Margin = new Thickness(0, 3) };
        var v = new TextBlock { Text = init, FontSize = 12.5, Foreground = new SolidColorBrush(Color.Parse(CText)), Margin = new Thickness(0, 3) };
        Grid.SetColumn(v, 1);
        g.Children.Add(l); g.Children.Add(v);
        _inputVals[label] = v;
        return g;
    }

    private void BuildInput()
    {
        _inputVals.Clear();
        var status = InputMonitor.Installed ? "已安装（全局监听）" : "未安装（可能被安全软件拦截）";
        var info = new StackPanel { Spacing = 2 };
        info.Children.Add(InputValue("监听状态", status));
        info.Children.Add(InputValue("系统语言", InputMonitorLanguage()));
        info.Children.Add(InputValue("最近按键", InputMonitor.LastKey));
        info.Children.Add(InputValue("按键总数", InputMonitor.Keys.ToString()));
        info.Children.Add(InputValue("鼠标点击总数", InputMonitor.Clicks.ToString()));
        info.Children.Add(InputValue("左键 / 右键 / 中键", InputMonitor.LeftClicks + " / " + InputMonitor.RightClicks + " / " + InputMonitor.MiddleClicks));
        info.Children.Add(InputValue("滚轮次数", InputMonitor.WheelSteps.ToString()));
        info.Children.Add(InputValue("鼠标移动累计", InputMonitor.MovePxTotal.ToString("0") + " 像素"));
        _content.Children.Add(Card("键盘 / 鼠标", info, CAccent));

        var body = new StackPanel { Spacing = 8 };
        _livePane = body;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), RowDefinitions = new RowDefinitions("Auto,Auto") };
        AddChartCell(grid, 0, 0, "in:kps", "按键 / 秒", CAccent);
        AddChartCell(grid, 0, 1, "in:cps", "点击 / 秒", "#F87171");
        AddChartCell(grid, 1, 0, "in:mps", "移动 像素 / 秒", CGood);
        AddChartCell(grid, 1, 1, "in:wps", "滚轮 / 秒", "#F59E0B");
        body.Children.Add(grid);
        _content.Children.Add(Card("实时输入曲线", body, CAccent2));
    }

    private void UpdateInputLive(bool record)
    {
        UpdateChartStat("in:kps", "0.0 /s");
        UpdateChartStat("in:cps", "0.0 /s");
        UpdateChartStat("in:wps", "0.0 /s");
        UpdateChartStat("in:mps", "0.0 px/s");
        var keys = InputMonitor.Keys;
        var clicks = InputMonitor.Clicks;
        var wheel = InputMonitor.WheelSteps;
        var move = InputMonitor.MovePxTotal;
        if (_inputVals.TryGetValue("监听状态", out var st)) st.Text = InputMonitor.Installed ? "已安装（全局监听）" : "未安装（可能被安全软件拦截）";
        if (_inputVals.TryGetValue("系统语言", out var lang)) lang.Text = InputMonitorLanguage();
        if (_inputVals.TryGetValue("最近按键", out var lk)) lk.Text = InputMonitor.LastKey;
        if (_inputVals.TryGetValue("按键总数", out var kt)) kt.Text = keys.ToString();
        if (_inputVals.TryGetValue("鼠标点击总数", out var ct)) ct.Text = clicks.ToString();
        if (_inputVals.TryGetValue("左键 / 右键 / 中键", out var bt)) bt.Text = InputMonitor.LeftClicks + " / " + InputMonitor.RightClicks + " / " + InputMonitor.MiddleClicks;
        if (_inputVals.TryGetValue("滚轮次数", out var wt)) wt.Text = wheel.ToString();
        if (_inputVals.TryGetValue("鼠标移动累计", out var mt)) mt.Text = move.ToString("0") + " 像素";
        if (_inputVals.TryGetValue("按键 / 秒", out var kps)) kps.Text = _inKps.ToString("0.0") + " /s";
        if (_inputVals.TryGetValue("点击 / 秒", out var cps)) cps.Text = _inCps.ToString("0.0") + " /s";
    }

    private static string InputMonitorLanguage()
    {
        try
        {
            var c = System.Globalization.CultureInfo.CurrentCulture;
            var cn = c.Name.ToLowerInvariant() switch
            {
                "zh-cn" => "简体中文",
                "zh-tw" => "繁體中文",
                "en-us" => "英语（美国）",
                "en-gb" => "英语（英国）",
                "ja-jp" => "日语",
                _ => c.DisplayName,
            };
            return cn + "（" + c.Name + "）";
        }
        catch { return System.Globalization.CultureInfo.CurrentCulture.Name; }
    }

    private void AppendHist(string key, double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) return;
        if (!_hist.TryGetValue(key, out var list))
        {
            list = new List<double>();
            _hist[key] = list;
        }
        list.Add(value);
        if (list.Count > HistMax) list.RemoveAt(0);
    }

    private List<double> Snapshot(string key)
    {
        return _hist.TryGetValue(key, out var list) ? list : new List<double>();
    }

    private void UpdateCpuLive(bool record)
    {
        var cpu = _sensors.Where(s => s.HardwareType.Contains("Cpu", StringComparison.OrdinalIgnoreCase)).ToList();
        UpdateChartStat("sum:temp", "0.0 °C");
        UpdateChartStat("sum:power", "0.0 W");
        UpdateChartStat("sum:load", "0.0' %'");
        UpdateChartStat("sum:freq", "0.00 GHz");

        if (!_cpuDetail) return;

        var readings = cpu.GroupBy(s => s.SensorType + "|" + s.Name)
            .Select(g => (g.First().SensorType, g.First().Name, g.First().Value)).ToList();
        var sig = string.Join(";", readings.Select(r => r.SensorType + "|" + r.Name).OrderBy(x => x));
        if (sig != _detailSig)
        {
            _detailSig = sig;
            _detailHost.Children.Clear();
            _detailRows.Clear();
            var groups = readings.GroupBy(r => r.SensorType).OrderBy(g => TypeOrder(g.Key));
            if (readings.Count == 0)
            {
                _detailHost.Children.Add(new TextBlock { Text = "尚未读到 CPU 传感器数据…", FontSize = 12, Foreground = new SolidColorBrush(Color.Parse(CMuted)) });
            }
            foreach (var g in groups)
            {
                _detailHost.Children.Add(new TextBlock
                {
                    Text = TypeTitle(g.Key), FontSize = 12, FontWeight = FontWeight.SemiBold,
                    Foreground = new SolidColorBrush(Color.Parse(CAccent)), Margin = new Thickness(0, 8, 0, 2),
                });
                foreach (var r in g.OrderBy(x => x.Name))
                {
                    var row = new Grid { ColumnDefinitions = new ColumnDefinitions("260,80,*"), Height = 30 };
                    var name = new TextBlock { Text = TranslateSensorName(r.Name), FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse(CText)), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                    var val = new TextBlock { Text = FormatSensor(new SensorReading { SensorType = r.SensorType, Value = r.Value }), FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse(CText)), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 6, 0) };
                    var chart = new Sparkline { Height = 22, Stroke = Color.Parse(TypeColor(r.SensorType)), VerticalAlignment = VerticalAlignment.Center };
                    Grid.SetColumn(val, 1);
                    Grid.SetColumn(chart, 2);
                    row.Children.Add(name); row.Children.Add(val); row.Children.Add(chart);
                    _detailHost.Children.Add(row);
                    _detailRows[r.SensorType + "|" + r.Name] = (val, chart, r.SensorType);
                }
            }
        }

        foreach (var kv in _detailRows)
        {
            var key = "cpu:" + kv.Key;
            SetTight(kv.Value.Chart, Snapshot(key));
            if (_hist.TryGetValue(key, out var l) && l.Count > 0)
                kv.Value.Val.Text = FormatSensor(new SensorReading { SensorType = kv.Value.Type, Value = l[^1] });
        }
    }

    private static int TypeOrder(string t) => t switch
    {
        "Temperature" => 0, "Load" => 1, "Clock" => 2, "Voltage" => 3, "Power" => 4, "Fan" => 5, _ => 9,
    };

    private static string TypeTitle(string t) => t switch
    {
        "Temperature" => "核心温度 °C",
        "Load" => "线程 / 核心占用 %",
        "Clock" => "频率 MHz",
        "Voltage" => "电压 V",
        "Power" => "功耗 W",
        "Fan" => "风扇 RPM",
        "SmallData" => "扩展数据",
        "Factor" => "系数",
        "Level" => "等级",
        "Control" => "控制",
        "Data" => "数据",
        "Throughput" => "吞吐量",
        "TimeSpan" => "时间",
        "Frequency" => "频率",
        "Energy" => "能量",
        "Noise" => "噪声",
        "Current" => "电流",
        _ => t,
    };

    private static string TypeColor(string t) => t switch
    {
        "Temperature" => "#F59E0B",
        "Load" => "#39D5FF",
        "Clock" => "#4ADE80",
        "Voltage" => "#C084FC",
        "Power" => "#F87171",
        "Fan" => "#38BDF8",
        _ => "#94A3B8",
    };

    private static Control LiveRow(string name, string value)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 1) };
        var l = new TextBlock { Text = name, FontSize = 12, Foreground = new SolidColorBrush(Color.Parse(CMuted)), TextTrimming = TextTrimming.CharacterEllipsis };
        var v = new TextBlock { Text = value, FontSize = 12, Foreground = new SolidColorBrush(Color.Parse(CText)), FontWeight = FontWeight.Medium };
        Grid.SetColumn(v, 1);
        g.Children.Add(l); g.Children.Add(v);
        return g;
    }

    private static string FormatSensor(SensorReading s)
    {
        var unit = s.SensorType switch
        {
            "Temperature" => " °C",
            "Power" => " W",
            "Load" => " %",
            "Clock" => " MHz",
            "Fan" => " RPM",
            "Voltage" => " V",
            "Data" => " GB",
            "Throughput" => " GB/s",
            _ => "",
        };
        return s.Value.ToString("0.0") + unit;
    }
}
