using System;
using System.Runtime.InteropServices;

namespace AIGirlsHubNext.Native;

/// <summary>磨砂/透明与窗口样式（从 PowerShell 版原样搬过来的 P/Invoke）。</summary>
public static class Glass
{
    /// <summary>
    /// Win11 窗口外观：圆角 + 去掉系统画的那一圈边框（浅色主题下是白边）。
    /// Win10 上这两个属性不存在，调用失败但无害。
    /// </summary>
    public static void ApplyModernChrome(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        try { int corner = 2; DwmSetWindowAttribute(hwnd, 33, ref corner, 4); } catch { }
        try { int none = unchecked((int)0xFFFFFFFE); DwmSetWindowAttribute(hwnd, 34, ref none, 4); } catch { }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MARGINS { public int Left, Right, Top, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy
    {
        public int AccentState;
        public int AccentFlags;
        public int GradientColor;
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData
    {
        public int Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS m);

    [DllImport("user32.dll")]
    private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_LAYERED = 0x00080000;
    private const int WS_EX_TRANSPARENT = 0x00000020;

    /// <summary>尝试 Win11 系统背景（Acrylic→Tabbed→Mica→legacy Mica），失败则用 SWCA 亚克力。</summary>
    public static string Apply(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return "no-hwnd";
        if (Environment.GetEnvironmentVariable("F0_NOGLASS") == "1") return "disabled";
        try { var m = new MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 }; DwmExtendFrameIntoClientArea(hwnd, ref m); } catch { }

        // Win11 22H2+：3=Acrylic, 4=Tabbed, 2=Mica
        foreach (var kind in new[] { 3, 4, 2 })
        {
            try
            {
                int v = kind;
                if (DwmSetWindowAttribute(hwnd, 38, ref v, 4) == 0) return $"dwm-{kind}";
            }
            catch { }
        }

        // Win11 21H2 旧属性 1029
        try
        {
            int v = 1;
            if (DwmSetWindowAttribute(hwnd, 1029, ref v, 4) == 0) return "dwm-legacy";
        }
        catch { }

        // SWCA：Win10 1803+ / Win11 通用
        foreach (var state in new[] { 4, 3 }) // 4=Acrylic, 3=Blur
        {
            try
            {
                var accent = new AccentPolicy { AccentState = state, AccentFlags = 2, GradientColor = unchecked((int)0x40FFFFFF) };
                var size = Marshal.SizeOf<AccentPolicy>();
                var ptr = Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.StructureToPtr(accent, ptr, false);
                    var data = new WindowCompositionAttributeData { Attribute = 19, Data = ptr, SizeOfData = size };
                    if (SetWindowCompositionAttribute(hwnd, ref data) != 0)
                        return state == 4 ? "swca-acrylic" : "swca-blur";
                }
                finally { Marshal.FreeHGlobal(ptr); }
            }
            catch { }
        }
        return "none";
    }

    /// <summary>关闭系统磨砂（ACCENT_DISABLED），配合「高斯模糊」开关的关闭态。</summary>
    public static void Disable(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        try
        {
            int zero = 0;
            DwmSetWindowAttribute(hwnd, 38, ref zero, 4);
            var accent = new AccentPolicy { AccentState = 0, AccentFlags = 0, GradientColor = 0 };
            var size = Marshal.SizeOf<AccentPolicy>();
            var ptr = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(accent, ptr, false);
                var data = new WindowCompositionAttributeData { Attribute = 19, Data = ptr, SizeOfData = size };
                SetWindowCompositionAttribute(hwnd, ref data);
            }
            finally { Marshal.FreeHGlobal(ptr); }
        }
        catch { }
    }

    /// <summary>点击穿透开关（桌宠用）。</summary>
    public static void SetClickThrough(IntPtr hwnd, bool on)
    {
        if (hwnd == IntPtr.Zero) return;
        try
        {
            var ex = GetWindowLong(hwnd, GWL_EXSTYLE);
            if (on) ex |= WS_EX_LAYERED | WS_EX_TRANSPARENT;
            else ex &= ~(WS_EX_LAYERED | WS_EX_TRANSPARENT);
            SetWindowLong(hwnd, GWL_EXSTYLE, ex);
        }
        catch { }
    }
}
