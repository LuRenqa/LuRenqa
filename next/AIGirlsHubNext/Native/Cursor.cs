using System;
using System.Runtime.InteropServices;

namespace AIGirlsHubNext.Native;

/// <summary>全局光标位置（物理像素），拖动用它做参考避免窗口移动造成的相对坐标反馈。</summary>
public static class GlobalCursor
{
    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X; public int Y; }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT p);

    public static bool TryGet(out int x, out int y)
    {
        x = 0; y = 0;
        try
        {
            if (!GetCursorPos(out var p)) return false;
            x = p.X; y = p.Y;
            return true;
        }
        catch { return false; }
    }
}
