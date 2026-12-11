using System;
using SkiaSharp;

namespace AIGirlsHubNext;

/// <summary>
/// 液态玻璃的 Skia 运行时着色器（SKSL）。
///
/// 算法改写自 LiquidGlassAvaloniaUI（KaranocaVe，MIT）：
///   圆角矩形 SDF → 边缘位移（透镜）→ 七通道色散 → 边缘高光 → 交互径向高光。
///
/// ⚠ 本机 SkiaSharp 2.88.9 自带的是 **Skia m88 的老 SkSL 方言**，和新版写法不一样：
///   · 子着色器采样是 <c>sample(content, coord)</c>，不是 <c>content.eval(coord)</c>
///   · 没有 <c>step</c> / <c>smoothstep</c> 内建，得自己写
///   · 用户函数不能返回 bool
///   · <c>main</c> 只能是 <c>half4 main(float2)</c>
/// 改这些着色器前先用 .tmp-ctx/glassprobe 编一遍，别直接跑主程序。
/// </summary>
public static class GlassShaders
{
    // ─────────────────────────────────────────────────────────────
    // 透镜：圆角矩形 SDF 的边缘位移 + 七通道色散
    // ─────────────────────────────────────────────────────────────
    public const string Lens = """
        uniform shader content;

        uniform float2 size;              // 控件尺寸（DIP）
        uniform float4 cornerRadii;       // [左上, 右上, 右下, 左下]
        uniform float refractionHeight;   // 边缘折射带宽度（DIP）
        uniform float refractionAmount;   // 折射强度（DIP）
        uniform float depthEffect;        // 0..1 纵深增强
        uniform float chromaticAberration;// 0..1 色散
        uniform float4 imageRect;         // 背板图在控件坐标系里的矩形（x0,y0,x1,y1）

        float stepf(float e, float x) { return x < e ? 0.0 : 1.0; }

        float radiusAt(float2 c, float4 r) {
            if (c.x >= 0.0) { return c.y < 0.0 ? r.y : r.z; }
            return c.y < 0.0 ? r.x : r.w;
        }

        float sdRoundedRect(float2 coord, float2 halfSize, float radius) {
            float2 q = abs(coord) - (halfSize - float2(radius));
            float2 m = max(q, float2(0.0));
            return length(m) + min(max(q.x, q.y), 0.0) - radius;
        }

        float2 gradSdRoundedRect(float2 coord, float2 halfSize, float radius) {
            float2 q = abs(coord) - (halfSize - float2(radius));
            if (q.x >= 0.0 || q.y >= 0.0) {
                float2 m = max(q, float2(0.0));
                float len = length(m);
                if (len < 0.0001) { len = 0.0001; }
                return sign(coord) * (m / len);
            }
            float gx = stepf(q.y, q.x);
            return sign(coord) * float2(gx, 1.0 - gx);
        }

        float circleMap(float x) {
            x = clamp(x, 0.0, 1.0);
            return 1.0 - sqrt(1.0 - x * x);
        }

        float insideImage(float2 c) {
            if (c.x < imageRect.x || c.y < imageRect.y || c.x > imageRect.z || c.y > imageRect.w) return 0.0;
            return 1.0;
        }

        half4 dispersed(float2 rc, float2 d) {
            half4 o = half4(0.0);
            half4 s = sample(content, rc + d);
            o.r = o.r + s.r / 3.5; o.a = o.a + s.a / 7.0;
            s = sample(content, rc + d * (2.0 / 3.0));
            o.r = o.r + s.r / 3.5; o.g = o.g + s.g / 7.0; o.a = o.a + s.a / 7.0;
            s = sample(content, rc + d * (1.0 / 3.0));
            o.r = o.r + s.r / 3.5; o.g = o.g + s.g / 3.5; o.a = o.a + s.a / 7.0;
            s = sample(content, rc);
            o.g = o.g + s.g / 3.5; o.a = o.a + s.a / 7.0;
            s = sample(content, rc - d * (1.0 / 3.0));
            o.g = o.g + s.g / 3.5; o.b = o.b + s.b / 3.0; o.a = o.a + s.a / 7.0;
            s = sample(content, rc - d * (2.0 / 3.0));
            o.b = o.b + s.b / 3.0; o.a = o.a + s.a / 7.0;
            s = sample(content, rc - d);
            o.r = o.r + s.r / 7.0; o.b = o.b + s.b / 3.0; o.a = o.a + s.a / 7.0;
            return o;
        }

        half4 main(float2 coord) {
            if (insideImage(coord) < 0.5) { return half4(0.0); }

            float2 halfSize = size * 0.5;
            float2 centered = coord - halfSize;
            float radius = radiusAt(centered, cornerRadii);

            float sd = sdRoundedRect(centered, halfSize, radius);
            float h = max(refractionHeight, 0.001);

            // 中间平坦区：原样输出
            if (-sd >= h) { return sample(content, coord); }

            sd = min(sd, 0.0);

            float d = circleMap(1.0 - (-sd / h)) * refractionAmount;
            float gradRadius = min(radius * 1.5, min(halfSize.x, halfSize.y));
            float2 grad = gradSdRoundedRect(centered, halfSize, gradRadius);

            float2 radial = float2(0.0, 0.0);
            float rlen = length(centered);
            if (rlen > 0.0001) { radial = centered / rlen; }
            grad = grad + radial * depthEffect;

            float glen = length(grad);
            if (glen > 0.0001) { grad = grad / glen; }

            float2 refracted = coord + grad * d;

            if (chromaticAberration <= 0.001) { return sample(content, refracted); }

            float denom = max(halfSize.x * halfSize.y, 0.001);
            float intensity = chromaticAberration * ((centered.x * centered.y) / denom);
            return dispersed(refracted, grad * d * intensity);
        }
        """;

