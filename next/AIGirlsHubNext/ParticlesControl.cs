using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AIGirlsHubNext;

/// <summary>粒子系统：验证 500 粒子在 Skia 下的 60fps 表现。</summary>
public sealed class ParticlesControl : Control
{
    private readonly List<Particle> _items = new();
    private static readonly Random Rnd = new();
    private readonly SolidColorBrush[] _brushes =
    {
        new(Color.FromArgb(200, 127, 227, 255)),
        new(Color.FromArgb(170, 168, 190, 255)),
        new(Color.FromArgb(140, 255, 255, 255)),
    };

    public int Count { get; private set; }

    /// <summary>只有主窗口才把帧计入 Metrics，避免多开时帧率翻倍。</summary>
    public bool CountsFrames { get; set; } = true;

    public void Seed(int n)
    {
        Count = n;
        _items.Clear();
        for (int i = 0; i < n; i++) _items.Add(NewParticle(true));
        Metrics.Particles = n;
        InvalidateVisual();
    }

    private Particle NewParticle(bool anywhere)
    {
        var w = Math.Max(1, Bounds.Width);
        var h = Math.Max(1, Bounds.Height);
        return new Particle
        {
            X = Rnd.NextDouble() * w,
            Y = anywhere ? Rnd.NextDouble() * h : h + 10,
            Vx = (Rnd.NextDouble() - 0.5) * 40,
            Vy = -(8 + Rnd.NextDouble() * 46),
            R = 1.2 + Rnd.NextDouble() * 2.6,
            Brush = _brushes[Rnd.Next(_brushes.Length)],
            Life = 2.5 + Rnd.NextDouble() * 4.0,
        };
    }

    public void Tick(double dt)
    {
        var w = Bounds.Width; var h = Bounds.Height;
        for (int i = 0; i < _items.Count; i++)
        {
            var p = _items[i];
            p.Y += p.Vy * dt;
            p.X += p.Vx * dt;
            p.Life -= dt;
            if (p.Life <= 0 || p.Y < -20 || p.X < -20 || p.X > w + 20)
                _items[i] = NewParticle(false);
        }
        if (CountsFrames) Metrics.Frame();
        InvalidateVisual();
    }

    public override void Render(DrawingContext ctx)
    {
        base.Render(ctx);
        foreach (var p in _items)
            ctx.FillRectangle(p.Brush, new Rect(p.X - p.R, p.Y - p.R, p.R * 2, p.R * 2));
    }

    private struct Particle
    {
        public double X, Y, Vx, Vy, R, Life;
        public IBrush Brush;
    }
}
