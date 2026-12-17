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
        ["secGeneral"] = new() { ["zh-CN"] = "通用", ["zh-TW"] = "通用", ["en"] = "General" },
        ["glass"] = new() { ["zh-CN"] = "高斯模糊", ["zh-TW"] = "高斯模糊", ["en"] = "Gaussian blur" },
        ["petBg"] = new() { ["zh-CN"] = "桌宠背景", ["zh-TW"] = "桌寵背景", ["en"] = "Pet backdrop" },
        ["petBgHint"] = new() { ["zh-CN"] = "无背景=老版悬浮；液态玻璃=卡片", ["zh-TW"] = "無背景=舊版懸浮；液態玻璃=卡片", ["en"] = "None = classic floating; Glass = card" },
        ["glassHint"] = new() { ["zh-CN"] = "仅透明背景可用：关掉后为全透明液态玻璃（高光边）", ["zh-TW"] = "關掉後為全透明液態玻璃（高光邊）", ["en"] = "Off: clear liquid glass with specular rim" },
        ["glassLevel"] = new() { ["zh-CN"] = "玻璃浓度", ["zh-TW"] = "玻璃濃度", ["en"] = "Glass density" },
        ["glassLevelHint"] = new() { ["zh-CN"] = "浅色壁纸下看不清字就调「实」", ["zh-TW"] = "淺色桌布看不清字就調「實」", ["en"] = "Pick Solid if text is hard to read" },
        ["glassClear"] = new() { ["zh-CN"] = "透（几乎全透）", ["zh-TW"] = "透（幾乎全透）", ["en"] = "Clear" },
        ["glassNormal"] = new() { ["zh-CN"] = "标准", ["zh-TW"] = "標準", ["en"] = "Normal" },
        ["glassSolid"] = new() { ["zh-CN"] = "实（可读优先）", ["zh-TW"] = "實（可讀優先）", ["en"] = "Solid" },
        ["refract"] = new() { ["zh-CN"] = "折射（真液态玻璃）", ["zh-TW"] = "折射（真液態玻璃）", ["en"] = "Refraction" },
        ["refractHint"] = new() { ["zh-CN"] = "仅透明背景可用：边缘放大桌面图标（开启后本窗口不会被截图/录屏拍到）", ["zh-TW"] = "僅透明背景可用：邊緣放大桌布圖示（開啟後本視窗不會被截圖/錄影拍到）", ["en"] = "Transparent background only: edge magnifies the desktop (window is excluded from screenshots)" },
        ["openOnStart"] = new() { ["zh-CN"] = "启动打开设置", ["zh-TW"] = "啟動開啟設定", ["en"] = "Open settings on start" },
        ["openOnStartHint"] = new() { ["zh-CN"] = "关掉则只进托盘", ["zh-TW"] = "關掉則只進托盤", ["en"] = "Off: tray only" },
        ["tempAlert"] = new() { ["zh-CN"] = "温度提示", ["zh-TW"] = "溫度提示", ["en"] = "Temp alert" },
        ["tempHint"] = new() { ["zh-CN"] = "超过这个温度桌宠提醒（性能监控开着时生效）", ["zh-TW"] = "超過這個溫度桌寵提醒（效能監控開著時生效）", ["en"] = "Pet warns above this temp (while monitor is open)" },
        ["secApi"] = new() { ["zh-CN"] = "API Key / 余额", ["zh-TW"] = "API Key / 餘額", ["en"] = "API Key / Balance" },
        ["key"] = new() { ["zh-CN"] = "Key", ["zh-TW"] = "Key", ["en"] = "Key" },
        ["saveTest"] = new() { ["zh-CN"] = "保存并测试", ["zh-TW"] = "儲存並測試", ["en"] = "Save & test" },
        ["keyFormatBad"] = new() { ["zh-CN"] = "格式不对：DeepSeek Key 以 sk- 开头", ["zh-TW"] = "格式不對：DeepSeek Key 以 sk- 開頭", ["en"] = "Invalid: DeepSeek keys start with sk-" },
        ["keyCleared"] = new() { ["zh-CN"] = "已清空（不再请求余额）", ["zh-TW"] = "已清空（不再請求餘額）", ["en"] = "Cleared (no balance requests)" },
        ["keySaved"] = new() { ["zh-CN"] = "已加密保存（DPAPI）", ["zh-TW"] = "已加密儲存（DPAPI）", ["en"] = "Saved (DPAPI encrypted)" },
        ["secUi"] = new() { ["zh-CN"] = "语言 / 界面背景", ["zh-TW"] = "語言 / 介面背景", ["en"] = "Language / Wallpaper" },
        ["language"] = new() { ["zh-CN"] = "语言", ["zh-TW"] = "語言", ["en"] = "Language" },
        ["langHint2"] = new() { ["zh-CN"] = "切换后设置界面与桌宠都会重建", ["zh-TW"] = "切換後設定介面與桌寵都會重建", ["en"] = "Rebuilds settings and pets" },
        ["wallpaper"] = new() { ["zh-CN"] = "界面背景", ["zh-TW"] = "介面背景", ["en"] = "Wallpaper" },
        ["wallpaperHint"] = new() { ["zh-CN"] = "透明 = 磨砂玻璃；选角色 = 用立绘做背景", ["zh-TW"] = "透明 = 磨砂玻璃；選角色 = 用立繪做背景", ["en"] = "Transparent = acrylic; pet = art background" },
        ["secReport"] = new() { ["zh-CN"] = "性能报告", ["zh-TW"] = "效能報告", ["en"] = "Performance reports" },
        ["reportDir"] = new() { ["zh-CN"] = "保存目录", ["zh-TW"] = "儲存目錄", ["en"] = "Folder" },
        ["reportHint"] = new() { ["zh-CN"] = "监控窗「结束记录」后自动生成 HTML 报告", ["zh-TW"] = "監控窗「結束記錄」後自動生成 HTML 報告", ["en"] = "HTML report is written after stopping a recording" },
        ["openReportDir"] = new() { ["zh-CN"] = "打开报告目录", ["zh-TW"] = "開啟報告目錄", ["en"] = "Open folder" },
        ["openLatestReport"] = new() { ["zh-CN"] = "打开最新报告", ["zh-TW"] = "開啟最新報告", ["en"] = "Open latest" },
        ["secPets"] = new() { ["zh-CN"] = "九只 AI 娘", ["zh-TW"] = "九隻 AI 娘", ["en"] = "Nine AI girls" },
        ["enableAll"] = new() { ["zh-CN"] = "全部开启", ["zh-TW"] = "全部開啟", ["en"] = "Enable all" },
        ["disableAll"] = new() { ["zh-CN"] = "全部关闭", ["zh-TW"] = "全部關閉", ["en"] = "Disable all" },
        ["enable"] = new() { ["zh-CN"] = "启用", ["zh-TW"] = "啟用", ["en"] = "Enable" },
        ["setAsBg"] = new() { ["zh-CN"] = "设为背景", ["zh-TW"] = "設為背景", ["en"] = "Set as BG" },
        ["petSettings"] = new() { ["zh-CN"] = "设置", ["zh-TW"] = "設定", ["en"] = "Settings" },
        ["proMode"] = new() { ["zh-CN"] = "专业模式", ["zh-TW"] = "專業模式", ["en"] = "Pro mode" },
        ["openProMode"] = new() { ["zh-CN"] = "打开专业模式", ["zh-TW"] = "開啟專業模式", ["en"] = "Open Pro mode" },
        ["proModeHint"] = new() { ["zh-CN"] = "硬件检测界面（CPU / GPU / 内存主板 / 磁盘）。开启后禁用透明背景、折射与高斯模糊", ["zh-TW"] = "硬體檢測介面（CPU / GPU / 記憶體主機板 / 磁碟）。開啟後停用透明背景、折射與高斯模糊", ["en"] = "Hardware inspector (CPU / GPU / memory & board / disks). Disables transparent background, refraction and blur" },
        ["currentBg"] = new() { ["zh-CN"] = "当前背景", ["zh-TW"] = "目前背景", ["en"] = "Current BG" },
        ["savedAt"] = new() { ["zh-CN"] = "已保存", ["zh-TW"] = "已儲存", ["en"] = "Saved" },
        ["footHint"] = new() { ["zh-CN"] = "配置写入 settings.json（v9），与 PowerShell 版共用", ["zh-TW"] = "設定寫入 settings.json（v9），與 PowerShell 版共用", ["en"] = "Config written to settings.json (v9), shared with the PowerShell build" },
        ["recenter"] = new() { ["zh-CN"] = "桌宠重新居中", ["zh-TW"] = "桌寵重新置中", ["en"] = "Re-center pet" },
        ["quit"] = new() { ["zh-CN"] = "退出程序", ["zh-TW"] = "結束程式", ["en"] = "Quit" },
        ["transparent"] = new() { ["zh-CN"] = "透明（现在这样）", ["zh-TW"] = "透明（現在這樣）", ["en"] = "Transparent (current)" },
        ["black"] = new() { ["zh-CN"] = "黑色", ["zh-TW"] = "黑色", ["en"] = "Black" },
        ["white"] = new() { ["zh-CN"] = "白色", ["zh-TW"] = "白色", ["en"] = "White" },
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
