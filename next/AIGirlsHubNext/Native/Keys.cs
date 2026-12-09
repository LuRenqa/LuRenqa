using System;
using System.Runtime.InteropServices;

namespace AIGirlsHubNext.Native;

/// <summary>全局按键轮询（用于穿透状态下的应急快捷键）。</summary>
public static class Keys
{
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    public const int VK_CONTROL = 0x11;
    public const int VK_MENU = 0x12; // Alt
    public const int VK_F = 0x46;

    public static bool Down(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    /// <summary>Ctrl+Alt+F：一键退出点击穿透（穿透时也能用）。</summary>
    public static bool CtrlAltF => Down(VK_CONTROL) && Down(VK_MENU) && Down(VK_F);
}
