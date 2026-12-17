using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace AIGirlsHubNext;

/// <summary>全局键鼠监听（仅专业模式窗口打开时安装），统计按键/点击/滚轮/鼠标移动。</summary>
public static class InputMonitor
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WH_MOUSE_LL = 14;

    private const int WM_KEYDOWN = 0x0100;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const int WM_MOUSEMOVE = 0x0200;
    private const int WM_LBUTTONDOWN = 0x0201;
    private const int WM_RBUTTONDOWN = 0x0204;
    private const int WM_MBUTTONDOWN = 0x0207;
    private const int WM_MOUSEWHEEL = 0x020A;
    private const int WM_MOUSEHWHEEL = 0x020E;
    private const int WM_XBUTTONDOWN = 0x020B;

    private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint uCode, uint uMapType);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetKeyNameText(int lParam, System.Text.StringBuilder lpString, int cchMax);

    [StructLayout(LayoutKind.Sequential)]
    private struct KBDLLHOOKSTRUCT { public uint vkCode; public uint scanCode; public uint flags; public uint time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int x; public int y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData; public uint flags; public uint time; public IntPtr dwExtraInfo; }

    private static IntPtr _kbHook, _msHook;
    private static HookProc? _kbProc, _msProc;
    private static int _lastX, _lastY;
    private static bool _hasPos;
    private static readonly object _gate = new();

    public static long Keys;
    public static long Clicks;
    public static long LeftClicks;
    public static long RightClicks;
    public static long MiddleClicks;
    public static long WheelSteps;
    public static double MovePixels;
    public static string LastKey = "—";
    public static bool Installed { get; private set; }

    public static void Install()
    {
        if (Installed) return;
        try
        {
            _kbProc = KeyboardProc;
            _msProc = MouseProc;
            var mod = GetModuleHandle(null);
            _kbHook = SetWindowsHookEx(WH_KEYBOARD_LL, _kbProc, mod, 0);
            _msHook = SetWindowsHookEx(WH_MOUSE_LL, _msProc, mod, 0);
            Installed = _kbHook != IntPtr.Zero || _msHook != IntPtr.Zero;
        }
        catch { Installed = false; }
    }

    public static void Uninstall()
    {
        try { if (_kbHook != IntPtr.Zero) UnhookWindowsHookEx(_kbHook); } catch { }
        try { if (_msHook != IntPtr.Zero) UnhookWindowsHookEx(_msHook); } catch { }
        _kbHook = _msHook = IntPtr.Zero;
        _kbProc = _msProc = null;
        Installed = false;
        _hasPos = false;
    }

    private static IntPtr KeyboardProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (nCode >= 0 && (wParam == (IntPtr)WM_KEYDOWN || wParam == (IntPtr)WM_SYSKEYDOWN))
            {
                var info = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
                Interlocked.Increment(ref Keys);
                LastKey = KeyName(info.vkCode, info.scanCode);
            }
        }
        catch { }
        return CallNextHookEx(_kbHook, nCode, wParam, lParam);
    }

    private static IntPtr MouseProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (nCode >= 0)
            {
                var info = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
                var msg = wParam.ToInt32();
                if (msg == WM_MOUSEMOVE)
                {
                    lock (_gate)
                    {
                        if (_hasPos)
                        {
                            var dx = info.pt.x - _lastX;
                            var dy = info.pt.y - _lastY;
                            Interlocked.Add(ref _moveAcc, (long)Math.Sqrt(dx * dx + dy * dy));
                        }
                        _lastX = info.pt.x;
                        _lastY = info.pt.y;
                        _hasPos = true;
                    }
                }
                else if (msg == WM_LBUTTONDOWN) { Interlocked.Increment(ref Clicks); Interlocked.Increment(ref LeftClicks); }
                else if (msg == WM_RBUTTONDOWN) { Interlocked.Increment(ref Clicks); Interlocked.Increment(ref RightClicks); }
                else if (msg == WM_MBUTTONDOWN) { Interlocked.Increment(ref Clicks); Interlocked.Increment(ref MiddleClicks); }
                else if (msg == WM_XBUTTONDOWN) { Interlocked.Increment(ref Clicks); }
                else if (msg == WM_MOUSEWHEEL || msg == WM_MOUSEHWHEEL) { Interlocked.Increment(ref WheelSteps); }
            }
        }
        catch { }
        return CallNextHookEx(_msHook, nCode, wParam, lParam);
    }

    private static long _moveAcc;
    public static double MovePxTotal => Interlocked.Read(ref _moveAcc);

    private static string KeyName(uint vk, uint scan)
    {
        try
        {
            var ch = (char)vk;
            if (vk >= 0x30 && vk <= 0x39) return ch.ToString();
            if (vk >= 0x41 && vk <= 0x5A) return ch.ToString();
            var code = (int)(scan << 16);
            var sb = new System.Text.StringBuilder(64);
            var len = GetKeyNameText(code, sb, sb.Capacity);
            if (len > 0) return sb.ToString();
        }
        catch { }
        return vk switch
        {
            0x08 => "Backspace", 0x09 => "Tab", 0x0D => "Enter", 0x1B => "Esc", 0x20 => "Space",
            0x25 => "Left", 0x26 => "Up", 0x27 => "Right", 0x28 => "Down",
            0xA0 => "LShift", 0xA1 => "RShift", 0xA2 => "LCtrl", 0xA3 => "RCtrl",
            0xA4 => "LAlt", 0xA5 => "RAlt", _ => "VK_" + vk.ToString("X2"),
        };
    }
}
