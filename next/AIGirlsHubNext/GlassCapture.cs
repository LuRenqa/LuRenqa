using System;
using System.Runtime.InteropServices;
using System.Threading;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Drawing = System.Drawing;
using DrawingImaging = System.Drawing.Imaging;

namespace AIGirlsHubNext;

/// <summary>
/// 真·折射液态玻璃的取样层。
///
/// 原理：先用 <c>SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE)</c> 把自己从「屏幕捕获」里排除，
/// 于是抓屏抓到的是窗口背后的真实桌面；把这张图按透镜映射画回窗口内层，
/// 边缘放大 + 跟随高光，就有了 iOS 那种「玻璃把桌面图标拉歪」的观感。
///
/// 性能要点：抓屏一次约 20ms、缩放一次约 14ms，**不能**放在 UI 线程上跑，
/// 否则桌宠帧率会被拖到 20fps。这里只负责产出字节缓冲，交给调用方在后台线程循环。
///
/// 代价（重要）：开了这个模式，本窗口不会被截图/录屏工具捕获（OBS、Win+Shift+S 都拍不到）。
/// 所以它是可开关项，默认关闭。
/// </summary>
public static class GlassCapture
{
    public const uint WDA_NONE = 0x00000000;
    public const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    /// <summary>把窗口排除出屏幕捕获（Win10 2004+）。失败返回 false。</summary>
    public static bool Exclude(IntPtr hwnd, bool on)
    {
        if (hwnd == IntPtr.Zero) return false;
        try { return SetWindowDisplayAffinity(hwnd, on ? WDA_EXCLUDEFROMCAPTURE : WDA_NONE); }
        catch { return false; }
    }

    public static bool TryGetRect(IntPtr hwnd, out PixelRect rect)
    {
        rect = default;
        if (hwnd == IntPtr.Zero) return false;
        try
        {
            if (!GetWindowRect(hwnd, out var r)) return false;
            var w = r.Right - r.Left;
            var h = r.Bottom - r.Top;
            if (w <= 0 || h <= 0 || w > 8000 || h > 8000) return false;
            rect = new PixelRect(r.Left, r.Top, w, h);
            return true;
        }
        catch { return false; }
    }

    private static readonly object Gate = new();
    private static Drawing.Bitmap? _full;
    private static Drawing.Graphics? _g;
    private static int _fw, _fh;

    /// <summary>
    /// 抓取屏幕区域并缩到 <paramref name="scale"/> 倍，返回 BGRA 字节（长度 = w*h*4）。
    /// **后台线程调用**；内部有锁，多个窗口同时开折射也不会互相踩。
    /// </summary>
    public static byte[]? Grab(PixelRect r, double scale, out int w, out int h)
    {
        w = h = 0;
        try
        {
            var bw = r.Width;
            var bh = r.Height;
            if (bw <= 0 || bh <= 0 || bw > 8000 || bh > 8000) return null;

            lock (Gate)
            {
                if (_full is null || _fw != bw || _fh != bh)
                {
                    _g?.Dispose();
                    _full?.Dispose();
                    _full = new Drawing.Bitmap(bw, bh, DrawingImaging.PixelFormat.Format32bppPArgb);
                    _g = Drawing.Graphics.FromImage(_full);
                    _fw = bw; _fh = bh;
                }

                _g!.CopyFromScreen(r.X, r.Y, 0, 0, new Drawing.Size(bw, bh), Drawing.CopyPixelOperation.SourceCopy);

                w = Math.Max(1, (int)Math.Round(bw * scale));
                h = Math.Max(1, (int)Math.Round(bh * scale));

                using var small = new Drawing.Bitmap(w, h, DrawingImaging.PixelFormat.Format32bppPArgb);
                using (var g2 = Drawing.Graphics.FromImage(small))
                {
                    g2.InterpolationMode = Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                    g2.PixelOffsetMode = Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    g2.DrawImage(_full, 0, 0, w, h);
                }

                var bytes = new byte[w * h * 4];
                var data = small.LockBits(new Drawing.Rectangle(0, 0, w, h),
                    DrawingImaging.ImageLockMode.ReadOnly, DrawingImaging.PixelFormat.Format32bppPArgb);
                try
                {
                    for (int row = 0; row < h; row++)
                        Marshal.Copy(data.Scan0 + row * data.Stride, bytes, row * w * 4, w * 4);
                }
                finally { small.UnlockBits(data); }
                return bytes;
            }
        }
        catch { return null; }
    }

