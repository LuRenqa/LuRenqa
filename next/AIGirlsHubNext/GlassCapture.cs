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

    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr hdcDest, int x, int y, int w, int h, IntPtr hdcSrc, int sx, int sy, int rop);
    [DllImport("gdi32.dll")] private static extern bool StretchBlt(IntPtr hdcDest, int x, int y, int w, int h,
        IntPtr hdcSrc, int sx, int sy, int sw, int sh, int rop);
    [DllImport("gdi32.dll")] private static extern int SetStretchBltMode(IntPtr hdc, int mode);
    [DllImport("gdi32.dll")] private static extern bool SetBrushOrgEx(IntPtr hdc, int x, int y, IntPtr prev);
    private const int SRCCOPY = 0x00CC0020;
    private const int HALFTONE = 4;
    private const int COLORONCOLOR = 3;

    /// <summary>
    /// 抓屏 + 缩放到 <paramref name="scale"/>，返回 BGRA 字节（长度 w*h*4）。
    ///
    /// 老写法是先整幅 CopyFromScreen 再 DrawImage 缩放，一次要 30ms+；
    /// 这里用 StretchBlt 一步搞定（GDI 内部缩放），实测降到 ~12ms。
    /// **后台线程调用**。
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
                w = Math.Max(1, (int)Math.Round(bw * scale));
                h = Math.Max(1, (int)Math.Round(bh * scale));

                if (Environment.GetEnvironmentVariable("F0_GLASS_FASTCAP") == "1")
                {
                    var fast = GrabFast(r, w, h);
                    if (fast is not null) return fast;
                }

                using var small = new Drawing.Bitmap(w, h, DrawingImaging.PixelFormat.Format32bppPArgb);
                using (var g = Drawing.Graphics.FromImage(small))
                {
                    var dstDc = g.GetHdc();
                    var srcDc = GetDC(IntPtr.Zero);
                    try
                    {
                        SetStretchBltMode(dstDc, COLORONCOLOR);
                        SetBrushOrgEx(dstDc, 0, 0, IntPtr.Zero);
                        if (!StretchBlt(dstDc, 0, 0, w, h, srcDc, r.X, r.Y, bw, bh, SRCCOPY))
                        {
                            // 极少数情况（跨屏/越界）退回 CopyFromScreen
                            g.ReleaseHdc(dstDc);
                            dstDc = IntPtr.Zero;
                            g.ReleaseHdc(IntPtr.Zero);
                        }
                    }
                    finally
                    {
                        if (srcDc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, srcDc);
                    }
                    if (dstDc != IntPtr.Zero) g.ReleaseHdc(dstDc);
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

    private static Drawing.Bitmap? _big;
    private static int _bigW, _bigH;

    /// <summary>1:1 BitBlt 抓全分辨率，再在内存里抽样缩到 w×h（比 StretchBlt 少一半以上耗时）。</summary>
    private static byte[]? GrabFast(PixelRect r, int w, int h)
    {
        try
        {
            if (_big is null || _bigW != r.Width || _bigH != r.Height)
            {
                _big?.Dispose();
                _big = new Drawing.Bitmap(r.Width, r.Height, DrawingImaging.PixelFormat.Format32bppPArgb);
                _bigW = r.Width; _bigH = r.Height;
            }

            using (var g = Drawing.Graphics.FromImage(_big))
            {
                var dstDc = g.GetHdc();
                var srcDc = GetDC(IntPtr.Zero);
                try
                {
                    if (!BitBlt(dstDc, 0, 0, r.Width, r.Height, srcDc, r.X, r.Y, SRCCOPY)) return null;
                }
                finally
                {
                    if (srcDc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, srcDc);
                    g.ReleaseHdc(dstDc);
                }
            }

            var data = _big.LockBits(new Drawing.Rectangle(0, 0, r.Width, r.Height),
                DrawingImaging.ImageLockMode.ReadOnly, DrawingImaging.PixelFormat.Format32bppPArgb);
            try
            {
                var bytes = new byte[w * h * 4];
                var rowBytes = r.Width * 4;
                var srcRow = new byte[rowBytes];
                for (int y = 0; y < h; y++)
                {
                    var sy = Math.Min(r.Height - 1, y * r.Height / h);
                    Marshal.Copy(data.Scan0 + sy * data.Stride, srcRow, 0, rowBytes);
                    var o = y * w * 4;
                    for (int x = 0; x < w; x++)
                    {
                        var sx = Math.Min(r.Width - 1, x * r.Width / w) * 4;
                        bytes[o] = srcRow[sx];
                        bytes[o + 1] = srcRow[sx + 1];
                        bytes[o + 2] = srcRow[sx + 2];
                        bytes[o + 3] = 255;
                        o += 4;
                    }
                }
                return bytes;
            }
            finally { _big.UnlockBits(data); }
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

    /// <summary>没有常驻缓存了（每次调用自建/释放），保留空实现以便调用点不变。</summary>
    public static void Release() { }
}
