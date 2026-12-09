using System;
using System.Runtime.InteropServices;
using Avalonia;
using Drawing = System.Drawing;
using DrawingImaging = System.Drawing.Imaging;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace AIGirlsHubNext;

/// <summary>
/// 抓取窗口背后的桌面区域，放大后当作「透镜」背景，
/// 用来近似 iOS 液态玻璃的折射放大（图标/文字会被轻微拉伸）。
/// </summary>
public static class ScreenLens
{
    public static WriteableBitmap? Capture(int x, int y, int w, int h, double zoom = 1.0)
    {
        if (w <= 0 || h <= 0 || w > 8000 || h > 8000) return null;
        try
        {
            // 以窗口中心为焦点，多抓一圈再放大，避免边缘出现空白
            var pad = (int)Math.Round(Math.Max(w, h) * 0.06);
            var sw = w + pad * 2;
            var sh = h + pad * 2;
            var sx = x - pad;
            var sy = y - pad;

            using var bmp = new Drawing.Bitmap(sw, sh, DrawingImaging.PixelFormat.Format32bppPArgb);
            using (var g = Drawing.Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(sx, sy, 0, 0, new Drawing.Size(sw, sh), Drawing.CopyPixelOperation.SourceCopy);
            }

            var target = new WriteableBitmap(new PixelSize(w, h), new Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, AlphaFormat.Premul);
            using var fb = target.Lock();
            var rows = sw;
            var data = bmp.LockBits(new Drawing.Rectangle(0, 0, sw, sh), DrawingImaging.ImageLockMode.ReadOnly, DrawingImaging.PixelFormat.Format32bppPArgb);
            try
            {
                var dst = fb.Address;
                var srcRow = data.Scan0;
                var bytesPerPixel = 4;
                var srcStride = data.Stride;
                // 居中裁剪到窗口尺寸（相当于放大 pad 后的区域）
                for (int row = 0; row < h; row++)
                {
                    var srcY = row + pad;
                    if (srcY >= sh) break;
                    var src = srcRow + srcY * srcStride + pad * bytesPerPixel;
                    var dstRow = dst + row * fb.RowBytes;
                    var copyBytes = Math.Min(w * bytesPerPixel, fb.RowBytes);
                    CopyMemory(dstRow, src, (IntPtr)copyBytes);
                }
            }
            finally
            {
                bmp.UnlockBits(data);
            }
            return target;
        }
        catch { return null; }
    }

    [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")]
    private static extern void CopyMemory(IntPtr dest, IntPtr src, IntPtr count);
}
