# AI娘集中营 · F0.0.1-alpha（Avalonia 内核）

> 这是「换内核」的验证原型（P0），与 PowerShell 版并存，**未上传 GitHub**。

## 目标（P0 验收线）

| 指标 | 目标 | 实测 |
|---|---|---|
| 冷启动（进程启动 → 窗口显示） | < 600 ms | **374 ms** ✅ |
| 常驻内存（单进程） | < 120 MB | **137 MB** ⚠️（PowerShell 版 385 MB） |
| 粒子 500 个帧率 | ≥ 58 fps | **59.9 fps** ✅ |
| 磨砂 | Win11 DWM / Win10 兜底 | Win10 **SWCA Acrylic** ✅ / Win11 待验 |
| 点击穿透 | 可切换 | 已实现 ✅ |

## 运行

```powershell
# 需要 .NET 8 SDK（本机已装到 C:\dotnet，或系统 PATH）
$env:PATH = "C:\dotnet;" + $env:PATH
cd next\AIGirlsHubNext
dotnet build -c Release
dotnet run -c Release
```

或直接跑产物：`next\AIGirlsHubNext\bin\Release\net8.0-windows\AIGirlsHubNext.exe`

## 交互

- **左键拖动** 移动窗口
- **右键菜单**：切换点击穿透 / 粒子 100·500·1000 / 复制指标 / 退出
- 托盘图标：显示 / 隐藏 / 退出
- 底部 HUD 实时显示：冷启动 ms、常驻 MB、帧率、粒子数、磨砂方式、穿透状态

## 指标落盘

`%LOCALAPPDATA%\AI娘集中营-F0\metrics.json` 和 `metrics.log`（每秒一条）。

## 技术选型

- **Avalonia 11.2.3**（Skia 渲染）+ .NET 8
- 透明/磨砂：DWM 系统背景（Win11）→ 旧 Mica(1029) → SWCA Acrylic → Blur，代码在 `Native/Glass.cs`
- 点击穿透：`WS_EX_LAYERED | WS_EX_TRANSPARENT`
- 粒子：自绘 `Control.Render` + 16ms 定时器（后续换 `CompositionTarget` / 自定义 Skia 循环）

## 下一步（P1）

配置读写（兼容 `settings.json` v9）→ 多语言 → 托盘/单实例 → 安装器 payload。
