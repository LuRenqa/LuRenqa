# AI娘集中营 · F0.0.1-alpha（Avalonia 内核）

> 这是「换内核」的验证原型（P0），与 PowerShell 版并存，**未上传 GitHub**。

## 目标（P0 验收线）

| 指标 | 目标 | 实测 |
|---|---|---|
| 冷启动（进程启动 → 窗口显示） | < 600 ms | **374 ms** ✅ |
| 常驻内存（单进程） | < 120 MB | **私有 112–115 MB ✅ / 工作集 136–145 MB**（PowerShell 版 507/546 MB） |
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

## P1 进度（回合 3 · 设置窗口）

| 能力 | 实现 | 验证 |
|---|---|---|
| 设置窗口 | `SettingsWindow.axaml(.cs)`：通用 / API Key / 语言 / 界面背景 / 九只角色 / 底部按钮 | 截图可见 |
| 通用 | 液态玻璃、启动打开设置、温度提示 CPU/GPU（65–95 下拉） | 改后写回 settings.json |
| API Key | 掩码显示现有 Key，保存走 DPAPI，格式校验 `sk-` 前缀 | 已保存 |
| 语言 | 三语下拉，切换后**重建窗口**（文案是建窗时取的） | 重建生效 |
| 界面背景 | 透明/黑/白 + 九只立绘壁纸，写入 `uiBackground` | 与 PS 版同字段 |
| 九只角色 | 头像 + 名称 + 启用勾选 + 设为背景 + 全部开/关 | 勾选状态与配置文件一致 |
| **兼容性修复** | PS 版 `enabled` 是**对象映射** `{id:bool}`，此前按数组处理会破坏配置；现在两种都能读、写回统一对象映射 | selftest 新增 3 条断言 |

自检现在 **17 passed / 0 failed**。两窗同开实测：冷启动 376 ms、内存 169 MB、59.9 fps。

已知简化（后续补）：设置窗口文案暂时只有中文；背景选择暂只改配置，未做设置窗自身的背景渲染。

## P1 进度（回合 4 · 性能监控）

| 能力 | 实现 | 验证 |
|---|---|---|
| 传感器 | `Sensors/SensorService.cs`：反射加载安装目录 `lhm/LibreHardwareMonitorLib.dll`，**自定义 AssemblyLoadContext 解析同目录依赖**（.NET 8 不会自动找） | `--sensors` 实测：CPU 48–52°C/52–58W、双 GPU、内存 |
| 兜底 | LHM 失败自动退 `PerformanceCounter`（CPU 总占用 / 可用内存） | 有 fallback 分支 |
| 监控窗口 | `PerfWindow`：CPU / 内存 / 每张 GPU 一张卡，1 秒采样 + 折线 | 截图可见实时数值 |
| 折线 | `Sparkline`：环形历史 + 自适应缩放，Skia 直接画 | 曲线随负载变化 |
| 入口 | 桌宠右键 / 托盘菜单「性能监控」 | 已接 |

实测（桌宠 + 监控两窗）：启动 401 ms、内存 194 MB（LHM 驱动 + 采样线程）、桌宠 59.9 fps。

已知简化：暂无录制/HTML 报告；风扇这台机器 LHM 报 0（按 >0 才显示）。

## P1 进度（回合 5 · 录制 + 报告）

| 能力 | 实现 | 验证 |
|---|---|---|
| 录制 | `Recorder.cs`：每秒一条，最多 1 小时，GPU 数量自动补齐 | 14 秒实测 12 条 |
| 报告 | `ReportWriter.cs`：自包含 HTML（深色主题 + KPI 卡 + 内联 SVG 折线，无外部依赖） | 4.4KB，7 条曲线，KPI 正确 |
| 界面 | 监控窗新增「开始记录 / 结束记录 / 打开报告」 | 端到端跑通 |
| 测试钩子 | `F0_PERF_RECORD=<秒>` 自动开始并到点停止出报告；`F0_OPEN_PERF=1` 启动即开监控 | 自动化验证 |

实测：记录 12 秒 → `%LOCALAPPDATA%\AI娘集中营\reports\性能记录-*.html`，CPU 平均 11%/峰值 16%/温度峰值 50°C、内存峰值 41%、GPU1 平均 48%、GPU2 平均 76% 全部与实时数据一致。

## P1 进度（回合 6 · 打包与安装）

