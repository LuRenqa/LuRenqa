using System;

namespace AIGirlsHubNext;

/// <summary>
/// 纯 CPU 的液态玻璃透镜位移（把 GlassShaders.Lens 的数学搬到 C#）。
///
/// 为什么不用 Skia 运行时着色器了：自定义 draw op 里要 <c>canvas.SetMatrix</c> 切到设备像素，
/// 在真实窗口上会和 Avalonia 的合成器打架（画布变换泄漏、窗口内容被整体缩小）；
/// 再叠加 <c>WDA_EXCLUDEFROMCAPTURE</c> 的合成路径，还会出现横向撕裂。
/// 这里改成：后台线程把「边缘位移」直接算进像素，UI 线程只贴一张普通位图。
/// </summary>
public static class GlassCpu
{
    /// <summary>
    /// 圆角矩形 SDF 的边缘位移。中心不动，越靠边按 circleMap 向内收，
    /// 于是边缘那一圈的内容被「拉薄/放大」，看起来像隔着厚玻璃。
    /// </summary>
    /// <param name="px">BGRA 像素（就地修改）</param>
    /// <param name="w">宽（像素）</param>
    /// <param name="h">高（像素）</param>
    /// <param name="radius">圆角半径（像素）</param>
    /// <param name="band">折射带宽度（像素）</param>
    /// <param name="amount">折射强度（像素）</param>
    public static void Warp(byte[] px, int w, int h, double radius, double band, double amount)
    {
        if (px is null || w < 8 || h < 8) return;
        if (band <= 0.5 || Math.Abs(amount) <= 0.5) return;

        var src = new byte[px.Length];
        Buffer.BlockCopy(px, 0, src, 0, px.Length);

        var halfW = w * 0.5;
        var halfH = h * 0.5;
        var r = Math.Max(0, Math.Min(radius, Math.Min(halfW, halfH)));

        for (int y = 0; y < h; y++)
        {
            var py = y + 0.5;
            var cy = py - halfH;

            for (int x = 0; x < w; x++)
            {
                var px0 = x + 0.5;
                var cx = px0 - halfW;

                // 圆角矩形 SDF
                var qx = Math.Abs(cx) - (halfW - r);
                var qy = Math.Abs(cy) - (halfH - r);
                var ox = Math.Max(qx, 0);
                var oy = Math.Max(qy, 0);
                var outside = Math.Sqrt(ox * ox + oy * oy);
                var inside = Math.Min(Math.Max(qx, qy), 0);
                var sd = outside + inside - r;

                // 中间平坦区：原样
                if (-sd >= band) continue;

                var t = 1 - (-Math.Min(sd, 0) / band);
                if (t <= 0) continue;
                if (t > 1) t = 1;
                // circleMap
                var cm = 1 - Math.Sqrt(Math.Max(0, 1 - t * t));
                var d = cm * amount;

                // SDF 梯度
                double gx, gy;
                if (qx >= 0 || qy >= 0)
                {
                    var len = Math.Sqrt(ox * ox + oy * oy);
                    if (len < 1e-4) len = 1e-4;
                    gx = Math.Sign(cx) * ox / len;
                    gy = Math.Sign(cy) * oy / len;
                }
                else
                {
                    var sx = Math.Sign(cx);
                    var sy = Math.Sign(cy);
                    // 角区：取主轴
                    if (qx >= qy) { gx = sx; gy = 0; } else { gx = 0; gy = sy; }
                }

                var len2 = Math.Sqrt(gx * gx + gy * gy);
                if (len2 < 1e-4) { gx = 0; gy = 0; }
                else { gx /= len2; gy /= len2; }

                // 朝外位移 = 采样更靠里的像素 → 边缘被放大
                var sxf = px0 + gx * d;
                var syf = py + gy * d;

                var x0 = (int)Math.Floor(sxf);
                var y0 = (int)Math.Floor(syf);
                var fx = sxf - x0;
                var fy = syf - y0;
                if (x0 < 0) { x0 = 0; fx = 0; }
                if (y0 < 0) { y0 = 0; fy = 0; }
                if (x0 > w - 2) { x0 = w - 2; fx = 1; }
                if (y0 > h - 2) { y0 = h - 2; fy = 1; }

                var i00 = (y0 * w + x0) * 4;
                var i10 = i00 + 4;
                var i01 = i00 + w * 4;
                var i11 = i01 + 4;

                var w00 = (1 - fx) * (1 - fy);
                var w10 = fx * (1 - fy);
                var w01 = (1 - fx) * fy;
                var w11 = fx * fy;

                var o = (y * w + x) * 4;
                for (int c = 0; c < 4; c++)
                {
                    var v = src[i00 + c] * w00 + src[i10 + c] * w10 + src[i01 + c] * w01 + src[i11 + c] * w11;
                    px[o + c] = (byte)(v > 255 ? 255 : v < 0 ? 0 : (int)(v + 0.5));
                }
            }
        }
    }
}
