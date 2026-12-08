using System;
using System.Collections.Generic;
using System.Globalization;

namespace AIGirlsHubNext.Core;

/// <summary>三语文案（与 PowerShell 版一致：zh-CN / zh-TW / en）。</summary>
public static class I18n
{
    public static string DetectDefault()
    {
        try
        {
            var name = CultureInfo.CurrentUICulture.Name;
            if (name.StartsWith("zh-TW") || name.StartsWith("zh-HK") || name.Contains("Hant")) return "zh-TW";
            if (name.StartsWith("zh")) return "zh-CN";
            return "en";
        }
        catch { return "zh-CN"; }
    }

    public static string Normalize(string? lang)
        => lang is "zh-CN" or "zh-TW" or "en" ? lang : DetectDefault();

    private static readonly Dictionary<string, Dictionary<string, string>> Table = new()
    {
        ["appTitle"] = new()
        {
            ["zh-CN"] = "AI娘集中营 · 独立版", ["zh-TW"] = "AI娘集中營 · 獨立版", ["en"] = "AI Girls Hub · Standalone"
        },
        ["hudVersion"] = new() { ["zh-CN"] = "版本", ["zh-TW"] = "版本", ["en"] = "Version" },
        ["hudStartup"] = new() { ["zh-CN"] = "冷启动", ["zh-TW"] = "冷啟動", ["en"] = "Startup" },
        ["hudMemory"] = new() { ["zh-CN"] = "常驻", ["zh-TW"] = "常駐", ["en"] = "Memory" },
        ["hudFps"] = new() { ["zh-CN"] = "帧率", ["zh-TW"] = "幀率", ["en"] = "FPS" },
        ["hudWorst"] = new() { ["zh-CN"] = "最低", ["zh-TW"] = "最低", ["en"] = "worst" },
        ["hudParticles"] = new() { ["zh-CN"] = "粒子", ["zh-TW"] = "粒子", ["en"] = "particles" },
        ["hudGlass"] = new() { ["zh-CN"] = "磨砂", ["zh-TW"] = "磨砂", ["en"] = "Glass" },
        ["hudClickOn"] = new() { ["zh-CN"] = "穿透 ON", ["zh-TW"] = "穿透 ON", ["en"] = "click-through ON" },
        ["hudClickOff"] = new() { ["zh-CN"] = "穿透 OFF", ["zh-TW"] = "穿透 OFF", ["en"] = "click-through OFF" },
        ["hudHint"] = new()
        {
            ["zh-CN"] = "右键：穿透 / 粒子 / 复制指标 / 退出",
            ["zh-TW"] = "右鍵：穿透 / 粒子 / 複製指標 / 退出",
            ["en"] = "Right-click: click-through / particles / copy metrics / quit"
        },
        ["menuClick"] = new() { ["zh-CN"] = "切换点击穿透", ["zh-TW"] = "切換點擊穿透", ["en"] = "Toggle click-through" },
        ["menuP100"] = new() { ["zh-CN"] = "粒子 100", ["zh-TW"] = "粒子 100", ["en"] = "Particles 100" },
        ["menuP500"] = new() { ["zh-CN"] = "粒子 500", ["zh-TW"] = "粒子 500", ["en"] = "Particles 500" },
        ["menuP1000"] = new() { ["zh-CN"] = "粒子 1000", ["zh-TW"] = "粒子 1000", ["en"] = "Particles 1000" },
        ["menuCopy"] = new() { ["zh-CN"] = "复制指标到剪贴板", ["zh-TW"] = "複製指標到剪貼簿", ["en"] = "Copy metrics" },
        ["menuQuit"] = new() { ["zh-CN"] = "退出", ["zh-TW"] = "退出", ["en"] = "Quit" },
        ["menuShow"] = new() { ["zh-CN"] = "显示窗口", ["zh-TW"] = "顯示視窗", ["en"] = "Show window" },
        ["menuHide"] = new() { ["zh-CN"] = "隐藏窗口", ["zh-TW"] = "隱藏視窗", ["en"] = "Hide window" },
    };

    public static string T(string key, string lang)
    {
        if (Table.TryGetValue(key, out var m))
        {
            if (m.TryGetValue(lang, out var v)) return v;
            if (m.TryGetValue("zh-CN", out var fb)) return fb;
        }
        return key;
    }

    public static IEnumerable<string> Keys => Table.Keys;
}