| 能力 | 实现 | 验证 |
|---|---|---|
| 发布 | 框架依赖 + ReadyToRun 多文件发布（`dist/f0-pkg`） | 启动正常 |
| 打包 | `installer/build-package.ps1`：exe 全家桶 + assets（esports/icons/lhm/mutter）+ 安装脚本 | `dist/F0.0.1-alpha`（60.7 MB） |
| 安装 | `install.ps1`：检查 .NET 8 Desktop Runtime → 复制 → 桌面/开始菜单快捷方式 → 登记「应用与功能」 | 装到 `D:\AI娘集中营-F0` ✅ |
| 卸载 | `uninstall.ps1`：停进程 → 删快捷方式/注册表 → 延时删目录（保留用户配置） | 目录/快捷方式/注册表全清 ✅，`settings.json` 保留 ✅ |
| 运行 | 已安装版从自身 `assets/` 找素材（`PetAssets` 新增 BaseDirectory/assets 候选） | 截图：启动 473ms、148MB、59.9fps |

**已知问题**：`PublishSingleFile=true`（框架依赖）在本机启动即崩溃（`0xC0000602`），自包含单文件可用但内存 219MB；因此打包采用多文件发布。

## P1 进度（回合 7 · 收尾三项）

| 能力 | 实现 | 验证 |
|---|---|---|
| 设置窗三语 | 30+ 条文案进 I18n；英文标签列宽自适应（120→150） | 英文界面截图完整无截断 |
| 界面背景生效 | `Backdrop.cs`：透明=磨砂、黑/白=纯色、角色=立绘（模糊 26px）+ 半透明壳 | 设置窗显示 Gemini 立绘背景 |
| 报告悬浮读数 | 每条曲线内嵌 `data-values`，鼠标移动出现十字线 + 「秒数 · 数值」浮窗 | 报告含 7 个 plot/7 条 cross/脚本，Edge 渲染正常 |
| 报告测试探针 | `--report-test` 用合成数据生成报告（不依赖 UI/传感器） | 40 条样本 → 9.7KB 报告，7 张图 |
| 安装包刷新 | 重新打包并覆盖 `D:\AI娘集中营-F0` | 60.8 MB，已更新 |

实测：英文界面启动 353 ms、内存 183 MB（桌宠+设置两窗）、59.9 fps。

## 回合 10 修复（用户反馈）

1. **拖动跟不上鼠标**：`Window.Position` 是物理像素，指针位移是 DIP；现在按 `RenderScaling` 折算（175% 缩放下 1 DIP = 1.75 px），改用「按下时窗口位置 + 位移×缩放」的绝对计算，避免累积漂移。
2. **设置窗不能拖动、没有最大化**：标题栏 `BeginMoveDrag`；标题栏加「□」最大化/还原按钮（最大化时去掉圆角与外边距）；`CanResize` 打开。
3. **穿透后点不到桌宠**：新增应急出口
   - 全局快捷键 **Ctrl+Alt+F** 关闭点击穿透（120ms 轮询 `GetAsyncKeyState`，穿透状态下同样生效）
   - 托盘菜单新增「关闭/开启点击穿透」
   - 关闭后桌宠冒泡提示

验证：快捷键实测 `clickThrough: True → False`；设置窗三个按钮（最小化/最大化/关闭）截图确认。拖动因合成鼠标事件无法被 Avalonia 识别，未做自动化验证，需要人工确认。

## 回合 11 修复

1. **拖动改为系统级拖动**：不再手算坐标（DIP/物理换算+相对坐标会形成反馈），按下时直接 `BeginMoveDrag`，由 Windows 移动窗口——原生跟手、快速拖动不再抖；松开位移 ≤4px 视为点击（仍然冒泡）。
2. **F 版单文件安装程序**：`next/installer/build-exe.ps1`（复用 PowerShell 版的 C# 引导技术：zip 载荷 + csc 编译），产物 `dist/AI娘集中营F0-安装程序.exe`（47.9MB），并已复制到桌面。
3. **穿透说明**：穿透 = `WS_EX_TRANSPARENT`，鼠标事件全部下传给桌面/下层窗口，桌宠不再响应点击与拖动（好处是不挡桌面操作）。退出方式：**Ctrl+Alt+F** 或托盘菜单「关闭点击穿透」。

