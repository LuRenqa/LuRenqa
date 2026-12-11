using System;

namespace AIGirlsHubNext;

/// <summary>
/// 纯 CPU 的液态玻璃透镜位移。
///
/// 性能要点（这里踩过）：逐像素算 SDF/梯度/归一化再双线性采样，一张 700×577 要 20–40ms，
/// 12fps 就把一个核吃满了，整机都觉得卡。现在拆成两步：
///   1) 位置映射表只算一次（尺寸/圆角/带宽/强度不变就一直复用），存成整数基址 + 8bit 小数；
///   2) 每帧只对「边缘折射带」里的像素做查表 + 双线性采样，中间区域原样拷贝。
/// 边缘带大约只占整幅的 25%，单帧成本降到 ~4ms。
/// </summary>
public static class GlassCpu
{
    private sealed class Map
    {
        public int W, H;
        public double Radius, Band, Amount;
        public int Count;          // 带内像素数
        public int[] Index = Array.Empty<int>();   // 目标像素的线性下标
        public int[] Base = Array.Empty<int>();    // 左上角源像素线性下标
        public byte[] Fx = Array.Empty<byte>();    // 小数部分 0..255
        public byte[] Fy = Array.Empty<byte>();
    }

    private static Map? _map;

    private static Map BuildMap(int w, int h, double radius, double band, double amount)
    {
        var halfW = w * 0.5;
        var halfH = h * 0.5;
        var r = Math.Max(0, Math.Min(radius, Math.Min(halfW, halfH)));

        var idx = new System.Collections.Generic.List<int>(w * h / 3);
        var bas = new System.Collections.Generic.List<int>(w * h / 3);
        var fxs = new System.Collections.Generic.List<byte>(w * h / 3);
        var fys = new System.Collections.Generic.List<byte>(w * h / 3);

        for (int y = 0; y < h; y++)
        {
            var py = y + 0.5;
            var cy = py - halfH;
            for (int x = 0; x < w; x++)
            {
                var px = x + 0.5;
                var cx = px - halfW;

                var qx = Math.Abs(cx) - (halfW - r);
                var qy = Math.Abs(cy) - (halfH - r);
                var ox = Math.Max(qx, 0);
                var oy = Math.Max(qy, 0);
                var sd = Math.Sqrt(ox * ox + oy * oy) + Math.Min(Math.Max(qx, qy), 0) - r;

                if (-sd >= band) continue;   // 中间平坦区，不处理

                var t = 1 - (-Math.Min(sd, 0) / band);
                if (t <= 0) continue;
                if (t > 1) t = 1;
                var cm = 1 - Math.Sqrt(Math.Max(0, 1 - t * t));
                var d = cm * amount;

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
                    if (qx >= qy) { gx = Math.Sign(cx); gy = 0; } else { gx = 0; gy = Math.Sign(cy); }
                }

                var len2 = Math.Sqrt(gx * gx + gy * gy);
                if (len2 < 1e-4) continue;
                gx /= len2; gy /= len2;

                var sx = px + gx * d;
                var sy = py + gy * d;
                if (sx < 0 || sy < 0 || sx >= w - 1 || sy >= h - 1) continue;

                var x0 = (int)sx;
                var y0 = (int)sy;
                var fx = (int)((sx - x0) * 255);
                var fy = (int)((sy - y0) * 255);
                if (fx < 0) fx = 0; if (fx > 255) fx = 255;
                if (fy < 0) fy = 0; if (fy > 255) fy = 255;

                idx.Add(y * w + x);
                bas.Add((y0 * w + x0) * 4);
                fxs.Add((byte)fx);
                fys.Add((byte)fy);
            }
        }

        return new Map
        {
            W = w, H = h, Radius = radius, Band = band, Amount = amount,
            Count = idx.Count,
            Index = idx.ToArray(), Base = bas.ToArray(), Fx = fxs.ToArray(), Fy = fys.ToArray(),
        };
    }

    private static Map GetMap(int w, int h, double radius, double band, double amount)
    {
        var m = _map;
        if (m is not null
            && m.W == w && m.H == h
            && Math.Abs(m.Radius - radius) < 0.5
            && Math.Abs(m.Band - band) < 0.5
            && Math.Abs(m.Amount - amount) < 0.5)
        {
            return m;
        }
        m = BuildMap(w, h, radius, band, amount);
        _map = m;
        return m;
    }

    /// <summary>GDI 出来的像素 alpha 是 0，必须强制不透明，否则玻璃整块透明（会看到「两层」）。</summary>
    private static void ForceOpaque(byte[] px, int len)
    {
        for (int i = 3; i < len; i += 4) px[i] = 255;
    }

    private static byte[]? _dstA, _dstB;
    private static bool _flip;

    /// <summary>
    /// 就地出图：把 <paramref name="src"/> 拷到复用的缓冲里，再对边缘带做透镜采样。
    /// 返回的缓冲下一帧会被覆盖，调用方要立刻拷走。
    /// </summary>
    public static byte[] Warp(byte[] src, int w, int h, double radius, double band, double amount)
    {
        // 双缓冲：后台线程写下一帧时，UI 线程可能还在拷上一帧
        var which = _flip; _flip = !_flip;
        if (which) { if (_dstA is null || _dstA.Length < src.Length) _dstA = new byte[Math.Max(src.Length, 64)]; }
        else { if (_dstB is null || _dstB.Length < src.Length) _dstB = new byte[Math.Max(src.Length, 64)]; }
        var dst = which ? _dstA! : _dstB!;
        Buffer.BlockCopy(src, 0, dst, 0, src.Length);

        ForceOpaque(dst, src.Length);
        if (band <= 0.5 || Math.Abs(amount) <= 0.5) return dst;

        var map = GetMap(w, h, radius, band, amount);
        if (map.Count == 0) return dst;

        var idx = map.Index;
        var bas = map.Base;
        var fx = map.Fx;
        var fy = map.Fy;

        for (int k = 0; k < idx.Length; k++)
        {
            var i00 = bas[k];
            var i10 = i00 + 4;
            var i01 = i00 + w * 4;
            var i11 = i01 + 4;

            var ax = fx[k]; var ay = fy[k];
            var w00 = (255 - ax) * (255 - ay);
            var w10 = ax * (255 - ay);
            var w01 = (255 - ax) * ay;
            var w11 = ax * ay;

            var o = idx[k] * 4;
            // 四舍五入：(a*w00 + ... + 32768) >> 16 近似 / 65025
            dst[o] = (byte)((src[i00] * w00 + src[i10] * w10 + src[i01] * w01 + src[i11] * w11 + 32768) >> 16);
            dst[o + 1] = (byte)((src[i00 + 1] * w00 + src[i10 + 1] * w10 + src[i01 + 1] * w01 + src[i11 + 1] * w11 + 32768) >> 16);
            dst[o + 2] = (byte)((src[i00 + 2] * w00 + src[i10 + 2] * w10 + src[i01 + 2] * w01 + src[i11 + 2] * w11 + 32768) >> 16);
            dst[o + 3] = 255;
        }
        return dst;
    }
}