    /// <summary>把字节写进复用的位图（UI 线程调用，1ms 级）。</summary>
    public static bool Blit(WriteableBitmap bmp, byte[] bytes, int w, int h)
    {
        try
        {
            if (bmp.PixelSize.Width != w || bmp.PixelSize.Height != h) return false;
            using var fb = bmp.Lock();
            var rowBytes = Math.Min(w * 4, fb.RowBytes);
            for (int row = 0; row < h; row++)
                Marshal.Copy(bytes, row * w * 4, fb.Address + row * fb.RowBytes, rowBytes);
            return true;
        }
        catch { return false; }
    }

    private static byte[]? _scratch;

    /// <summary>
    /// 透镜位移：中心不动，越靠边放大越多（切比雪夫距离 + smoothstep，无接缝）。
    /// 在取样阶段（后台线程）直接算进像素，Render 里就只剩一次贴图。
    /// </summary>
    public static void Warp(byte[] px, int w, int h, double gain, double falloff)
    {
        if (gain <= 0.001 || w < 8 || h < 8) return;
        if (falloff < 0) falloff = 0;
        if (falloff > 0.95) falloff = 0.95;
        if (_scratch is null || _scratch.Length < px.Length) _scratch = new byte[px.Length];
        Buffer.BlockCopy(px, 0, _scratch, 0, px.Length);
        var src = _scratch;

        var cx = w / 2.0;
        var cy = h / 2.0;
        var inv = 1.0 / Math.Max(0.001, 1 - falloff);

        for (int y = 0; y < h; y++)
        {
            var py = y + 0.5;
            var v = (py - cy) / cy;
            var row = y * w * 4;
            var av = Math.Abs(v);
            for (int x = 0; x < w; x++)
            {
                var px0 = x + 0.5;
                var u = (px0 - cx) / cx;
                var r = Math.Max(Math.Abs(u), av);
                if (r <= falloff) continue;

                var t = Math.Min(1, (r - falloff) * inv);
                var m = 1 + gain * t * t * (3 - 2 * t);

                var sx = cx + (px0 - cx) / m;
                var sy = cy + (py - cy) / m;

                var x0 = (int)sx; var y0 = (int)sy;
                if (x0 < 0) x0 = 0; if (y0 < 0) y0 = 0;
                if (x0 > w - 2) x0 = w - 2; if (y0 > h - 2) y0 = h - 2;
                var fx = sx - x0; var fy = sy - y0;
                if (fx < 0) fx = 0; if (fy < 0) fy = 0;
                if (fx > 1) fx = 1; if (fy > 1) fy = 1;

                var i00 = (y0 * w + x0) * 4;
                var i10 = i00 + 4;
                var i01 = i00 + w * 4;
                var i11 = i01 + 4;

                var w00 = (1 - fx) * (1 - fy);
                var w10 = fx * (1 - fy);
                var w01 = (1 - fx) * fy;
                var w11 = fx * fy;

                var o = row + x * 4;
                for (int c = 0; c < 4; c++)
                {
                    var val = src[i00 + c] * w00 + src[i10 + c] * w10 + src[i01 + c] * w01 + src[i11 + c] * w11;
                    px[o + c] = (byte)(val > 255 ? 255 : val < 0 ? 0 : (int)(val + 0.5));
                }
            }
        }
    }

    public static WriteableBitmap NewBitmap(int w, int h) =>
        new(new PixelSize(Math.Max(1, w), Math.Max(1, h)), new Vector(96, 96),
            Avalonia.Platform.PixelFormat.Bgra8888, AlphaFormat.Premul);

    /// <summary>窗口关闭时释放缓存。</summary>
    public static void Release()
    {
        try { _g?.Dispose(); } catch { }
        try { _full?.Dispose(); } catch { }
        _g = null; _full = null; _fw = _fh = 0;
    }
}
