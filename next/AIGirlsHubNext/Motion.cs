using System;
using System.Collections.Generic;
using System.Diagnostics;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace AIGirlsHubNext;

/// <summary>
/// 统一动效系统：时长/缓动 token + 一个全局帧驱动的补间队列。
/// 所有窗口共用这一套，不要再在窗口里各写一遍。
/// 关闭：环境变量 <c>F0_NOANIM=1</c>（无障碍/低配兜底）。
/// </summary>
public static class Motion
{
    public static readonly bool Enabled =
        Environment.GetEnvironmentVariable("F0_NOANIM") != "1";

    // ---- 时长 token（秒）----
    public const double Fast = 0.12;
    public const double Base = 0.20;
    public const double Slow = 0.32;
    public const double Spring = 0.40;

    // ---- 缓动 ----
    public static double Linear(double t) => t;
    public static double OutCubic(double t) => 1 - Math.Pow(1 - t, 3);
    public static double InCubic(double t) => t * t * t;
    public static double InOutCubic(double t) => t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;
    public static double OutQuint(double t) => 1 - Math.Pow(1 - t, 5);

    /// <summary>轻微过冲的「弹一下」（1.0 附近 overshoot ≈ 1.06）。</summary>
    public static double OutBack(double t)
    {
        const double c1 = 1.70158, c3 = c1 + 1;
        var p = t - 1;
        return 1 + c3 * p * p * p + c1 * p * p;
    }

    // ---- 插值 ----
    public static double Lerp(double a, double b, double k) => a + (b - a) * k;

    public static Thickness Lerp(Thickness a, Thickness b, double k) =>
        new(Lerp(a.Left, b.Left, k), Lerp(a.Top, b.Top, k),
            Lerp(a.Right, b.Right, k), Lerp(a.Bottom, b.Bottom, k));

    public static CornerRadius Lerp(CornerRadius a, CornerRadius b, double k) =>
        new(Lerp(a.TopLeft, b.TopLeft, k), Lerp(a.TopRight, b.TopRight, k),
            Lerp(a.BottomRight, b.BottomRight, k), Lerp(a.BottomLeft, b.BottomLeft, k));

    public static Color Lerp(Color a, Color b, double k) => new(
        (byte)Math.Round(Lerp(a.A, b.A, k)),
        (byte)Math.Round(Lerp(a.R, b.R, k)),
        (byte)Math.Round(Lerp(a.G, b.G, k)),
        (byte)Math.Round(Lerp(a.B, b.B, k)));

    // ---- 补间引擎 ----
    private sealed class Tween
    {
        public double T, Dur;
        public Func<double, double> Ease = Linear;
        public Action<double> Apply = _ => { };
        public Action? Done;
        public bool DoneFired;
    }

    private static readonly List<Tween> Tweens = new();
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static DispatcherTimer? _timer;
    private static double _lastTick;

    public static void Run(double duration, Func<double, double>? ease, Action<double> apply, Action? done = null)
    {
        if (!Enabled)
        {
            apply(1);
            done?.Invoke();
            return;
        }
        var tw = new Tween
        {
            Dur = Math.Max(0.001, duration),
            Ease = ease ?? Linear,
            Apply = apply,
            Done = done,
        };
        Tweens.Add(tw);
        EnsureTimer();
    }

    private static void EnsureTimer()
    {
        if (_timer is not null) return;
        _lastTick = Clock.Elapsed.TotalSeconds;
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Render, (_, _) => Tick());
        _timer.Start();
    }

    private static void Tick()
    {
        var now = Clock.Elapsed.TotalSeconds;
        var dt = Math.Clamp(now - _lastTick, 0, 0.1);
        _lastTick = now;
        if (Tweens.Count == 0) { StopIdle(); return; }

        for (int i = Tweens.Count - 1; i >= 0; i--)
        {
            var tw = Tweens[i];
            tw.T += dt;
            var k = Math.Clamp(tw.T / tw.Dur, 0, 1);
            try { tw.Apply(tw.Ease(k)); } catch { }
            if (k >= 1 && !tw.DoneFired)
            {
                tw.DoneFired = true;
                Tweens.RemoveAt(i);
                try { tw.Done?.Invoke(); } catch { }
            }
        }
        if (Tweens.Count == 0) StopIdle();
    }

    /// <summary>没有补间时停掉定时器，别空转。</summary>
    private static void StopIdle()
    {
        try { _timer?.Stop(); } catch { }
        _timer = null;
    }

    // ---- 常用组合 ----

    /// <summary>
    /// 窗口入场：立刻把初态压好（不闪），等 Opened 再补间。
    /// 在构造函数里调用即可。
    /// </summary>
    public static void PopIn(Window w, double dur = Slow, double fromScale = 0.96, double fromOpacity = 0)
    {
        if (w is null) return;
        if (!Enabled) return;
        var scale = new ScaleTransform(fromScale, fromScale);
        w.RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);
        w.RenderTransform = scale;
        w.Opacity = fromOpacity;
        void Start()
        {
            Run(dur, OutCubic, k =>
            {
                w.Opacity = Lerp(fromOpacity, 1, k);
                var s = Lerp(fromScale, 1, k);
                scale.ScaleX = s; scale.ScaleY = s;
            }, () =>
            {
                w.Opacity = 1;
                w.RenderTransform = null;
            });
        }
        if (w.IsVisible) Start();
        else w.Opened += (_, _) => Start();
    }

    /// <summary>淡出 + 轻微缩小，然后真正 Close。</summary>
    public static void CloseAnimated(Window w, double dur = 0.16)
    {
        if (w is null) return;
        var scale = new ScaleTransform(1, 1);
        w.RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);
        w.RenderTransform = scale;
        Run(dur, InCubic, k =>
        {
            w.Opacity = 1 - k;
            var s = 1 - 0.04 * k;
            scale.ScaleX = s; scale.ScaleY = s;
        }, () =>
        {
            try { w.Close(); } catch { }
        });
    }

    /// <summary>元素淡入（用于气泡/卡片等）。</summary>
    public static void FadeIn(Visual v, double dur = Base, double to = 1)
    {
        var from = v.Opacity;
        Run(dur, OutCubic, k => v.Opacity = Lerp(from, to, k));
    }

    public static void FadeOut(Visual v, double dur = Base)
    {
        var from = v.Opacity;
        Run(dur, InCubic, k => v.Opacity = Lerp(from, 0, k));
    }

    /// <summary>逐项入场：给列表项加错峰淡入 + 上移。</summary>
    public static void Stagger(IReadOnlyList<Control> items, double step = 0.024, double dur = Base, double dy = 8)
    {
        if (items.Count == 0) return;
        for (int i = 0; i < items.Count; i++)
        {
            var c = items[i];
            var delay = step * i;
            var move = new TranslateTransform(0, dy);
            c.RenderTransform = move;
            c.Opacity = 0;
            Run(dur + delay, OutCubic, k =>
            {
                var kk = delay <= 0 ? k : Math.Clamp((k * (dur + delay) - delay) / dur, 0, 1);
                c.Opacity = kk;
                move.Y = dy * (1 - kk);
            }, () => { c.Opacity = 1; c.RenderTransform = null; });
        }
    }
}
