using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;

namespace AIGirlsHubNext;

/// <summary>
/// 镜面高光层：一块跟随指针的柔光斑。
/// 真正的液态玻璃高光不是静态白边，而是一面「会反光的面」——鼠标移到哪，反光就跟到哪。
/// 放在外壳内层、内容层之下，所以不会压住文字。
/// </summary>
public sealed class Specular
{
    private readonly Canvas _layer;
    private readonly Ellipse _blob;
    private double _tx = double.NaN, _ty = double.NaN;
    private double _x, _y;
    private bool _placed;

    private Specular(Canvas layer, Ellipse blob)
    {
        _layer = layer;
        _blob = blob;
    }

    /// <summary>在窗口构造时调用一次。</summary>
    public static void Attach(Control surface, Canvas layer, Ellipse blob)
    {
        try
        {
            var s = new Specular(layer, blob);
            s.Rest();
            layer.LayoutUpdated += (_, _) => { if (!s._placed) { s._placed = true; s.Rest(); } };
            surface.PointerMoved += (_, e) => s.Move(e.GetPosition(layer));
            surface.PointerExited += (_, _) => s.Rest();
        }
        catch { }
    }

    private void Move(Point p)
    {
        _tx = p.X;
        _ty = p.Y;
        if (double.IsNaN(_x)) { _x = _tx; _y = _ty; }
        // 轻微跟随（阻尼 0.35）：直接跟手会显得硬，微拖尾才有玻璃的黏滞感
        Avalonia.Threading.Dispatcher.UIThread.Post(Apply, Avalonia.Threading.DispatcherPriority.Render);
    }

    private void Apply()
    {
        if (double.IsNaN(_tx)) return;
        _x += (_tx - _x) * 0.35;
        _y += (_ty - _y) * 0.35;
        Set(_x, _y);
        if (Math.Abs(_tx - _x) + Math.Abs(_ty - _y) > 0.6)
            Avalonia.Threading.Dispatcher.UIThread.Post(Apply, Avalonia.Threading.DispatcherPriority.Render);
    }

    private void Rest()
    {
        _tx = _ty = double.NaN;
        var w = _layer.Bounds.Width;
        var h = _layer.Bounds.Height;
        if (w <= 1 || h <= 1) { w = 640; h = 480; }
        _x = w * 0.5;
        _y = h * 0.08;
        Set(_x, _y);
    }

    private void Set(double x, double y)
    {
        var bw = _blob.Width > 0 ? _blob.Width : 420;
        var bh = _blob.Height > 0 ? _blob.Height : 260;
        Canvas.SetLeft(_blob, x - bw / 2);
        Canvas.SetTop(_blob, y - bh / 2);
    }
}
