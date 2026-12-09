using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using AIGirlsHubNext.Sensors;
using AIGirlsHubNext.Native;

namespace AIGirlsHubNext;

public partial class PerfWindow : Window
{
    private readonly SensorService _svc = new();
    private readonly CancellationTokenSource _cts = new();
    private Sparkline? _cpuLoad, _cpuTemp, _memPct;
    private readonly List<Sparkline> _gpuLoads = new();
    private readonly List<Sparkline> _gpuTemps = new();
    private TextBlock? _cpuText, _memText;
    private readonly List<TextBlock> _gpuTexts = new();
    private int _ticks;
    private readonly Recorder _rec = new();
    private string? _lastReport;

    public PerfWindow()
    {
        InitializeComponent();
        CloseBtn.Click += (_, _) => Close();
        MiniBtn.Click += (_, _) =>
        {
            var mini = Width < 700;
            Width = mini ? 880 : 560;
            Height = mini ? 680 : 760;
            WindowState = WindowState.Normal;
        };
        MaxBtn.Click += (_, _) =>
        {
            if (WindowState == WindowState.Maximized) { WindowState = WindowState.Normal; Width = 880; Height = 680; }
            else WindowState = WindowState.Maximized;
        };
        Opened += (_, _) =>
        {
            try
            {
                var hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
                if (hwnd != IntPtr.Zero)
                {
                    Glass.Apply(hwnd);
                    Shell.Background = Avalonia.Media.SolidColorBrush.Parse("#59FFFFFF");
                }
            }
            catch { }
        };
        MinBtn.Click += (_, _) => WindowState = WindowState.Minimized;
        RecBtn.Click += (_, _) => StartRecording();
        StopBtn.Click += (_, _) => StopRecording();
        OpenBtn.Click += (_, _) => OpenReport();
        Opened += OnOpened;
        Closed += (_, _) => { _cts.Cancel(); _svc.Dispose(); };
    }

    private void OnOpened(object? sender, EventArgs e)
    {
        try { Backdrop.Apply(BgImage, Veil, App.Config?.UiBackground ?? "none"); } catch { }
        StartSampling();
    }

