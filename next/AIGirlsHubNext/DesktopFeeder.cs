using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Threading;
using SkiaSharp;

namespace AIGirlsHubNext;

/// <summary>
/// 实时桌面供料：把窗口背后那一块屏幕按 ~14fps 抓下来喂给 <see cref="GlassLayer"/>，
/// 让玻璃折射的是**活的桌面**，而不是一张固定图。
///
/// · 抓屏和缩放都在后台线程，UI 线程只做 memcpy；
/// · 抓之前先把自己排除出屏幕捕获（WDA_EXCLUDEFROMCAPTURE），否则会抓到自己 → 无限套娃；
/// · 代价：开启期间本窗口不会被截图/录屏拍到，所以它是开关项。
/// </summary>
public sealed class DesktopFeeder
{
    private readonly GlassLayer _layer;
    private readonly Func<PixelRect?> _rectProvider;

    private IntPtr _hwnd;
    private CancellationTokenSource? _cts;
    private int _busy;
    private SKBitmap? _bmp;
    private double _scale = 0.5;

    public DesktopFeeder(GlassLayer layer, Func<PixelRect?> rectProvider)
    {
        _layer = layer;
        _rectProvider = rectProvider;
    }

    public bool Running => _cts is not null;

    /// <summary>抓屏倍率：0.5 够用（透镜本来就柔），越小越省 CPU。</summary>
    public double Scale
    {
        get => _scale;
        set => _scale = Math.Clamp(value, 0.2, 1.0);
    }

    /// <summary>刷新间隔（毫秒）。默认 70ms ≈ 14fps。</summary>
    public int IntervalMs { get; set; } = 70;

    public void Start(IntPtr hwnd)
    {
        _hwnd = hwnd;
        if (_cts is not null) return;
        if (hwnd != IntPtr.Zero && Environment.GetEnvironmentVariable("F0_REFRACT_NOEXCLUDE") != "1")
            GlassCapture.Exclude(hwnd, true);

        _layer.Fit = GlassFit.Fill;
        _layer.FillImage = null;

        _cts = new CancellationTokenSource();
        _ = Loop(_cts.Token);
    }

    /// <summary>自己转的循环：比 DispatcherTimer 稳，间隔可控，退出干净。</summary>
    private async Task Loop(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try { Pump(); } catch { }
            try { await Task.Delay(Math.Clamp(IntervalMs, 16, 500), token); }
            catch { return; }
        }
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        _cts?.Dispose();
        _cts = null;
        if (_hwnd != IntPtr.Zero) GlassCapture.Exclude(_hwnd, false);
        _hwnd = IntPtr.Zero;
        _layer.Source = null;
        _bmp = null;
        GlassCapture.Release();
    }

    private void Pump()
    {
        if (!_layer.IsVisible) return;
        if (_rectProvider() is not { } rect) return;
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;

        _ = Task.Run(() =>
        {
            byte[]? bytes = null;
            int w = 0, h = 0;
            try { bytes = GlassCapture.Grab(rect, _scale, out w, out h); }
            catch { }
            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    if (bytes is not null && w > 0 && h > 0) Apply(bytes, w, h);
                }
                finally { Interlocked.Exchange(ref _busy, 0); }
            });
        });
    }

    private void Apply(byte[] bytes, int w, int h)
    {
        // 每帧一块**新的**位图：绝不能写进渲染线程正在采样的那块
        // （复用缓冲 = 边写边采样 → 画面撕裂成横条，用户截图里的“缩放 BUG”就是这个）
        SKBitmap bmp;
        try
        {
            bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
            var dst = bmp.GetPixels();
            if (dst == IntPtr.Zero) return;
            var n = Math.Min(bytes.Length, w * h * 4);
            System.Runtime.InteropServices.Marshal.Copy(bytes, 0, dst, n);
        }
        catch { return; }

        _bmp = bmp;                  // 只保留最后一帧的托管引用
        _layer.Source = bmp;         // 换引用 → 层里会重建 SKImage
        _layer.SourceVersion++;

        if (Environment.GetEnvironmentVariable("F0_REFRACT_DEBUG") == "1")
        {
            long sum = 0; var n = 0;
            for (int i = 0; i < bytes.Length - 3; i += 4 * 97) { sum += bytes[i] + bytes[i + 1] + bytes[i + 2]; n += 3; }
            GlassLayer.GlassLog($"cap={w}x{h} avg={(n == 0 ? 0 : sum / n)}");
        }
    }
}
