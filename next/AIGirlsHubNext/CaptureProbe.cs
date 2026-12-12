using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;

namespace AIGirlsHubNext;

/// <summary>`--capture-test x y w h out.png`：用 DXGI 抓一块桌面，验证抓屏链路/自身排除。</summary>
public static class CaptureProbe
{
    public static int Run(string[] args)
    {
        try
        {
            int x = args.Length > 1 ? int.Parse(args[1], CultureInfo.InvariantCulture) : 0;
            int y = args.Length > 2 ? int.Parse(args[2], CultureInfo.InvariantCulture) : 0;
            int w = args.Length > 3 ? int.Parse(args[3], CultureInfo.InvariantCulture) : 800;
            int h = args.Length > 4 ? int.Parse(args[4], CultureInfo.InvariantCulture) : 600;
            var outPath = args.Length > 5 ? args[5] : System.IO.Path.Combine(Metrics.DataDir, "capture-test.png");

            DxgiCapture.InitForRect(x, y, w, h);
            byte[]? bytes = null;
            for (int i = 0; i < 6; i++) { bytes = DxgiCapture.Grab(x, y, w, h, w, h); System.Threading.Tasks.Task.Delay(30).Wait(); }
            if (bytes is null)
            {
                Console.WriteLine("grab failed, status=" + DxgiCapture.Status);
                return 2;
            }
            using var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (int row = 0; row < h; row++)
                    System.Runtime.InteropServices.Marshal.Copy(bytes, row * w * 4, data.Scan0 + row * data.Stride, w * 4);
            }
            finally { bmp.UnlockBits(data); }
            bmp.Save(outPath, ImageFormat.Png);
            Console.WriteLine("saved " + outPath + " status=" + DxgiCapture.Status);
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine("error: " + ex.Message);
            return 1;
        }
    }
}
