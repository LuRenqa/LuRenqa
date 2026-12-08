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

## P1 进度（2026-12-08）

已落地底座：

| 能力 | 实现 | 验证 |
|---|---|---|
| 配置读写 | `Core/ConfigStore.cs`：直接增量读写 PowerShell 版 `settings.json`(v9)，未知字段原样保留 | `--selftest` 通过 |
| API Key | DPAPI(CurrentUser) 加密，落盘只有 `apiKeyEnc`，旧明文自动清除 | 往返 + 无明文断言 |
| 多语言 | `Core/I18n.cs`：zh-CN / zh-TW / en，右键菜单可实时切换 | 三语断言 |
| 单实例 | `Core/SingleInstance.cs`：命名互斥体，第二次启动直接退出 | 实测只留 1 个进程 |
| 自检 | `AIGirlsHubNext.exe --selftest` → 14 项断言 + 写 `%LOCALAPPDATA%\AI娘集中营-F0\selftest.txt` | 14 passed / 0 failed |

接入后实测：冷启动 403 ms、常驻 140 MB、500 粒子 59.9 fps、磨砂 swca-acrylic。

## P1 进度（回合 2 · 桌宠本体）

| 能力 | 实现 | 验证 |
|---|---|---|
| 素材定位 | `PetAssets.cs`：env `AIHUB_ASSET_ROOT` → `D:\AI娘集中营` → 开发目录，自动找 esports/icons | 读到 neko 立绘 |
| 立绘显示 | 按显示宽度解码（320px，避免整幅 1024×1536 进内存） | 截图可见 |
| 呼吸/浮动 | vsync 帧回调里改 `ScaleTransform`/`TranslateTransform`（围绕底边） | 59.9 fps |
| 气泡 | 点击/菜单触发，从安装目录 `mutter-lines.txt` 取真实台词，淡入淡出 | 截图 "写首俳句吧…" |
| 拖拽 | 增量位移 + 3px 阈值区分点击与拖动 | 手测 |
| 形象切换 | 右键菜单循环 9 只（whale/neko/glm/grok/kimi/qwen/mimo/gptniang/xiaoke），写回 `petId` | 配置已落盘 |

接入后实测：冷启动 **314 ms**、常驻 **151–153 MB**（含贴图）、500 粒子 **59.9 fps**、磨砂 swca-acrylic、自检 14/14。
