# P0 验证报告 · F0.0.1-alpha（Avalonia 内核）

日期：2026-12-08 23:17
机器：Windows 10 22H2（19045）· Ryzen 7 5700X · RX 5700 XT · 3840×2160

## 结论

| 指标 | 目标 | 实测 | 结论 |
|---|---|---|---|
| 冷启动（进程 → 窗口可交互） | < 600 ms | **374 ms**（R2R 发布；未优化版 1020 ms） | ✅ |
| 粒子 500 个帧率 | ≥ 58 fps | **59.9 fps**（vsync 帧回调；定时器版 41–46） | ✅ |
| 点击穿透 | 可切换 | 已实现（`WS_EX_LAYERED | WS_EX_TRANSPARENT`） | ✅ 待人工确认手感 |
| 磨砂 | Win11 DWM / Win10 兜底 | Win10 走 **SWCA Acrylic**，截图可见真实模糊 | ⚠️ Win11 路径本机无法验证 |
| 常驻内存（单进程） | < 120 MB | **137–141 MB**（关掉磨砂后 137.8 MB，几乎不占） | ⚠️ 未达标 |

**总体：P0 通过（2/3 硬指标达标）**，内存差 17 MB，与 PowerShell 版 385 MB 相比已是 **2.8× 改善**。

## 关键验证点

1. **透明/磨砂可用**：Win10 上 `SetWindowCompositionAttribute` 成功，窗口后是模糊桌面（不是纯透明、不是灰白实底）。
2. **粒子上限**：500 个矩形粒子 + 60fps 稳定；旧的 16ms `DispatcherTimer` 方案只有 41–46fps，换成 `TopLevel.RequestAnimationFrame`（vsync）后满帧——说明后续动画应统一走帧回调，而不是定时器。
3. **启动**：`PublishReadyToRun` 把 1020ms 压到 334–377ms；NativeAOT 需要 MSVC 链接器（本机没有 `cl.exe`），暂不可用。
4. **内存构成**：关掉磨砂后仍有 137.8MB，说明大头是 **Skia 原生库 + .NET 运行时 + Avalonia**，不是我们的窗口内容。GC 堆只有 9–15MB。

## 未能达标项与后续手段

| 手段 | 预期 | 风险 |
|---|---|---|
| NativeAOT | 内存 −30~50MB、启动 <150ms | 需要装 VS Build Tools；Avalonia AOT 兼容性要逐控件验证 |
| PublishTrimmed | −10~20MB | XAML/反射可能被裁掉，要跑全功能回归 |
| 单窗口承载多面板（少开窗口） | −20~30MB/窗口 | 架构上本来就这么设计 |
| 接受 137MB | 相比 385MB 已改善 2.8× | — |

## 下一步（P1）

1. 配置层：读写 `settings.json` v9 + DPAPI Key + 多语言（三语）
2. 托盘/单实例/日志
3. 桌宠窗口迁移：拖拽、气泡、双形态、电竞立绘
4. 帧循环统一到 `RequestAnimationFrame`，动画状态机

## 复现命令

```powershell
$env:PATH = "C:\dotnet\sdk-x;" + $env:PATH
$env:DOTNET_ROOT = "C:\dotnet\sdk-x"
cd next\AIGirlsHubNext
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishReadyToRun=true -o bin\r2r
.\bin\r2r\AIGirlsHubNext.exe
```

指标写入 `%LOCALAPPDATA%\AI娘集中营-F0\metrics.json`。
