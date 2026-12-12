using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using SkiaSharp;

namespace AIGirlsHubNext;

/// <summary>
/// 实时桌面供料：抓窗口背后那一块屏幕 → 在后台线程做透镜位移 → 交给 <see cref="GlassLayer"/> 贴图。
///
/// · 抓屏、缩放、折射全在后台线程，UI 线程只做一次 memcpy；
/// · 抓屏那一瞬间才把自己排除出捕获（WDA_EXCLUDEFROMCAPTURE），其余时间恢复，
///   避免常驻排除导致 DWM 合成异常；
/// · 每帧一张新的 WriteableBitmap，绝不写正在显示的那张（否则横向撕裂）。
/// </summary>
public sealed class DesktopFeeder
{
    private readonly GlassLayer _layer;
    private readonly Func<PixelRect?> _rectProvider;

    private IntPtr _hwnd;
    private CancellationTokenSource? _cts;
    private int _busy;
    private double _scale = 0.30;
    private long _lastPushMs;
    private int _frameCount;
    public static double CaptureMs { get; private set; }
    public static double WarpMs { get; private set; }
    public static double Luma { get; private set; }
    private long _windowStart = Environment.TickCount64;

    public DesktopFeeder(GlassLayer layer, Func<PixelRect?> rectProvider)
    {
        _layer = layer;
        _rectProvider = rectProvider;
    }

    public bool Running => _cts is not null;

    public double Scale
    {
        get => _scale;
        set => _scale = Math.Clamp(value, 0.2, 1.0);
    }

    /// <summary>刷新间隔（毫秒）。</summary>
    public int IntervalMs { get; set; } = 12;   // ~80fps 采样：帧内处理耗时会从间隔里扣掉

    /// <summary>折射带宽度（DIP）。</summary>
    public double Band { get; set; } = 46;

    /// <summary>折射强度（DIP）。</summary>
    public double Amount { get; set; } = 30;

    public void Start(IntPtr hwnd)
    {
        _hwnd = hwnd;
        if (_cts is not null) return;
        _cts = new CancellationTokenSource();
        _ = Loop(_cts.Token);
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        _cts?.Dispose();
        _cts = null;
        _hwnd = IntPtr.Zero;
        _layer.SetBitmap(null);
        GlassCapture.Release();
    }