## 回合 12 修复（用户反馈）

1. **壁纸背景不显示**：26px 模糊把立绘糊成色块；改为清晰立绘 + 半透明白纱（#33FFFFFF），设置窗三处按钮/布局不变。
2. **透明模式要 iOS 液态玻璃**：设置窗/监控窗现在会调用系统磨砂（SWCA），并把系统磨砂染色从 `0x99FFFFFF` 降到 `0x40FFFFFF`、外壳降到 `#59FFFFFF`，不再是白底。
3. **监控窗缺小窗/最大化、数据不全**：
   - 新增「小窗」按钮（560×760）和「□」最大化/还原；
   - 数据不全的根因是**裁剪版安装包**里 LHM 加载失败（它引用 .NET Framework 的 mscorlib，自包含裁剪后没有该门面）→ 发布改回**框架依赖**（需要 .NET 8 Desktop Runtime，安装器会检测提示），实测 `LHM load: True`，CPU 45°C/40W、双 GPU 温度功耗全部回来；
   - 安装器增加「先清理旧版本文件」，避免自包含/框架依赖混装导致启动失败。

## 回合 13 修复（用户反馈）

1. **快捷方式/任务栏没图标**：csproj 加 `<ApplicationIcon>Assets/app.ico</ApplicationIcon>`（exe 嵌入图标），三个窗口设置 `Window.Icon`；安装器重建快捷方式（IconLocation 走 exe）。
2. **性能监控内容少**：重写监控窗，卡片恢复为 帧率 / CPU / GPU1..2 / 内存 / 显示器 / 磁盘 / 网络 / 功耗；窗口默认 880×980，小窗 480×820；工具栏两行固定，任意尺寸都能看到「开始/结束记录」。
3. **选择软件/硬盘没了**：工具栏恢复「监控软件」（进程列表，帧率用 PresentMon 采集）+「硬盘」（按盘符映射 PhysicalDisk 实例）。
4. **记录按钮只有最大化才有**：按钮移到工具栏第二行（StackPanel），不再随宽度溢出。
   另修：LHM 初始化慢（5–8s）导致窗口先空白 → 先跑 CIM 采样、LHM 就绪后自动切；首帧网络数值异常已预热计数。

## 回合 14 修复（用户反馈）

1. **背景角色掐头去尾**：立绘改 `Stretch=Uniform`（等比完整显示，不再裁边）。
2. **液态玻璃 → 高斯模糊开关**：标签改为「高斯模糊」；开=当前磨砂；关=去掉系统磨砂（`Glass.Disable`），外壳几乎全透明 + 多色渐变彩虹描边 + 大阴影。
3. **界面背景下拉被裁**：`Row()` 改成控件一行、提示换行在下，提示 `TextWrapping=Wrap`，不再被窗口右边缘切掉。
4. **监控窗两组按钮**：加 `SystemDecorations=None` + `ExtendClientAreaChromeHints=NoChrome`，系统标题栏按钮不再出现。


## 回合 21 · 动效与界面效果（专项接手）

先说结论：**动效系统从 0 到 1，玻璃从「静态白板」到「有反光面的玻璃 + 真折射」**。

### 1. 动效系统（新增 `Motion.cs`）

全工程原来 `Animation / Transition / Easing` 出现次数是 **0**，所有窗口都是硬切。现在有统一 token：

| token | 值 | 用途 |
|---|---|---|
| `Fast / Base / Slow` | 120 / 200 / 320 ms | 按钮 / 面板 / 窗口 |
| `OutCubic · InCubic · OutBack` | — | 进入 / 退出 / 回弹 |

落地：
- **按钮回弹**（`App.axaml` 全局 style）：按下 scale 0.96，松开弹回，全应用一次配好
- **窗口开合**：`Motion.PopIn` 0.96→1 淡入；关闭走 `CloseAnimated` 反着来
- **最大化/还原**：圆角 18↔0、margin 10↔0 补间（原来是突变）
- **监控窗卡片**：建卡时淡入 + 上移 10px，GPU 卡后建自然错峰
- **桌宠气泡**：淡入淡出同时上浮 8px
- **右键菜单**：逐项 20ms 错峰入场（拿不到容器时安静跳过）
- 关闭：`F0_NOANIM=1`

### 2. 玻璃观感（`Backdrop.cs` 重写 + 新增 `Specular.cs`）

