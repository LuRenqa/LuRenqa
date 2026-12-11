using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace AIGirlsHubNext;

/// <summary>
/// 折射玻璃层：显示 <see cref="GlassCapture"/> 抓到的「窗口背后的桌面」。
///
/// 透镜位移在取样阶段（后台线程）就算进像素里了（见 <see cref="GlassCapture.Warp"/>），
/// 这里只负责一次性把图贴上去——不要在 Render 里做分格缩放：
/// 那样每帧会产生上百次缩放绘制，Skia 的临时表面会把内存顶到 700MB+、帧率掉到 30。
/// </summary>
public sealed class LiquidGlass : Control
{
    private WriteableBitmap? _src;

    public WriteableBitmap? Source
    {
        get => _src;
        set { _src = value; InvalidateVisual(); }
    }

    /// <summary>圆角裁剪半径，跟外壳一致（最大化时为 0）。</summary>
    public double Radius { get; set; } = 18;

    public LiquidGlass()
    {
        IsHitTestVisible = false;
        try { RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.LowQuality); } catch { }
    }

    public override void Render(DrawingContext ctx)
    {
        var src = _src;
        var b = Bounds;
        if (src is null || b.Width < 2 || b.Height < 2) return;

        using var clip = ctx.PushClip(new RoundedRect(new Rect(b.Size), Math.Max(0, Radius)));
        ctx.DrawImage(src, new Rect(0, 0, src.PixelSize.Width, src.PixelSize.Height), new Rect(b.Size));
    }
}