    private async Task Loop(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try { Pump(); } catch { }
            try
            {
                var since = Environment.TickCount64 - _lastPushMs;
                var wait = Math.Clamp(IntervalMs - (int)Math.Min(since, IntervalMs), 6, 500);
                await Task.Delay(wait, token);
            }
            catch { return; }
        }
    }

    private void Pump()
    {
        if (_hwnd == IntPtr.Zero || !_layer.IsVisible) return;
        if (_rectProvider() is not { } rect) return;
        DxgiCapture.InitForRect(rect.X, rect.Y, rect.Width, rect.Height);
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;

        var band = Band;
        var amount = Amount;
        var radiusSeed = _layer.CornerRadius.TopLeft;
        var dipW = _layer.Bounds.Width;

        _ = Task.Run(() =>
        {
            byte[]? bytes = null;
            int w = 0, h = 0;
            try
            {
                try { System.Threading.Thread.CurrentThread.Priority = System.Threading.ThreadPriority.BelowNormal; } catch { }
                var exclude = Environment.GetEnvironmentVariable("F0_REFRACT_NOEXCLUDE") != "1";
                var swCap = System.Diagnostics.Stopwatch.StartNew();
                var dstW = Math.Max(1, (int)Math.Round(rect.Width * _scale));
                var dstH = Math.Max(1, (int)Math.Round(rect.Height * _scale));
                if (exclude) GlassCapture.Exclude(_hwnd, true);
                try { bytes = DxgiCapture.Grab(rect.X, rect.Y, rect.Width, rect.Height, dstW, dstH); }
                finally { if (exclude) GlassCapture.Exclude(_hwnd, false); }
                if (bytes is not null) { w = dstW; h = dstH; }
                else
                {
                    if (exclude) GlassCapture.Exclude(_hwnd, true);
                    try { bytes = GlassCapture.Grab(rect, _scale, out w, out h); }
                    finally { if (exclude) GlassCapture.Exclude(_hwnd, false); }
                }
                var capMs = swCap.Elapsed.TotalMilliseconds;
                if (bytes is not null && bytes.Length > 64 && Environment.GetEnvironmentVariable("F0_GLASS_STATS") == "1")
                {
                    long sum = 0; int n2 = 0;
                    for (int i = 0; i + 3 < bytes.Length; i += 4096) { sum += bytes[i] + bytes[i + 1] + bytes[i + 2]; n2++; }
                    Luma = n2 > 0 ? sum / (n2 * 3.0) : 0;
                }

                if (bytes is not null && w > 0 && h > 0)
                {
                    // 缩放后像素与 DIP 的比例：把折射参数从 DIP 换算到这一层
                    var sc = dipW > 4 ? (double)w / dipW : 1.0;
                    var swWarp = System.Diagnostics.Stopwatch.StartNew();
                    bytes = GlassCpu.Warp(bytes, w, h, radiusSeed * sc, band * sc, amount * sc);
                    WarpMs = swWarp.Elapsed.TotalMilliseconds;
                    CaptureMs = capMs;
                }
            }
            catch { }

            // Render 优先级：赶在下一帧合成前把新图交上去，省掉最多一整帧
            Dispatcher.UIThread.Post(() =>
            {
                try { if (bytes is not null && w > 0 && h > 0) Push(bytes, w, h); }
                finally { Interlocked.Exchange(ref _busy, 0); }
            }, DispatcherPriority.Render);
        });
    }

    private readonly WriteableBitmap?[] _pool = new WriteableBitmap?[3];
    private int _poolIdx;
    private int _poolW, _poolH;

    private void Push(byte[] bytes, int w, int h)
    {
        try
        {
            if (_poolW != w || _poolH != h)
            {
                for (int i = 0; i < _pool.Length; i++) { _pool[i]?.Dispose(); _pool[i] = null; }
                _poolW = w; _poolH = h;
            }

            var slot = _poolIdx;
            _poolIdx = (_poolIdx + 1) % _pool.Length;

            var bmp = _pool[slot];
            if (bmp is null)
            {
                bmp = new WriteableBitmap(new PixelSize(w, h), new Vector(96, 96),
                    Avalonia.Platform.PixelFormat.Bgra8888, AlphaFormat.Opaque);
                _pool[slot] = bmp;
            }

            using (var fb = bmp.Lock())
            {
                var rowBytes = Math.Min(w * 4, fb.RowBytes);
                for (int row = 0; row < h; row++)
                    System.Runtime.InteropServices.Marshal.Copy(bytes, row * w * 4, fb.Address + row * fb.RowBytes, rowBytes);
            }
            _layer.SetBitmap(bmp);
            _lastPushMs = Environment.TickCount64;
            var cnt = Interlocked.Increment(ref _frameCount);
            var nowMs = Environment.TickCount64;
            if (nowMs - _windowStart >= 1000)
            {
                var fps = cnt * 1000.0 / (nowMs - _windowStart);
                Interlocked.Exchange(ref _frameCount, 0);
                _windowStart = nowMs;
                if (Environment.GetEnvironmentVariable("F0_GLASS_STATS") == "1")
                {
                    try
                    {
                        var dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AI娘集中营-F0");
                        System.IO.Directory.CreateDirectory(dir);
                        System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "glass-stats.log"), DateTime.Now.ToString("HH:mm:ss") + "  fps=" + fps.ToString("0.0") + " cap=" + CaptureMs.ToString("0.0") + "ms warp=" + WarpMs.ToString("0.0") + "ms luma=" + Luma.ToString("0") + " dxgi=" + DxgiCapture.Status + Environment.NewLine);
                    }
                    catch { }
                }
            }
        }
        catch { }
    }
}