- **跟随指针的镜面高光**：柔光斑跟着鼠标走、带阻尼拖尾，放在内容层之下不压字
- **成对描边 + 内阴影**：外亮内暗两条 1px inset 线 + 内阴影体积 + 外阴影，靠 `BoxShadows(IsInset)`
- **玻璃浓度档位**：透 / 标准 / 实（`settings.json: glassLevel`），浅色壁纸看不清字就调「实」
- 关高斯模糊时的高光边改成上亮下暗的四段白渐变（iOS 高光，不再是彩虹边）

### 3. 真折射液态玻璃（新增 `GlassCapture.cs` / `LiquidGlass.cs`，默认关）

原理：`SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE)` 把自己排除出屏幕捕获 → 抓到的是窗口背后的真实桌面 → 按透镜映射（切比雪夫距离 + smoothstep，中心不动、边缘放大 22%）算进像素 → 贴回窗口内层，染色压在它上面保证可读。

**代价**：开了这个模式，本窗口不会被截图/录屏捕获（OBS、Win+Shift+S 都拍不到）。所以默认关闭，设置里可开，提示写清楚了。

踩过的坑（都记在代码注释里）：
- 分格缩放放 `Render` 里 → 每帧上百次缩放绘制，Skia 临时表面把内存顶到 **2.2GB**、帧率掉到 **2.3fps**
- 抓屏（20ms）+ 缩放（14ms）放 UI 线程 → 帧率 20fps
- 最终方案：抓屏/缩放/透镜全部在后台线程算成字节，UI 线程只做 1ms 级 memcpy

实测（Win10 19045 / 4K / RX 5700 XT）：

| 场景 | 内存 | 帧率 |
|---|---|---|
| 基准（无折射） | 170 MB | 60.0 fps |
| 折射开 | 204 MB | 59.9 fps |

验证方式：折射开后本窗口从系统截图里消失（已确认）→ 用 debug 日志确认抓到的画面非黑（`cap=630x519 avg=83`）；透镜几何用 `F0_REFRACT_NOEXCLUDE=1 F0_REFRACT_OFFSET=-1600,0` 抓另一块桌面截图确认。

回归：`--selftest` 17 passed / 0 failed。

## 回合 22 · 液态玻璃 v2：真着色器折射（用户反馈「开启前后无差异」）

**先找原因**：上一版的折射只在「透明背景 + 关高斯模糊」时才走，而用户配置是**角色壁纸**背景 → `GlassOn` 恒为 false，开关自然一点变化都没有。这是逻辑挡死的，不是效果弱。

**重做**（参考 LiquidGlassAvaloniaUI 的 SKSL 管线：圆角 SDF → 边缘位移 → 七通道色散 → 边缘高光 → 交互高光）：

| 文件 | 作用 |
|---|---|
| `GlassShaders.cs` | 三段 SKSL：透镜/色散、边缘高光、指针径向高光 |
| `GlassLayer.cs` | `Control` + `ICustomDrawOperation` → `ISkiaSharpApiLeaseFeature` 拿 `SKCanvas` 画 |
| `SettingsWindow` / `PerfWindow` | 壁纸模式：合成「 Cover 模糊铺底 + Uniform 主体 」→ 透镜去掰整幅图 |

关键坑（都写进注释了）：
- 本机 SkiaSharp 2.88.9 = **Skia m88 老方言**：子着色器用 `sample(content, c)` 不是 `content.eval(c)`；没有 `step/smoothstep`；函数不能返回 bool。先用 `.tmp-ctx/glassprobe` 编过再进主程序。
- 运行时着色器里的 `coord` 是**设备像素**，不是 DIP。按 DIP 传 size/margin 会把 4K@175% 的整块面板当成边缘带 → 全屏扭曲。现在把画布切到「控件原点为 (0,0) 的设备像素坐标系」再算。
- 壁纸模式必须先把「模糊铺底 + 等比主体」合成成一张图再上透镜，否则两侧空白没东西可折射，看起来还是没效果。
- 同一张图不能既给 `BgImage` 又给玻璃层，会错位成重影。

**效果**（同一窗口、同一次会话内 A/B）：面板换成玻璃、壁纸被透镜在四边拉扯、边缘高光、鼠标划过有跟随反光。A/B 像素差：平均 29/255，38% 像素变化 >24。

