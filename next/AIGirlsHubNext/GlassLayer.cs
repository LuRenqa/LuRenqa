using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace AIGirlsHubNext;

/// <summary>
/// 液态玻璃面板：显示 <see cref="DesktopFeeder"/> 算好的「已经折射过的实时桌面」，
/// 再加一层染色和边缘高光。
///
/// 这里**故意**不用 Skia 自定义绘制：在真实窗口上切画布矩阵会和合成器打架
/// （画布变换泄漏 / 窗口内容整体缩小），而且和 WDA_EXCLUDEFROMCAPTURE 叠在一起会撕裂。
/// 现在只是一张普通的 Avalonia 位图。
/// </summary>
public sealed class GlassLayer : Control
{
    private WriteableBitmap? _bitmap;

    /// <summary>圆角半径（DIP）。</summary>
    public CornerRadius CornerRadius { get; set; } = new(18);

    /// <summary>压在图上的染色（保证文字可读）。</summary>
    public Color Tint { get; set; } = Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF);

    /// <summary>边缘高光不透明度。</summary>
    public double EdgeOpacity { get; set; } = 0.55;

    public GlassLayer()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
    }

    public bool HasBitmap => _bitmap is not null;

    public void SetBitmap(WriteableBitmap? bmp)
    {
        _bitmap = bmp;
        InvalidateVisual();
    }

    public override void Render(DrawingContext ctx)
    {
        var b = Bounds;
        if (b.Width < 4 || b.Height < 4) return;

        var rect = new Rect(b.Size);
        var radius = Math.Max(0, Math.Min(CornerRadius.TopLeft, Math.Min(b.Width, b.Height) * 0.5));

        using var clip = ctx.PushClip(new RoundedRect(rect, radius));

        if (_bitmap is not null)
        {
            try { ctx.DrawImage(_bitmap, rect); } catch { }
        }

        if (Tint.A > 0)
            ctx.FillRectangle(new SolidColorBrush(Tint), rect);

        // 边缘一圈高光
        if (EdgeOpacity > 0.01)
        {
            var pen = new Pen(new SolidColorBrush(Color.FromArgb((byte)Math.Clamp(EdgeOpacity * 255, 0, 255), 255, 255, 255)), 1.2);
            ctx.DrawRectangle(null, pen, new RoundedRect(rect.Deflate(0.7), radius));
        }
    }
}