    private void StartSampling()
    {
        _ = Task.Run(async () =>
        {
            var ok = _svc.TryLoadLhm();
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                SubText.Text = $"采样：{_svc.Mode} · {DateTime.Now:HH:mm:ss}";
                BuildCards();
                if (int.TryParse(Environment.GetEnvironmentVariable("F0_PERF_RECORD"), out var secs) && secs > 0)
                {
                    StartRecording();
                    SubText.Text += " · 自动记录 " + secs + "s";
                }
            });
            await Loop();
        });
    }

    private async Task Loop()
    {
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                var s = await Task.Run(() => _svc.Sample());
                await Dispatcher.UIThread.InvokeAsync(() => Apply(s));
            }
            catch (Exception ex) { await Dispatcher.UIThread.InvokeAsync(() => FootText.Text = "采样失败：" + ex.Message); }
            try { await Task.Delay(1000, _cts.Token); } catch { break; }
        }
    }

    private void BuildCards(int gpuCount = 0)
    {
        Cards.Children.Clear();
        _gpuLoads.Clear(); _gpuTemps.Clear(); _gpuTexts.Clear();

        var cpu = NewCard("CPU", out var cpuVal, out var cpuLine, "#FF5CE1E6");
        _cpuText = cpuVal; _cpuLoad = cpuLine; _cpuTemp = NewMiniLine(cpu, "#FFFF9F6B");
        Cards.Children.Add(cpu);

        var mem = NewCard("内存", out var memVal, out var memLine, "#FF8AB4FF");
        _memText = memVal; _memPct = memLine;
        Cards.Children.Add(mem);

        for (int i = 0; i < gpuCount; i++)
        {
            var g = NewCard($"GPU {i + 1}", out var gv, out var gl, "#FFB28DFF");
            _gpuTexts.Add(gv); _gpuLoads.Add(gl);
            _gpuTemps.Add(NewMiniLine(g, "#FFFF9F6B"));
            Cards.Children.Add(g);
        }
    }

    private Border NewCard(string title, out TextBlock value, out Sparkline line, string color)
    {
        var box = new Border
        {
            CornerRadius = new CornerRadius(12),
            Background = Brush.Parse("#FFFFFFFF"),
            BorderBrush = Brush.Parse("#1E000000"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(14, 10),
        };
        var stack = new StackPanel { Spacing = 6 };
        stack.Children.Add(new TextBlock { Text = title, FontSize = 12.5, Foreground = Brush.Parse("#FF6B7688") });
        value = new TextBlock { Text = "—", FontSize = 20, FontWeight = FontWeight.SemiBold, Foreground = Brush.Parse("#FF1C2433") };
        stack.Children.Add(value);
        line = new Sparkline { Height = 34, Stroke = Color.Parse(color), Max = 100 };
        stack.Children.Add(line);
        box.Child = stack;
        return box;
    }

    private Sparkline NewMiniLine(Border card, string color)
    {
        var stack = (StackPanel)card.Child!;
        var line = new Sparkline { Height = 22, Stroke = Color.Parse(color), Max = 110 };
        stack.Children.Add(line);
        return line;
    }

    private void Apply(Sample s)
    {
        _ticks++;
        var autoStop = _rec.Add(s);
        F0Debug("sample n=" + _rec.Seconds + " rec=" + _rec.Running);
        if (autoStop) StopRecording();
        if (_rec.Running) FootText.Text = $"记录中 · {_rec.Seconds} 秒 · 数据源 {s.Source}";
        if (_cpuText is null || _gpuTexts.Count != s.GpuLoad.Length) BuildCards(s.GpuLoad.Length);
        SubText.Text = $"采样：{s.Source} · 已记录 {_ticks} 秒 · {DateTime.Now:HH:mm:ss}";
        if (_cpuText is not null)
            _cpuText.Text = $"{s.CpuLoad:0}%   {Temp(s.CpuTemp)}   {Pow(s.CpuPower)}";
        _cpuLoad?.Push(Math.Max(0, s.CpuLoad));
        _cpuTemp?.Push(Math.Max(0, s.CpuTemp));

        if (_memText is not null)
            _memText.Text = $"{s.MemUsedMb:0} / {s.MemTotalMb:0} MB   {s.MemPct:0}%";
        _memPct?.Push(Math.Max(0, s.MemPct));

        for (int i = 0; i < _gpuTexts.Count; i++)
        {
            var load = i < s.GpuLoad.Length ? s.GpuLoad[i] : -1;
            var temp = i < s.GpuTemp.Length ? s.GpuTemp[i] : -1;
            var pow = i < s.GpuPower.Length ? s.GpuPower[i] : -1;
            var fan = i < s.GpuFan.Length ? s.GpuFan[i] : -1;
            var name = i < s.GpuNames.Length ? s.GpuNames[i] : "";
            _gpuTexts[i].Text = (i < s.GpuLoad.Length || i < s.GpuTemp.Length)
                ? $"{Math.Max(0, load):0}%   {Temp(temp)}   {Pow(pow)}{(fan > 0 ? "   " + fan.ToString("0") + " RPM" : "")}   {ShortName(name)}"
                : "—";
            _gpuLoads[i].Push(Math.Max(0, load));
            _gpuTemps[i].Push(Math.Max(0, temp));
        }
    }

    private static void F0Debug(string m)
    {
        try
        {
            var d = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AI娘集中营-F0");
            System.IO.Directory.CreateDirectory(d);
            System.IO.File.AppendAllText(System.IO.Path.Combine(d, "perf-debug.log"), DateTime.Now.ToString("HH:mm:ss.fff") + "  " + m + Environment.NewLine);
        }
        catch { }
    }

    private void StartRecording()
    {
        _rec.Start();
        F0Debug("start");
        RecBtn.IsEnabled = false;
        StopBtn.IsEnabled = true;
        FootText.Text = "记录中…";
        _ = AutoRecordIfRequested();
    }

    private async Task AutoRecordIfRequested()
    {
        var env = Environment.GetEnvironmentVariable("F0_PERF_RECORD");
        if (!int.TryParse(env, out var sec) || sec <= 0) return;
        await Task.Delay(sec * 1000);
        await Dispatcher.UIThread.InvokeAsync(StopRecording);
    }

    private void StopRecording()
    {
        if (!_rec.Running) return;
        F0Debug("stop at n=" + _rec.Seconds);
        _rec.Stop();
        RecBtn.IsEnabled = true;
        StopBtn.IsEnabled = false;
        try
        {
            _lastReport = ReportWriter.Write(_rec);
            OpenBtn.IsEnabled = true;
            FootText.Text = "报告已生成：" + _lastReport;
        }
        catch (Exception ex) { FootText.Text = "报告生成失败：" + ex.Message; }
    }

    private void OpenReport()
    {
        if (string.IsNullOrEmpty(_lastReport)) return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(_lastReport) { UseShellExecute = true }); } catch { }
    }

    private static string Temp(double v) => v > 0 ? v.ToString("0") + "°C" : "—";
    private static string Pow(double v) => v > 0 ? v.ToString("0") + "W" : "—";
    private static string ShortName(string n)
    {
        if (string.IsNullOrEmpty(n)) return "";
        var i = n.IndexOf("(R)", StringComparison.OrdinalIgnoreCase);
        return i > 0 ? n[..i].Trim() : n.Length > 28 ? n[..28] + "…" : n;
    }
}