**实测**：启动 515 ms、内存 226 MB（桌宠 + 设置 + 监控三窗）、59.9 fps；`--selftest` 17/17。

## 回合 23 · 折射改成「实时桌面」（用户反馈：开启后变固定背景）

上一版为了「壁纸也要有东西可折射」，把壁纸合成成一张静态图塞进透镜 —— 观感是固定背景，不是实时玻璃。用户要的是**活的桌面**。

改成：
- `DesktopFeeder.cs`：把窗口背后那块屏幕按 ~14fps 抓下来喂给 `GlassLayer`，抓屏/缩放全在后台线程，UI 只做 memcpy。
- 折射开启 = 不管背景选的是壁纸还是透明，玻璃板都折射实时桌面；壁纸暂时让位，关掉折射就回来。
- 设置窗、监控窗都用同一套 `DesktopFeeder`。

**两个崩溃坑**（都是跨线程/字段没初始化，实测踩出来）：
1. `AccessViolationException` 在 `SKImage.get_Width()`：UI 线程 Dispose 了正在被渲染线程用的 `SKImage`。→ 改成只换引用不 Dispose，交给 Skia 的引用计数 + GC 终结器。
2. `NullReferenceException`：`PerfWindow` 的这个类**没有生成 x:Name 字段**（它自己写了 `InitializeComponent`），`Shell/BgImage/Veil/GlassFx` 全是 null，之前 `Backdrop.Apply` 被 try/catch 静默吞掉了（所以监控窗从来没显示过壁纸）。→ 全部改成 `FindControl<T>()`。

**实测**：开启折射、桌宠+设置+监控三窗，60 fps、233 MB、启动 531 ms；连续跑 20 秒不崩；抓屏频率实测 ~14fps。

**代价（必须知道）**：折射开启时窗口会被 `WDA_EXCLUDEFROMCAPTURE` 排除，**录屏/截图都拍不到它**。要录演示视频就先关掉折射。

## 回合 24 · 修「缩放撕裂」+ 监控窗回退非玻璃

用户截图里的横条纹是**画面撕裂**：抓屏复用同一块 `SKBitmap`，渲染线程正在采样时后台线程往同一块内存里写 → 一行行错位。
修法：`DesktopFeeder` 改成**每帧一块新位图**，交给层之后绝不再写；旧图交给 GC（Skia 的引用计数保证不会用一半被释放）。

另：性能监控窗按需求**不再用液态玻璃**（去掉 `GlassLayer` 与 `DesktopFeeder`，回到原面板外观）。

## 回合 25 · 去掉彩虹边（用户：折射全是彩虹纹）

透镜里的七通道色散（`Dispersion = 0.75`）把 46 DIP 宽的折射带整圈染成了彩带。用户明确不要彩虹。
→ 默认 `Dispersion = 0`，透镜只做几何位移，颜色原样。着色器里的色散代码保留，需要时调一个数就能开。

## 回合 26 · 彻底换掉 Skia 自定义绘制（修横向撕裂/缩放错乱）

用户连续两次截图都看到十几条横向错位纹理。排查结论：
- 抓屏内容本身是干净的（`F0_REFRACT_DUMP=1` 把抓到的位移图直接存 PNG，完全正常）；
- 出问题的是**在真实窗口里用 `ICustomDrawOperation` + `canvas.SetMatrix` 自绘**：和 Avalonia 合成器的画布变换会互相干扰，再叠加 `WDA_EXCLUDEFROMCAPTURE` 的合成路径，就出现横向撕裂 / 内容被整体缩小。

于是整条链路重写，**不再有任何 Skia 自定义绘制**：
- `GlassCpu.cs`：把透镜数学（圆角矩形 SDF + circleMap + 梯度位移 + 双线性采样）搬到 C#，在后台线程直接算进像素；
- `DesktopFeeder`：抓屏（只在抓的那 20ms 临时排除自己）→ 缩放 → CPU 位移 → 每帧一张新的 `WriteableBitmap`；
- `GlassLayer`：只做 `DrawImage` + 染色 + 圆角高光，纯 Avalonia 控件。

顺带好处：排除只在抓屏那一瞬间生效，**窗口大部分时间是能被录屏/截图拍到的**。
实测：启动 511 ms、59.7 fps、200 MB（桌宠+设置），连续 20 秒不崩。

## 回合 27 · 折射性能优化（用户：很卡）