    // ─────────────────────────────────────────────────────────────
    // 边缘高光：用 SDF 梯度当「表面法线」，沿描边画一圈 Plus 混合的柔光
    // ─────────────────────────────────────────────────────────────
    public const string Highlight = """
        uniform float2 size;
        uniform float4 cornerRadii;
        uniform float4 color;
        uniform float angle;
        uniform float falloff;

        float stepf(float e, float x) { return x < e ? 0.0 : 1.0; }

        float radiusAt(float2 c, float4 r) {
            if (c.x >= 0.0) { return c.y < 0.0 ? r.y : r.z; }
            return c.y < 0.0 ? r.x : r.w;
        }

        float2 gradSdRoundedRect(float2 coord, float2 halfSize, float radius) {
            float2 q = abs(coord) - (halfSize - float2(radius));
            if (q.x >= 0.0 || q.y >= 0.0) {
                float2 m = max(q, float2(0.0));
                float len = length(m);
                if (len < 0.0001) { len = 0.0001; }
                return sign(coord) * (m / len);
            }
            float gx = stepf(q.y, q.x);
            return sign(coord) * float2(gx, 1.0 - gx);
        }

        half4 main(float2 coord) {
            float2 halfSize = size * 0.5;
            float2 centered = coord - halfSize;
            float radius = radiusAt(centered, cornerRadii);

            float gradRadius = min(radius * 1.5, min(halfSize.x, halfSize.y));
            float2 grad = gradSdRoundedRect(centered, halfSize, gradRadius);
            float2 normal = float2(cos(angle), sin(angle));

            float d = grad.x * normal.x + grad.y * normal.y;
            float intensity = pow(abs(d), max(falloff, 0.0));
            float a = color.a * intensity;
            return half4(half3(color.r, color.g, color.b) * a, a);
        }
        """;

    // ─────────────────────────────────────────────────────────────
    // 交互高光：跟随指针的径向亮斑（悬停/按压反馈）
    // ─────────────────────────────────────────────────────────────
    public const string Interactive = """
        uniform float2 size;
        uniform float4 color;
        uniform float radius;
        uniform float2 position;

        half4 main(float2 coord) {
            float dx = coord.x - position.x;
            float dy = coord.y - position.y;
            float dist = sqrt(dx * dx + dy * dy);
            float t = clamp((radius - dist) / (radius - radius * 0.35), 0.0, 1.0);
            float intensity = t * t * (3.0 - 2.0 * t);
            float a = color.a * intensity;
            return half4(half3(color.r, color.g, color.b) * a, a);
        }
        """;

    private static SKRuntimeEffect? _lens, _highlight, _interactive;
    private static bool _tried;

    public static SKRuntimeEffect? LensEffect => Get(ref _lens, Lens, "lens");
    public static SKRuntimeEffect? HighlightEffect => Get(ref _highlight, Highlight, "highlight");
    public static SKRuntimeEffect? InteractiveEffect => Get(ref _interactive, Interactive, "interactive");

    private static SKRuntimeEffect? Get(ref SKRuntimeEffect? slot, string sksl, string name)
    {
        if (slot is not null) return slot;
        try
        {
            slot = SKRuntimeEffect.Create(sksl, out var error);
            if (slot is null) Console.WriteLine($"[Glass] shader '{name}' compile failed: {error}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Glass] shader '{name}' exception: {ex.Message}");
        }
        _tried = true;
        return slot;
    }

    /// <summary>启动时预编译三个着色器，避免第一次开窗卡顿。</summary>
    public static void Warmup()
    {
        if (_tried) return;
        _ = LensEffect;
        _ = HighlightEffect;
        _ = InteractiveEffect;
    }
}
