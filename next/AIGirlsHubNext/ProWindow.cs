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
    private int _tab; // 0 CPU 1 GPU 2 内存/主板 3 磁盘
    private readonly Button[] _tabBtns = new Button[4];
    private readonly Panel _content = new StackPanel { Spacing = 14 };
    private StackPanel _livePane = new() { Spacing = 4 };
    private readonly TextBlock _status = new() { FontSize = 11, Foreground = Brushes.Gray };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private const int HistMax = 120;
    private readonly Dictionary<string, List<double>> _hist = new();
    private readonly Dictionary<string, Sparkline> _sumCharts = new();
    private readonly Dictionary<string, TextBlock> _sumVals = new();
    private readonly Dictionary<string, (TextBlock Val, Sparkline Chart)> _detailRows = new();
    private StackPanel _cpuSummaryHost = new();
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
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), Background = new SolidColorBrush(Color.Parse("#0D1524")) };
        header.PointerPressed += (_, e) => { if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) BeginMoveDrag(e); };

        var titleStack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(18, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        titleStack.Children.Add(new Border
        {
            Width = 8, Height = 22, CornerRadius = new CornerRadius(2),
            Background = new SolidColorBrush(Color.Parse(CAccent)),
        });
        titleStack.Children.Add(new TextBlock { Text = "AI娘集中营 · 专业模式", FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(Color.Parse(CText)), VerticalAlignment = VerticalAlignment.Center });
        titleStack.Children.Add(new TextBlock { Text = "HARDWARE INSPECTOR", FontSize = 10, Foreground = new SolidColorBrush(Color.Parse(CAccent)), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(4, 0, 0, 5) });
        header.Children.Add(titleStack);

        var refresh = new Button { Content = "刷新", Height = 28, FontSize = 12, Margin = new Thickness(0, 0, 8, 0), Background = new SolidColorBrush(Color.Parse("#172033")), Foreground = new SolidColorBrush(Color.Parse(CText)) };
        refresh.Click += (_, _) => { _firstLoad = true; BuildTab(); };
        Grid.SetColumn(refresh, 1);
        refresh.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(refresh);

        var close = new Button { Content = "✕", Width = 40, Height = 28, FontSize = 13, Margin = new Thickness(0, 0, 12, 0), Background = new SolidColorBrush(Color.Parse("#172033")), Foreground = new SolidColorBrush(Color.Parse(CText)) };
        close.Click += (_, _) => Close();
        Grid.SetColumn(close, 2);
        close.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(close);
        grid.Children.Add(header);

        // 主体
        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("140,*") };
        Grid.SetRow(body, 1);
        grid.Children.Add(body);

        var side = new StackPanel { Background = new SolidColorBrush(Color.Parse("#0C1322")), Spacing = 4, Margin = new Thickness(0) };
        var tabs = new[] { "处理器 CPU", "显卡 GPU", "内存 / 主板", "磁盘 SMART" };
        for (int i = 0; i < 4; i++)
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

        if (int.TryParse(Environment.GetEnvironmentVariable("F0_PRO_TAB"), out var initTab)) _tab = Math.Clamp(initTab, 0, 3);
        if (Environment.GetEnvironmentVariable("F0_PRO_TOPMOST") == "1") Topmost = true;
        if (Environment.GetEnvironmentVariable("F0_PRO_CPU_DETAIL") == "1") _cpuDetail = true;
        HighlightTabs();
        Opened += (_, _) => { BuildTab(); _timer.Tick += (_, _) => Tick(); _timer.Start(); };
        Closed += (_, _) => _timer.Stop();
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
        bool storage = _tab == 3;
        Task.Run(() =>
        {
            try
            {
                var list = App.SharedSensors.ReadSensors(storage);
                Dispatcher.UIThread.Post(() =>
                {
                    _sensors = list;
                    UpdateLive(true);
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
        _status.Text = "传感器数据源：" + mode + "   ·   每 1 秒刷新   ·   专业模式下已禁用透明背景 / 折射 / 高斯模糊";
    }

    private void BuildTab()
    {
        _content.Children.Clear();
        _livePane = new StackPanel { Spacing = 4 };
        _cpuBuilt = false;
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
                case 2: BuildMemory(); break;
                default: BuildDisk(); break;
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
        _content.Children.Add(LiveCard("实时状态 / 传感器"));
    }

    // ── 内存 / 主板 ───────────────────────────────────────
    private void BuildMemory()
    {
        _content.Children.Add(InfoCard("主板 / BIOS", HardwareInfo.MainboardStatic(), CAccent));
        var (mem, mods) = HardwareInfo.MemoryStatic();
        _content.Children.Add(InfoCard("内存概况", mem, CAccent2));
        for (int i = 0; i < mods.Count; i++)
        {
            var title = "内存条 #" + (i + 1) + (mods[i].TryGetValue("插槽", out var slot) ? " · " + slot : "");
            var dict = mods[i].Where(x => x.Key != "插槽").ToDictionary(x => x.Key, x => x.Value);
            _content.Children.Add(InfoCard(title, dict, CAccent));
        }
        _content.Children.Add(LiveCard("实时状态"));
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
                d.TempC > 0 ? d.TempC.ToString("0") + "°C" : "—",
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

    private void FillDiskDetail()
    {
        if (_diskDetail is null || _selectedDisk < 0 || _selectedDisk >= _disks.Count) return;
        var d = _disks[_selectedDisk];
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
            ["温度"] = d.TempC > 0 ? d.TempC.ToString("0") + " °C" : "—（需要管理员 / 驱动支持）",
            ["通电时间"] = d.PowerOnHours >= 0 ? d.PowerOnHours.ToString("0") + " 小时" : "—",
            ["磨损（剩余寿命）"] = d.Wear >= 0 ? (d.Wear <= 100 ? (100 - d.Wear).ToString("0") + "%" : d.Wear.ToString("0")) : "—",
            ["读取错误"] = d.ReadErrors >= 0 ? d.ReadErrors.ToString("0") : "—",
            ["写入错误"] = d.WriteErrors >= 0 ? d.WriteErrors.ToString("0") : "—",
            ["转速"] = d.SpindleRpm > 0 ? d.SpindleRpm.ToString("0") + " RPM" : "—",
        };
        _diskDetail.Children.Add(KeyGrid(rows));
        var sensorHost = new StackPanel { Spacing = 2, Margin = new Thickness(0, 6, 0, 0) };
        var diskSensors = _sensors.Where(s => s.HardwareType.Contains("Storage", StringComparison.OrdinalIgnoreCase)
                                               && (string.IsNullOrEmpty(d.Model) || s.Hardware.Contains(d.Model.Split(' ')[0], StringComparison.OrdinalIgnoreCase)))
            .GroupBy(s => s.Name).Select(g => g.First()).Take(24).ToList();
        if (diskSensors.Count > 0)
        {
            sensorHost.Children.Add(new TextBlock { Text = "传感器读数（LibreHardwareMonitor / Storage）", FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse(CAccent)) });
            foreach (var s in diskSensors)
                sensorHost.Children.Add(LiveRow(s.Name, FormatSensor(s)));
        }
        else
        {
            sensorHost.Children.Add(new TextBlock { Text = "未读到该磁盘的额外传感器（温度/寿命通常需要管理员权限）", FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse(CMuted)) });
        }
        _diskDetail.Children.Add(sensorHost);
    }

    // ── 实时数据 ─────────────────────────────────────────
    private void UpdateLive(bool record = false)
    {
        if (_tab == 3) { FillDiskDetail(); return; }
        if (_tab == 0) { UpdateCpuLive(record); return; }
        _livePane.Children.Clear();
        var want = _tab == 1 ? "Gpu" : "Memory";
        var list = _sensors.Where(s => s.HardwareType.Contains(want, StringComparison.OrdinalIgnoreCase)).ToList();
        if (list.Count == 0)
        {
            _livePane.Children.Add(new TextBlock
            {
                Text = "没有读到实时传感器（LibreHardwareMonitor 不可用或该硬件不支持）",
                FontSize = 12, Foreground = new SolidColorBrush(Color.Parse(CMuted)),
            });
            return;
        }
        if (_tab == 1)
        {
            var summary = new Dictionary<string, string>();
            double? temp = list.Where(s => s.SensorType == "Temperature" && s.Value > 0).Select(s => (double?)s.Value).DefaultIfEmpty(null).Max();
            if (temp is double t) summary["核心温度"] = t.ToString("0.0") + " °C";
            var pw = list.Where(s => s.SensorType == "Power" && s.Value > 0).Select(s => (double?)s.Value).DefaultIfEmpty(null).Max();
            if (pw is double p) summary["显卡功耗"] = p.ToString("0.0") + " W";
            var ld = list.Where(s => s.SensorType == "Load" && s.Value >= 0).Select(s => s.Value).ToList();
            if (ld.Count > 0) summary["占用率"] = ld.Max().ToString("0.0") + " %";
            var fans = list.Where(s => s.SensorType == "Fan" && s.Value > 0).Select(s => s.Value).ToList();
            if (fans.Count > 0) summary["风扇"] = fans.Max().ToString("0") + " RPM";
            if (summary.Count > 0) _livePane.Children.Add(KeyGrid(summary));
        }
        else
        {
            var sm = App.SharedSensors.Sample();
            var summary = new Dictionary<string, string>
            {
                ["已用内存"] = sm.MemUsedMb > 0 ? (sm.MemUsedMb / 1024.0).ToString("0.0") + " GB" : "—",
                ["内存占用"] = sm.MemPct >= 0 ? sm.MemPct.ToString("0") + " %" : "—",
                ["传感器数据源"] = sm.Source,
            };
            _livePane.Children.Add(KeyGrid(summary));
        }

        foreach (var group in list.GroupBy(s => s.Hardware).Take(8))
        {
            _livePane.Children.Add(new TextBlock
            {
                Text = group.Key, FontSize = 11.5, FontWeight = FontWeight.SemiBold,
                Foreground = new SolidColorBrush(Color.Parse(CAccent)), Margin = new Thickness(0, 6, 0, 0),
            });
            foreach (var s in group.GroupBy(x => x.Name).Select(g => g.First()).Take(28))
                _livePane.Children.Add(LiveRow(s.Name, FormatSensor(s)));
        }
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

        // 汇总指标
        double temp = -1, power = -1, load = -1, freq = -1;
        if (cpu.Count > 0)
        {
            var temps = cpu.Where(s => s.SensorType == "Temperature" && s.Value > 0 && s.Value < 125).Select(s => s.Value).ToList();
            var powers = cpu.Where(s => s.SensorType == "Power" && s.Value > 0).Select(s => s.Value).ToList();
            var loads = cpu.Where(s => s.SensorType == "Load" && s.Value >= 0 && s.Value <= 100).Select(s => s.Value).ToList();
            var clocks = cpu.Where(s => s.SensorType == "Clock" && s.Value > 0).Select(s => s.Value).ToList();
            if (temps.Count > 0) temp = temps.Max();
            if (powers.Count > 0) power = powers.Max();
            var totalLoad = cpu.FirstOrDefault(s => s.SensorType == "Load" && s.Name.Equals("CPU Total", StringComparison.OrdinalIgnoreCase));
            if (totalLoad is not null && totalLoad.Value >= 0 && totalLoad.Value <= 100) load = totalLoad.Value;
            else if (loads.Count > 0) load = loads.Max();
            if (clocks.Count > 0) freq = clocks.Average() / 1000.0;
        }
        if (record)
        {
            if (temp > 0) AppendHist("sum:temp", temp);
            if (power > 0) AppendHist("sum:power", power);
            if (load >= 0) AppendHist("sum:load", load);
            if (freq > 0) AppendHist("sum:freq", freq);
        }

        void UpdStat(string key, string fmt, double? fixedMin = null, double? fixedMax = null)
        {
            var data = Snapshot(key);
            double? mn = fixedMin, mx = fixedMax;
            if (!mn.HasValue && data.Count > 0)
            {
                var lo = data.Min(); var hi = data.Max();
                var pad = Math.Max((hi - lo) * 0.25, Math.Max(Math.Abs(hi) * 0.05, 1));
                mn = lo - pad; mx = hi + pad;
            }
            if (_sumCharts.TryGetValue(key, out var chart)) chart.Set(data, mn, mx);
            if (_sumVals.TryGetValue(key, out var val))
                val.Text = data.Count > 0 ? data[^1].ToString(fmt) : "—";
        }
        UpdStat("sum:temp", "0.0 °C");
        UpdStat("sum:power", "0.0 W");
        UpdStat("sum:load", "0.0 %", 0, 100);
        UpdStat("sum:freq", "0.00 GHz");

        // 所有 CPU 传感器历史始终记录（打开「详细」时立刻有曲线）
        var readings = cpu.GroupBy(s => s.SensorType + "|" + s.Name).Select(g => (g.First().SensorType, g.First().Name, g.First().Value)).ToList();
        if (record)
            foreach (var r in readings) AppendHist("cpu:" + r.SensorType + "|" + r.Name, r.Value);

        if (!_cpuDetail) return;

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
                    var row = new Grid { ColumnDefinitions = new ColumnDefinitions("210,80,*"), Height = 30 };
                    var name = new TextBlock { Text = r.Name, FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse(CText)), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                    var val = new TextBlock { Text = FormatSensor(new SensorReading { SensorType = r.SensorType, Value = r.Value }), FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse(CText)), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 6, 0) };
                    var chart = new Sparkline { Height = 22, Stroke = Color.Parse(TypeColor(r.SensorType)), VerticalAlignment = VerticalAlignment.Center };
                    Grid.SetColumn(val, 1);
                    Grid.SetColumn(chart, 2);
                    row.Children.Add(name); row.Children.Add(val); row.Children.Add(chart);
                    _detailHost.Children.Add(row);
                    _detailRows[r.SensorType + "|" + r.Name] = (val, chart);
                }
            }
        }

        // 每 tick 更新详细曲线与数值
        foreach (var kv in _detailRows)
        {
            var key = "cpu:" + kv.Key;
            kv.Value.Chart.Set(Snapshot(key));
            if (_hist.TryGetValue(key, out var l) && l.Count > 0)
            {
                var parts = kv.Key.Split('|', 2);
                var type = parts[0];
                kv.Value.Val.Text = FormatSensor(new SensorReading { SensorType = type, Value = l[^1] });
            }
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