原来一帧 = CopyFromScreen 20ms + DrawImage 缩放 14ms + 逐像素 SDF/双线性 20~40ms ≈ 60~75ms，
12fps 就要吃掉大半个核，整机发卡。四处改：

| 改动 | 效果 |
|---|---|
| 位置映射表只算一次（尺寸/圆角/带宽/强度不变就复用），存整数基址 + 8bit 小数 | 去掉了逐帧的 SDF/开方/归一化 |
| 只处理「边缘折射带」的像素（约全幅 25%），中间原样拷贝 | 工作量降到 1/4 |
| 抓屏 + 缩放合成一次 `StretchBlt`（HALFTONE），不再「整幅抓 + 再缩放」 | 34ms → ~12ms |
| 抓屏线程 `BelowNormal` + 输出双缓冲 | 不跟 UI 线程抢 |
| 刷新 12.5fps → **20fps**（省下来的预算换跟手感） | 明显更跟手 |

实测（桌宠+设置两窗）：折射开 **28.9% 单核**、折射关 4.9% 单核；帧率仍 59.7fps。

## 回合 28 · 折射延迟降到 ~2 帧

用户反馈 20fps 还是"延迟很大"。把三块预算重新分配：

| 项 | 值 |
|---|---|
| 采样间隔 | 26ms → **16ms（60fps）** |
| 抓屏比例 | 0.33 → **0.32**（StretchBlt 一步缩，越小的图越便宜） |
| 位图 | 改成 **3 张轮换**，不再每帧 new WriteableBitmap |

端到端延迟 ≈ 采样间隔 16ms + 抓屏/位移 ~6ms + 合成呈现 ~16ms ≈ **38ms（约 2 帧）**，
比上一版的 ~80ms 少一半。

实测：单核 CPU **39%**（60fps 采样）、应用仍 59.7fps、内存 190MB。

## 回合 29 · 修「两层」+ 再压延迟

**两层**的根因：上一版把抓屏改成 `StretchBlt` 后，GDI 写进 DIB 的 alpha 是 0；
位图却按 `AlphaFormat.Premul` 交给 Avalonia → 整块**透明**。
于是「真实的桌面」透出来 + 只有边缘折射带（那里我把 alpha 写成 255）是抓屏内容 → 看着就是两层。
修：位图改 `AlphaFormat.Opaque` + 位移后强制 alpha=255。

**延迟**：上采样间隔已经 16ms，这轮补上「交图用 `DispatcherPriority.Render`」，
让新图赶在下一帧合成前落地，少掉最多一整帧。

## 回合 30 · 延迟再压 + 补一批动效

**延迟**：采样间隔 16ms（60fps 采样）+ 抓屏 0.30 缩放 + 交图走 `DispatcherPriority.Render`。
端到端约 1.5–2 帧（30–35ms）。实测：单核 39%（折射关 4.5%），桌宠 55.5fps（关掉折射 59.9fps，差的 1.3ms/帧就是位图上传+合成）。

**新加的动效**：
1. 玻璃面板上恢复「跟随指针的柔光」（之前重写时被关掉了）
2. 设置界面每一行玻璃框 **hover 提亮**（150ms 背景过渡）
3. 设置界面打开时 **各分区依次淡入上浮**（stagger 60ms）
4. 桌宠 **点击压扁—回弹**（点击时有 0.34s 的卡通挤压）
5. 性能监控 **数值变化时轻微放大一下**（CPU/内存卡片）

> 注：采样想更快只能上 DXGI Desktop Duplication（GDI 抓屏每次约 6ms 是硬成本）。

## 回合 31 · 修 Win11 开折射闪白（用户反馈）

现象：Win11 用户开折射后，整块背景变白 + 不停闪。

根因（两处，都是「排除自己」这件事在 Win11 上的后果）：
1. **每帧开关 `WDA_EXCLUDEFROMCAPTURE`**：60fps 就是每秒 120 次调用，Win11 的 DWM 会因此反复重建窗口表面 → 闪烁。
2. 排除状态下抓到的帧在某些驱动上是**全白/全黑**，直接推给玻璃 → 白屏一帧一帧闪。

