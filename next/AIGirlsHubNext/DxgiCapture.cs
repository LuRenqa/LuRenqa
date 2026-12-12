using System;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using SharpGen.Runtime;

namespace AIGirlsHubNext;

/// <summary>
/// 低延迟抓屏：DXGI Desktop Duplication（DWM 合成后的同一份画面，WGC 底层也用它）。
///
/// 相比 GDI 的 StretchBlt 每帧 10–25ms，这里上一次 GPU 拷贝 + 一次 staging 回读，
/// 只读窗口所在的小块区域，实测能把抓屏压到几毫秒。
/// </summary>
public static class DxgiCapture
{
    private static ID3D11Device? _device;
    private static ID3D11DeviceContext? _ctx;
    private static IDXGIOutputDuplication? _duplication;
    private static IDXGIAdapter? _adapter;
    private static ID3D11Texture2D? _staging;
    private static int _stW, _stH;
    private static int _outLeft, _outTop, _outW, _outH;
    private static bool _failed;

    public static bool Available => !_failed;
    public static string Status { get; private set; } = "not-init";

    private static bool EnsureDevice()
    {
        if (_device is not null) return true;
        try
        {
            FeatureLevel[] levels = { FeatureLevel.Level_11_1, FeatureLevel.Level_11_0 };
            var res = D3D11.D3D11CreateDevice(
                null, DriverType.Hardware,
                DeviceCreationFlags.BgraSupport,
                levels,
                out var dev, out _, out var ctx);
            if (res.Failure || dev is null || ctx is null) { _failed = true; Status = "device-failed"; return false; }
            _device = dev;
            _ctx = ctx;
            return true;
        }
        catch (Exception ex) { _failed = true; Status = "device-ex: " + ex.Message; return false; }
    }

    public static bool InitForRect(int x, int y, int w, int h)
    {
        if (_failed) return false;
        if (_duplication is not null) return true;
        if (!EnsureDevice()) return false;
        try
        {
            using var dxgiDev = _device!.QueryInterface<IDXGIDevice>();
            using var adapter = dxgiDev.GetAdapter();
            _adapter = adapter;

            // 找到包含窗口中心点的输出
            for (uint i = 0; ; i++)
            {
                var rel = adapter.EnumOutputs(i, out var output);
                if (rel.Failure || output is null) break;
                try
                {
                    var desc = output.Description;
                    var r = desc.DesktopCoordinates;
                    if (x >= r.Left && x < r.Right && y >= r.Top && y < r.Bottom)
                    {
                        using var output1 = output.QueryInterface<IDXGIOutput1>();
                        _duplication = output1.DuplicateOutput(_device!);
                        _outLeft = r.Left; _outTop = r.Top;
                        _outW = r.Right - r.Left; _outH = r.Bottom - r.Top;
                        Status = "ok " + _outW + "x" + _outH;
                        return true;
                    }
                }
                finally { output.Dispose(); }
            }
            _failed = true; Status = "no-output";
            return false;
        }
        catch (Exception ex) { _failed = true; Status = "init-ex: " + ex.Message; return false; }
    }

    /// <summary>抓一块区域并缩放到 w×h（BGRA）。失败返回 null（调用方应回退 GDI）。</summary>
    public static unsafe byte[]? Grab(int x, int y, int w, int h, int dstW, int dstH)
    {
        if (_duplication is null || _ctx is null || _device is null) return null;
        if (w <= 0 || h <= 0 || dstW <= 0 || dstH <= 0) return null;

        IDXGIResource? resource = null;
        try
        {
            var rel = _duplication.AcquireNextFrame(8, out _, out resource);
            if (rel == Vortice.DXGI.ResultCode.WaitTimeout) return null;
            if (rel.Failure || resource is null) return null;

            using var tex = resource.QueryInterface<ID3D11Texture2D>();
            if (_staging is null || _stW != w || _stH != h)
            {
                _staging?.Dispose();
                _staging = _device.CreateTexture2D(new Texture2DDescription
                {
                    Width = (uint)w,
                    Height = (uint)h,
                    MipLevels = 1,
                    ArraySize = 1,
                    Format = Format.B8G8R8A8_UNorm,
                    SampleDescription = new SampleDescription(1, 0),
                    Usage = ResourceUsage.Staging,
                    BindFlags = BindFlags.None,
                    CPUAccessFlags = CpuAccessFlags.Read,
                    MiscFlags = ResourceOptionFlags.None,
                });
                _stW = w; _stH = h;
            }

            // 显示器坐标 → 输出内局部坐标
            var sx = Math.Clamp(x - _outLeft, 0, Math.Max(0, _outW - w));
            var sy = Math.Clamp(y - _outTop, 0, Math.Max(0, _outH - h));
            var box = new Vortice.Mathematics.Box(sx, sy, 0, sx + w, sy + h, 1);
            _ctx.CopySubresourceRegion(_staging, 0, 0, 0, 0, tex, 0, box);

            _ctx.Map(_staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None, out var map);
            try
            {
                var bytes = new byte[dstW * dstH * 4];
                var basePtr = (byte*)map.DataPointer;
                for (int dy = 0; dy < dstH; dy++)
                {
                    var srcY = Math.Min(h - 1, dy * h / dstH);
                    var row = basePtr + (long)srcY * map.RowPitch;
                    var o = dy * dstW * 4;
                    for (int dx = 0; dx < dstW; dx++)
                    {
                        var srcX = Math.Min(w - 1, dx * w / dstW);
                        var p = row + srcX * 4;
                        bytes[o] = p[0];
                        bytes[o + 1] = p[1];
                        bytes[o + 2] = p[2];
                        bytes[o + 3] = 255;
                        o += 4;
                    }
                }
                return bytes;
            }
            finally { _ctx.Unmap(_staging, 0); }
        }
        catch { return null; }
        finally
        {
            try { _duplication?.ReleaseFrame(); } catch { }
            resource?.Dispose();
        }
    }

    public static void Reset()
    {
        try { _duplication?.Dispose(); } catch { }
        try { _staging?.Dispose(); } catch { }
        try { _ctx?.Dispose(); } catch { }
        try { _device?.Dispose(); } catch { }
        _duplication = null; _staging = null; _ctx = null; _device = null;
        _stW = _stH = 0;
        _failed = false; Status = "reset";
    }
}
