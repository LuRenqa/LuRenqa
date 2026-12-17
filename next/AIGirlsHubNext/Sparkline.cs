using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AIGirlsHubNext;

/// <summary>极简折线：固定容量环形历史，自动按 min/max 缩放。</summary>
public sealed class Sparkline : Control
{
    private readonly List<double> _values = new();
    public int Capacity { get; set; } = 60;
    public double Min { get; set; } = 0;
    public double Max { get; set; } = 100;
    public Color Stroke { get; set; } = Color.Parse("#FF5CE1E6");

    public void Push(double v)
    {
        _values.Add(v);
        while (_values.Count > Capacity) _values.RemoveAt(0);
        InvalidateVisual();
    }

    /// <summary>直接替换整段历史（外部已有历史缓冲时用）。</summary>
    public void Set(IList<double> values, double? min = null, double? max = null)
    {
        _values.Clear();
        _values.AddRange(values);
        if (min.HasValue) Min = min.Value;
        if (max.HasValue) Max = max.Value;
        InvalidateVisual();
    }

    /// <summary>清空历史（切小窗时用）。</summary>
    public void Clear()
    {
        _values.Clear();
        InvalidateVisual();
    }

    public override void Render(DrawingContext ctx)
    {
        base.Render(ctx);
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w <= 2 || h <= 2 || _values.Count < 2) return;

        var min = Min;
        var max = Max;
        foreach (var v in _values) { if (v < min) min = v; if (v > max) max = v; }
        var span = Math.Max(0.001, max - min);

        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            bool first = true;
            for (int i = 0; i < _values.Count; i++)
            {
                // 按当前点数铺满整宽（否则刚开始只有左边一小截）
                var x = _values.Count > 1 ? w * i / (_values.Count - 1) : 0;
                var y = h - (h - 4) * ((_values[i] - min) / span) - 2;
                var p = new Point(Math.Min(w, x), y);
                if (first) { g.BeginFigure(p, false); first = false; }
                else g.LineTo(p);
            }
        }
        ctx.DrawGeometry(null, new Pen(new SolidColorBrush(Stroke), 1.6), geo);
    }
}