修法：
- 排除改成**常驻**（开折射时设一次、关时清一次），不再逐帧开关；
- 抓完先做**空白帧检测**（整幅 >90% 像素接近全白或全黑 → 丢弃这一帧，保留上一帧），绝不把白帧推上去；
- 连续 2 秒都是无效帧 → 判定这台机器上抓屏折射不可用，**自动关掉折射**并在设置底部提示，避免用户对着闪屏。
- 想要「可录屏」的用户可设环境变量 `F0_REFRACT_RECORDABLE=1` 回到逐帧开关（代价就是可能闪）。

Win10 本机回归：折射保持开启 25s 未被误判关闭，60fps、188MB。

## 回合 32 · 小窗改 beta 风格 + 传感器缺失不再显示 -1

1. **小窗**：改成 beta 版那种「帧率大数字 + 帧率曲线 + 其余全是文字」，窗口 320×470，带浅色底板保证可读；
   工具栏/卡片在窗口模式隐藏，左上角「标准」切回。
   `Sparkline` 的 x 轴改成按当前点数铺满整宽（以前刚开始只有左边一小截）。
2. **传感器**：CPU/GPU 温度/功耗读不到时显示「—」而不是 `-1°C / -1.0W`；CPU 卡片副标题加提示
   「温度/功耗不可用（需 LHM 驱动权限）」。
3. **读取更宽容**：CPU 硬件上任何 0–125°C 的 Temperature 传感器都收（Tctl/Tdie/CCD/Core 命名各版本不同）；
   功耗认 Package/PPT/SoC/Cores；顶层没有时再翻一遍 `SubHardware`（每核心温度常挂那里）。

## 回合 33 · 菜单合并 / 窗口圆角去白边 / 中文字体截头

1. **右键菜单合二为一**：电竞、粒子、音效、碎碎念 改成单个复选项（`MenuItemToggleType.CheckBox`），
   不再「X：开 / X：关」两行；状态1/状态2 仍是二选一。
2. **窗口外观**：设置窗改成和监控窗一样的无边框客户端（`ExtendClientAreaToDecorationsHint` + `NoChrome`），
   并用 DWM 属性 33/34 设**圆角 + 去掉系统画的那圈边框**（Win11 浅色主题下那圈白边）。
   Win10 没有这两个属性，调用失败但无害。
3. **中文字被截头**：默认字体是 `Inter`（`WithInterFont()`），它没有中文字形，回退时行高按 Inter 算，
   中文顶部就被切掉。改成 `FontManagerOptions.DefaultFamilyName = "Microsoft YaHei UI"`，
   回退链 YaHei → Segoe UI。

## 回合 34 · 去掉窗口四周那一圈背景

「周围这一圈」是 `BgImage`/`Veil` 铺在**窗口根 Grid** 上：外壳 `Shell` 有 10px 外距（为了投影），
那 10px 里就露出了壁纸/底色，形成一圈边。

修：把 `BgImage` + `Veil` 挪进 `Shell` 内部，并给 `Shell` 加 `ClipToBounds`，
于是背景只在外壳的圆角矩形里，外面那圈变回透明。

## 回合 35 · 按钮文字被截（Fluent 默认上下内边距）

换成雅黑默认字体后，Fluent 主题给 Button 的默认上下内边距（5px）会把 26–30px 高的按钮里 12.5px 的中文挤到截头。
App.axaml 全局给 Button 设 `Padding=10,2` + 水平/垂直居中，所有按钮（打开报告目录、设为背景、启用…）字都完整了。

## 回合 36 · 液态玻璃三种模式统一成自绘管线

用户反馈：① 开折射背景很糊；② 透明 + 高斯模糊有一圈很丑的外边框；③ 折射时高斯模糊只会变白。

- **统一管线**：高斯模糊和折射都走 `DesktopFeeder`（抓屏 → 可选高斯模糊 → 可选透镜 → 贴回 `GlassLayer`），
  不再用 DWM/SWCA 磨砂（它会把窗口 10px 外距也糊掉 → 那圈外边框）。设置窗 & 监控窗都 `Glass.Disable`。
- **真高斯**：`GlassCpu.Blur` 可分离 box blur（H+V，两遍≈高斯），由 `DesktopFeeder.Blur`（DIP）控制。
- **清晰度**：抓屏比例按模式分档：只折射 0.55（清晰透明）/ 只模糊 0.30 / 两者都开 0.42。
- **染色**：不再用 glass=on 的那档 0x59 白（“只是变白”），统一走轻染色。
