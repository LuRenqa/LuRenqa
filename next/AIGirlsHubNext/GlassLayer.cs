using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;

namespace AIGirlsHubNext;

public enum GlassFit
{
    /// <summary>铺满（抓屏桌面 / 已合成图：1:1 贴合控件）。</summary>
    Fill,
    /// <summary>等比居中（角色壁纸：不裁头去尾）。</summary>
    Uniform,
}

/// <summary>
/// 液态玻璃层：把背板图（角色壁纸 / 抓到的桌面）通过 SKSL 运行时着色器
/// 做「圆角透镜折射 + 色散 + 边缘高光 + 跟随指针的交互高光」，全部在 Skia 上算。
///
/// 壁纸模式会先合成一张「铺底（Cover 模糊）+ 主体（Uniform）」的整幅图，
/// 再让透镜去掰这张图——否则面板两侧是空白，边缘没东西可折射，看起来跟没开一样。
/// </summary>
public sealed class GlassLayer : Control
{
    private SKBitmap? _source;
    private int _sourceVersion;
    private SKImage? _image;
    private int _imageVersion = -1;

    private SKImage? _composite;
    private string _compositeKey = "";

    public GlassLayer()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
    }

    // ── 背板 ────────────────────────────────────────────────
    public SKBitmap? Source
    {
        get => _source;
        set
        {
            if (ReferenceEquals(_source, value)) return;
            _source = value;
            _sourceVersion++;
            InvalidateVisual();
        }
    }

    /// <summary>抓屏每帧更新时自增，触发重建 SKImage。</summary>
    public int SourceVersion
    {
        get => _sourceVersion;
        set { _sourceVersion = value; InvalidateVisual(); }
    }

    public GlassFit Fit { get; set; } = GlassFit.Fill;

    /// <summary>壁纸模式的铺底图（同一张壁纸的极小缩略图 = 免费高斯模糊）。</summary>
    public SKImage? FillImage { get; set; }
    public double FillOpacity { get; set; } = 0.95;
    public double FillDarken { get; set; } = 0.30;

    // ── 玻璃参数 ────────────────────────────────────────────
    private CornerRadius _cornerRadius = new(18);
    public CornerRadius CornerRadius
    {
        get => _cornerRadius;
        set { _cornerRadius = value; InvalidateVisual(); }
    }

    public double RefractionHeight { get; set; } = 38;
    public double RefractionAmount { get; set; } = 22;
    public double DepthEffect { get; set; } = 0.4;
    public double Dispersion { get; set; } = 0.75;

    public Color Tint { get; set; } = Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF);
    public Color Surface { get; set; } = Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF);

    public Color HighlightColor { get; set; } = Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF);
    public double HighlightWidth { get; set; } = 1.1;
    public double HighlightOpacity { get; set; } = 0.9;
    public double HighlightAngleDeg { get; set; } = 90;
    public double HighlightFalloff { get; set; } = 1.15;

    // ── 交互 ────────────────────────────────────────────────
    private Point? _pointer;
    public Point? Pointer
    {
        get => _pointer;
        set { _pointer = value; InvalidateVisual(); }
    }

    public double PressProgress { get; set; }
    public bool ShowInteractiveHighlight { get; set; } = true;

    public bool IsLive => Source is not null && GlassShaders.LensEffect is not null;

    public override void Render(DrawingContext ctx)
    {
        var b = Bounds;
        if (b.Width < 4 || b.Height < 4) return;

        double scale = 1;
        try { scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1; } catch { }
        if (scale <= 0.01) scale = 1;

        int wDev = (int)Math.Round(b.Width * scale);
        int hDev = (int)Math.Round(b.Height * scale);

        var image = EnsureBackdrop(wDev, hDev, (float)scale);
        if (image is null) return;

        ctx.Custom(new Op(
            new Rect(b.Size),
            image,
            CornerRadius,
            RefractionHeight,
            RefractionAmount,
            DepthEffect,
            Dispersion,
            Tint,
            Surface,
            HighlightOpacity,
            HighlightWidth,
            HighlightAngleDeg,
            HighlightFalloff,
            _pointer,
            PressProgress,
            ShowInteractiveHighlight));
    }

    /// <summary>
    /// 生成透镜要采样的那张图。
    /// 有铺底 → 合成「Cover 模糊底 + Uniform 主体」的整幅设备像素图；
    /// 没铺底 → 直接用背板（抓屏就是这样，1:1 贴合）。
    /// </summary>
    private SKImage? EnsureBackdrop(int wDev, int hDev, float scale)
    {
        if (_source is null) return null;

        if (FillImage is null)
        {
            return Fit == GlassFit.Fill ? EnsurePlain() : BuildComposite(wDev, hDev, scale, Fit);
        }
        return BuildComposite(wDev, hDev, scale, GlassFit.Uniform);
    }

    private SKImage? EnsurePlain()
    {
        if (_image is not null && _imageVersion == _sourceVersion) return _image;
        _image?.Dispose();
        _image = null;
        try { _image = SKImage.FromBitmap(_source!); } catch { _image = null; }
        _imageVersion = _sourceVersion;
        return _image;
    }

    private SKImage? BuildComposite(int wDev, int hDev, float scale, GlassFit bodyFit)
    {
        var key = $"{wDev}x{hDev}|{_sourceVersion}|{bodyFit}|{FillImage?.Handle ?? IntPtr.Zero}";
        if (_composite is not null && _compositeKey == key) return _composite;
        if (wDev < 4 || hDev < 4) return null;

        try
        {
            var info = new SKImageInfo(wDev, hDev, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var surface = SKSurface.Create(info);
            if (surface is null) return null;
            var c = surface.Canvas;
            c.Clear(SKColors.Transparent);

            float w = wDev, h = hDev;
            float imgW = _source!.Width, imgH = _source.Height;

            // 1) 铺底：Cover 放大 + 柔化 + 压暗
            if (FillImage is not null)
            {
                float fitC = Math.Max(w / FillImage.Width, h / FillImage.Height);
                float fw = FillImage.Width * fitC, fh = FillImage.Height * fitC;
                float fox = (w - fw) * 0.5f, foy = (h - fh) * 0.5f;
                using var fp = new SKPaint
                {
                    IsAntialias = true,
                    FilterQuality = SKFilterQuality.High,
                    Color = new SKColor(255, 255, 255, (byte)Math.Clamp(255 * FillOpacity, 0, 255)),
                };
                c.DrawImage(FillImage, SKRect.Create(fox, foy, fw, fh), fp);

                if (FillDarken > 0.001)
                {
                    using var dp = new SKPaint
                    {
                        Color = new SKColor(10, 12, 20, (byte)Math.Clamp(255 * FillDarken, 0, 255)),
                    };
                    c.DrawRect(SKRect.Create(0, 0, w, h), dp);
                }
            }

            // 2) 主体
            using var src = SKImage.FromBitmap(_source);
            if (src is null) return null;

            SKRect dst;
            if (bodyFit == GlassFit.Fill)
            {
                dst = SKRect.Create(0, 0, w, h);
            }
            else
            {
                float fit = Math.Min(w / imgW, h / imgH);
                float dw = imgW * fit, dh = imgH * fit;
                dst = SKRect.Create((w - dw) * 0.5f, (h - dh) * 0.5f, dw, dh);
            }

            using (var bp = new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.High })
            {
                c.DrawImage(src, dst, bp);
            }

            var img = surface.Snapshot();
            _composite?.Dispose();
            _composite = img;
            _compositeKey = key;
            return _composite;
        }
        catch { return null; }
    }

    private static DateTime _lastLog;
    internal static void GlassLog(string msg)
    {
        var now = DateTime.UtcNow;
        if ((now - _lastLog).TotalMilliseconds < 500) return;
        _lastLog = now;
        try
        {
            var dir = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AI娘集中营-F0");
            System.IO.Directory.CreateDirectory(dir);
            System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "glass.log"),
                $"{DateTime.Now:HH:mm:ss.fff} {msg}{Environment.NewLine}");
        }
        catch { }
    }

    /// <summary>把背板缩成一张很小的图，放大后就是柔和铺底（免费的高斯模糊）。</summary>
    public static SKImage? MakeFill(SKBitmap src)
    {
        try
        {
            int tw = 96;
            int th = Math.Max(1, (int)Math.Round(96.0 * src.Height / Math.Max(1, src.Width)));
            var small = new SKBitmap(new SKImageInfo(tw, th, SKColorType.Bgra8888, SKAlphaType.Premul));
            using (var c = new SKCanvas(small))
            {
                c.Clear(SKColors.Black);
                using var p = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true };
                c.DrawBitmap(src, new SKRect(0, 0, tw, th), p);
            }
            return SKImage.FromBitmap(small);
        }
        catch { return null; }
    }

    private static float[] Radii(CornerRadius cr, float max, float scale = 1f)
    {
        static float C(double v, float m) => (float)Math.Clamp(v, 0, m);
        return new[] { C(cr.TopLeft, max) * scale, C(cr.TopRight, max) * scale, C(cr.BottomRight, max) * scale, C(cr.BottomLeft, max) * scale };
    }

    private static SKPath RoundPath(SKRect rect, float[] radii)
    {
        using var rr = new SKRoundRect();
        rr.SetRectRadii(rect, new[]
        {
            new SKPoint(radii[0], radii[0]),
            new SKPoint(radii[1], radii[1]),
            new SKPoint(radii[2], radii[2]),
            new SKPoint(radii[3], radii[3]),
        });
        var path = new SKPath();
        path.AddRoundRect(rr, SKPathDirection.Clockwise);
        return path;
    }

    private sealed class Op : ICustomDrawOperation
    {
        private readonly Rect _bounds;
        private readonly SKImage _image;      // 已合成的整幅设备像素图
        private readonly CornerRadius _corner;
        private readonly double _refractionHeight, _refractionAmount, _depth, _dispersion;
        private readonly Color _tint, _surface;
        private readonly double _hlWidth, _hlOpacity, _hlAngle, _hlFalloff;
        private readonly Point? _pointer;
        private readonly double _press;
        private readonly bool _showInteractive;

        public Op(Rect bounds, SKImage image, CornerRadius corner,
            double refractionHeight, double refractionAmount, double depth, double dispersion,
            Color tint, Color surface, double hlOpacity, double hlWidth,
            double hlAngle, double hlFalloff, Point? pointer, double press, bool showInteractive)
        {
            _bounds = bounds;
            _image = image;
            _corner = corner;
            _refractionHeight = refractionHeight;
            _refractionAmount = refractionAmount;
            _depth = depth;
            _dispersion = dispersion;
            _tint = tint;
            _surface = surface;
            _hlWidth = hlWidth;
            _hlOpacity = hlOpacity;
            _hlAngle = hlAngle;
            _hlFalloff = hlFalloff;
            _pointer = pointer;
            _press = press;
            _showInteractive = showInteractive;
        }

        public Rect Bounds => _bounds;
        public bool HitTest(Point p) => false;
        public bool Equals(ICustomDrawOperation? other) => false;
        public void Dispose() { }

        public void Render(ImmediateDrawingContext context)
        {
            var feature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (feature is null) return;
            using var lease = feature.Lease();
            var canvas = lease.SkCanvas;

            float wDip = (float)_bounds.Width;
            float hDip = (float)_bounds.Height;
            if (wDip < 2 || hDip < 2) return;

            // ⚠ 运行时着色器收到的 coord 是「设备像素」，不是 DIP。
            // 把画布切到「控件原点为 (0,0) 的设备像素坐标系」，尺寸/圆角/折射量全部按 DPI 缩放。
            var ctm = canvas.TotalMatrix;
            float scaleX = Math.Abs(ctm.ScaleX) < 0.01f ? 1f : ctm.ScaleX;
            float scaleY = Math.Abs(ctm.ScaleY) < 0.01f ? 1f : ctm.ScaleY;
            var origin = ctm.MapPoint(new SKPoint(0, 0));

            float w = wDip * scaleX;
            float h = hDip * scaleY;
            float s = scaleX;

            canvas.Save();
            canvas.SetMatrix(SKMatrix.CreateTranslation(origin.X, origin.Y));

            try
            {
                float maxRadius = Math.Min(w, h) * 0.5f;
                var radii = Radii(_corner, maxRadius / s, s);
                var rect = SKRect.Create(0, 0, w, h);
                using var path = RoundPath(rect, radii);

                canvas.ClipPath(path, SKClipOperation.Intersect, true);

                // 合成图是设备像素 1:1，直接按控件尺寸贴
                using var imageShader = SKShader.CreateImage(_image, SKShaderTileMode.Clamp,
                    SKShaderTileMode.Clamp, SKMatrix.CreateScale(
                        _image.Width / w, _image.Height / h));
                if (imageShader is null) return;

                SKShader glass = imageShader;
                SKShader lens = null;
                try
                {
                    var lensEffect = GlassShaders.LensEffect;
                    if (lensEffect is not null && _refractionHeight > 0.5 && Math.Abs(_refractionAmount) > 0.5)
                    {
                        var u = new SKRuntimeEffectUniforms(lensEffect);
                        u["size"] = new[] { w, h };
                        u["cornerRadii"] = radii;
                        u["refractionHeight"] = (float)Math.Clamp(_refractionHeight * s, 0, Math.Min(w, h) * 0.5);
                        u["refractionAmount"] = -(float)(_refractionAmount * s);
                        u["depthEffect"] = (float)_depth;
                        u["chromaticAberration"] = (float)_dispersion;
                        u["imageRect"] = new[] { 0f, 0f, w, h };

                        var children = new SKRuntimeEffectChildren(lensEffect);
                        children["content"] = imageShader;

                        lens = lensEffect.ToShader(false, u, children);
                        if (lens is not null) glass = lens;
                    }

                    using (var paint = new SKPaint { Shader = glass, IsAntialias = true })
                    {
                        canvas.DrawRect(rect, paint);
                    }
                }
                finally
                {
                    lens?.Dispose();
                }

                if (_tint.A > 0)
                {
                    using var tintPaint = new SKPaint
                    {
                        Color = new SKColor(_tint.R, _tint.G, _tint.B, _tint.A),
                        Style = SKPaintStyle.Fill,
                        IsAntialias = true,
                    };
                    canvas.DrawRect(rect, tintPaint);
                }
                if (_surface.A > 0)
                {
                    using var surfacePaint = new SKPaint
                    {
                        Color = new SKColor(_surface.R, _surface.G, _surface.B, _surface.A),
                        Style = SKPaintStyle.Fill,
                        IsAntialias = true,
                    };
                    canvas.DrawRect(rect, surfacePaint);
                }

                var hlEffect = GlassShaders.HighlightEffect;
                if (hlEffect is not null && _hlWidth > 0.001 && _hlOpacity > 0.001)
                {
                    var u = new SKRuntimeEffectUniforms(hlEffect);
                    u["size"] = new[] { w, h };
                    u["cornerRadii"] = radii;
                    u["color"] = new[] { 1f, 1f, 1f, (float)Math.Clamp(_hlOpacity, 0, 1) };
                    u["angle"] = (float)(_hlAngle * Math.PI / 180.0);
                    u["falloff"] = (float)Math.Clamp(_hlFalloff, 0, 8);

                    var children = new SKRuntimeEffectChildren(hlEffect);
                    using var shader = hlEffect.ToShader(false, u, children);
                    if (shader is not null)
                    {
                        using var paint = new SKPaint
                        {
                            Shader = shader,
                            IsAntialias = true,
                            BlendMode = SKBlendMode.Plus,
                            Style = SKPaintStyle.Stroke,
                            StrokeJoin = SKStrokeJoin.Round,
                            StrokeCap = SKStrokeCap.Round,
                            StrokeWidth = Math.Max(1f, (float)_hlWidth * 2f * s),
                        };
                        canvas.DrawPath(path, paint);
                    }
                }

                var itEffect = GlassShaders.InteractiveEffect;
                if (_showInteractive && itEffect is not null && (_pointer is not null || _press > 0.001))
                {
                    float progress = (float)Math.Clamp(_press, 0, 1);
                    var posDip = _pointer ?? new Point(wDip * 0.5, hDip * 0.12);
                    {
                        var u = new SKRuntimeEffectUniforms(itEffect);
                        u["size"] = new[] { w, h };
                        u["color"] = new[] { 1f, 1f, 1f, (float)Math.Clamp(0.13 + 0.20 * progress, 0, 1) };
                        u["radius"] = Math.Min(w, h) * (float)(0.30 + 0.10 * progress);
                        u["position"] = new[] { (float)posDip.X * s, (float)posDip.Y * s };

                        var children = new SKRuntimeEffectChildren(itEffect);
                        using var shader = itEffect.ToShader(false, u, children);
                        if (shader is not null)
                        {
                            using var paint = new SKPaint
                            {
                                Shader = shader,
                                IsAntialias = true,
                                BlendMode = SKBlendMode.Plus,
                            };
                            canvas.DrawRect(rect, paint);
                        }
                    }
                }
            }
            finally
            {
                canvas.Restore();
            }
        }
    }
}
