# 开发与维护笔记（独立版）

> 这份文件是给「未来的自己 / 换一个会话的 AI」看的：接手时先读这里，能省掉大量上下文。
> 最后更新：2026-12-06（对应 v0.1.1-beta 之后）

## 1. 目录结构

| 路径 | 说明 |
|---|---|
| `dsh-ai-widget-hub/` | DSH 插件版（AI娘集中营 hub），**独立版的构建输入** |
| `dsh-ai-widget-hub/assets/desktop-pet.ps1` | 桌宠主脚本（CRLF + UTF-8 **BOM**，约 4500 行，独立版由它派生） |
| `dsh-ai-widget-hub/assets/fps-monitor.ps1` | PresentMon 帧率采集（ASCII） |
| `dsh-ai-widget-hub/assets/esports/` | 九张电竞立绘（已抠白底，RGBA） |
| `dsh-ai-widget-hub/assets/menu-deco/` | 从设计稿抠的菜单四角装饰（当前未使用，代码里调用已注释） |
| `ai-widget-standalone/` | 独立版构建目录 |
| `ai-widget-standalone/build.mjs` | **补丁链**：把 hub 的 desktop-pet.ps1 打补丁成独立版 `desktop-pet.ps1` |
| `ai-widget-standalone/AIGirlsHub.ps1` | 独立版的「设置 / 管理」窗口 |
| `ai-widget-standalone/templates/perf-window.ps1` | 性能监控窗口（整段注入独立版） |
| `ai-widget-standalone/templates/perf-record.ps1frag` | **已废弃**：build.mjs 不注入它，录制/报告代码在 perf-window.ps1 里（改 frag 不生效） |
| `ai-widget-standalone/installer/` | 单文件安装程序（build-exe.ps1） |
| `docs/standalone/` | README 用的截图 |
| `dist/AI娘集中营/` | 打包产物（不入库） |
| 各 `dsh-*-widget/` | 早期独立挂件包，**不参与独立版构建** |

## 2. 构建与发布

```bash
cd ai-widget-standalone
node build.mjs                 # hub 脚本 → 独立版 desktop-pet.ps1（补丁链，锚点缺失会直接报错）
powershell -File ..\tools\check-ps1.ps1   # 解析检查（含 BOM 规则；缺 BOM 直接判失败）
powershell -File pack.ps1      # 打成 dist/AI娘集中营（含 assets/esports、menu-deco、lhm、presentmon）
powershell -File installer/build-exe.ps1   # 生成单文件安装程序 + 复制到桌面
robocopy ..\dist\AI娘集中营 D:\AI娘集中营 /E   # 本机部署
```

**内存测量**（改任何与图片/窗口相关的东西前先跑一遍基线）：

```bash
powershell -File tools\measure-mem.ps1                 # 完整启动（托盘 + 桌宠）
powershell -File tools\measure-mem.ps1 -Mode pet       # 只测桌宠进程
powershell -File tools\measure-mem.ps1 -Settle 10 -Sample 30
```

**发布新版本**：

```bash
git tag -a vX.Y.Z-beta -m "说明"
git push origin main
git push origin vX.Y.Z-beta
# 再用 python + GitHub API 建 Release 并上传 exe（见 §7）
```

## 3. 关键实现位置

| 想改什么 | 去哪 |
|---|---|
| 桌宠菜单（内容/顺序） | hub `desktop-pet.ps1` → `Open-Menu` |
| 菜单电竞主题 | `Apply-Menu-Theme` / `Style-Menu-Buttons` / `New-Menu-EsportsBrush` / `Style-Menu-Neon` |
| 音效/碎碎念/记账窗口的电竞皮肤 | `Style-Esports-Window`（在 hub 里，`New-Menu-EsportsBrush` 上方） |
| 性能监控窗口（三态/卡片/采样） | `templates/perf-window.ps1`（`Perf-Tick` 是每秒主循环） |
| 报告（HTML + CSV + 曲线 + hover） | `templates/perf-window.ps1` 的 `Perf-Write-Report`（frag 已废弃） |
| 设置窗口（背景/玻璃/卡片） | `AIGirlsHub.ps1`：`Build-SettingsWindow` / `Use-Glass` / `Refresh-GlassPanels` / `Update-UiBackground` |
| 亚克力 / vibrancy | `AIGirlsHub.ps1` 的 `[AiGirlsAcrylic]`、`[AiGirlsDwm]` 类 + `SourceInitialized` 分支 |

> 改报告/录制请直接改 `templates/perf-window.ps1`；`perf-record.ps1frag` 是历史遗留，不参与构建。

## 4. 数据源与坑

| 指标 | 来源 | 坑 |
|---|---|---|
| 帧率 / 1% Low | `presentmon/PresentMon.exe`（2.6.0） | 监视器被强杀会留下 `PresentMon` ETW 会话，之后采集全空 → 调用必须带 `--stop_existing_session`；OpenGL（如我的世界）能读 |
| CPU/GPU 占用·温度·频率·功耗 | LibreHardwareMonitor | Win11 把 winring0 驱动列入黑名单，很多笔记本**读不到 CPU 温度/功耗** |
| GPU 占用兜底 | `Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine`（CIM，优先）→ `Get-Counter '\GPU Engine(*)\Utilization Percentage'` | 取所有引擎最大值 = 任务管理器口径 |
| CPU 温度兜底 | `Win32_PerfFormattedData_Counters_ThermalZoneInformation` → `\Thermal Zone Information(*)\Temperature` | 很多机器根本没有这个计数器 |
| 硬盘读写 | PDH `LogicalDisk` 计数器（后台 runspace 建好，主线程只 NextValue） | 实例名 `C:` 这种 |
| 显示器分辨率 | `Win32_DesktopMonitor` → `Screen.AllScreens` 兜底 | 笔记本核显混合输出时 WMI 常为空 |

## 5. 平台差异

- **Win11 22H2+**：`DWMWA_SYSTEMBACKDROP_TYPE`（38）= 3/4/2 依次尝试，成功即「整窗实时磨砂」（vibrancy）。**必须非分层窗口**（`AllowsTransparency=false`）
- **Win10**：没有该 API，`SetWindowCompositionAttribute` 只会得到一层纯色 → 透明背景走分层窗口（真透明、不模糊）
- **判断系统版本必须读注册表** `HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\CurrentBuildNumber`；`[Environment]::OSVersion` 在 Win11 上会返回 19045

## 6. 调试钩子

| 环境变量 | 作用 |
|---|---|
| `AIHUB_DEBUG_OPEN=menu` / `sound` | 启动 2 秒后自动打开菜单 / 音效窗口（截图验收用） |
| `AIHUB_PERF_AUTO=1` | 自动打开性能监控窗 |
| `AIHUB_PERF_MODES=max,mini` + `AIHUB_PERF_MODES_MS` | 自动循环切换三态（测卡顿） |
| `AIHUB_PERF_RECORD_SECONDS` | 缩短录制上限（测报告用） |

日志：

- `%TEMP%\aihub-perf.log` — 性能窗口（含 `lhm diag:` 传感器清单、`mode: applied` 耗时）
- `%TEMP%\menu-err.log` — 菜单/音效/碎碎念窗口的异常（顶层 catch 记录）
- `%LOCALAPPDATA%\AI娘集中营\app.log` — 设置端（含 `os: build=` / `vibrancy:`）

## 7. GitHub 发布脚本

Release 用 Python 直接打 API（机器上没有 `gh`），token 从 `~/.git-credentials` 读：

```python
# 建 release：POST /repos/LuRenqa/LuRenqa/releases  {tag_name, name, body, prerelease:true}
# 传附件：POST https://uploads.github.com/repos/<repo>/releases/<id>/assets?name=<名>
```

- **附件名要用 ASCII**（用中文名会被 GitHub 吃掉，变成 `AI.-Setup...`）
- 本机仓库已 `git config credential.helper store`，token 在 `C:\Users\Administrator\.git-credentials`（明文，用完全局可 Revoke）

## 8. 编码与脚本陷阱（踩过很多次）

1. PowerShell 5.1 读 **无 BOM 的 UTF-8** 会把中文当乱码 → 所有含中文的 `.ps1` 必须带 BOM；用工具改完记得补 `EF BB BF`
2. hub 的 `desktop-pet.ps1` 是 **CRLF**；`build.mjs` 的锚点按 CRLF 写，改来源时别转成 LF
3. WPF 元素**不能有两个父容器**：`$border.Child = $contentGrid` 之后再来一句 `= $stack` 会抛
   `Specified element is already the logical child of another element`，整个函数被 catch 吞掉 → 窗口打不开
4. 桌宠有**单实例互斥**：测试前先杀掉 `AIGirlsHub.ps1` 和所有 `desktop-pet.ps1` 进程，否则新实例静默退出（表现为“菜单/窗口打不开”）
5. 用 `Get-CimInstance ... -like '*desktop-pet.ps1*'` 杀进程时，**自己的命令行也含这个字符串**会被一起杀掉 → 用 `'desktop-' + 'pet.ps1'` 拼接，或排除 `$PID`
6. **DPI 175% 的坑**：WPF 的 `Left/Top` 是 DIP，`GetWindowRect`/截图是物理像素，差 1.75 倍。用 DIP 坐标去裁图会裁到别处（这轮就因此误判"桌宠不显示"，其实它一直好着，在屏幕右侧）。
7. 从命令行"起进程测界面"必须**分离启动**（`explorer.exe 启动.bat` 或 `wscript`）；直接 `Start-Process` 的子进程会随命令行任务结束被回收，截到的图是"进程已死"的假象。

## 9. 已知问题 / 待办

- [ ] 笔记本（如天选2 / i5-11400H）CPU 温度仍可能显示「—」：LHM 驱动被拦 + 热区计数器缺失，无合法来源
- [ ] Win10 无系统级亚克力，「透明」= 纯透明不模糊
- [ ] 菜单逐模块「实时模糊」未实现：Win32 没有 backdrop-filter，只能用「整窗模糊图按卡片裁剪」模拟（做过，未调通，已回退）
- [ ] `menu-deco/` 四角装饰已抠好但未启用（调用处已注释），要恢复就把 `Add-MenuDeco` 的调用放开
- [ ] 录制上限硬编码 1 小时
- [ ] **内存还差最后一大截**：单进程约 150MB 是 PowerShell 5.1 + WPF 的硬成本（实测：空窗口就要 154MB，第二个窗口几乎不要钱）。现在是「设置端 + 桌宠」两个进程 = 两份框架成本。要进 250MB 只能把托盘/看护并进桌宠进程，让设置窗变成按需子进程（见 §10）。

## 10. 内存与启动策略（v0.1.2 之后）
`PowerShell 5.1 + WPF` 的实测成本（同机同口径，`tools/measure-mem.ps1`）：

| 状态 | 工作集 |
|---|---|
| 空 powershell 进程 | ~60 MB |
| + 加载 WPF 程序集 | ~65 MB |
| + 一个小 WPF 窗口 | **~155 MB**（窗口本身吃 90MB，且同一进程里**第二个窗口几乎免费**）|
| 解析 4500 行脚本 | ~+16 MB |

所以「进程数」才是内存的第一变量，图片解码是第二变量（一张 1024×1536 RGBA = 6MB，九张立绘 = 54MB）。

**启动策略**（v0.1.2 起）：

- 设置端**默认只驻留托盘**，不再每次启动弹设置窗；需要时点托盘打开。
- 设置窗关闭 = **真关闭并断开所有全局引用 + GC**（旧做法是 `Hide()`，可视化树一直挂着）。注意：Windows 不一定会把工作集还给系统，所以这一条主要是「不再累积」而不是「立省」。
- 设置里的 `openOnStart`（启动打开设置）可切回老行为；老配置默认 `false`。
- **启动可见反馈**（托盘常驻最容易被误会成"没打开"，所以补了两层）：
  - **升级/首次启动**弹一次设置窗（`$script:BuildTag` 与 `settings.json` 的 `lastRunVersion` 不一致就触发，见 §10 末）；
  - **每次启动**桌宠会亮一次信息卡（8 秒，显示名字/余额/峰谷）——这层不依赖系统通知，最可靠；
  - 托盘气泡 `ShowBalloonTip` 也在发，但 Win10 的通知策略可能直接吞掉，别指望它。
- 实测：完整启动从 **508 MB → 385 MB**（−24%），设置窗打开时约 510 MB（与旧版持平）。
- 验收钩子：`AIHUB_DEBUG_OPEN=settings` → 托盘模式启动 2 秒后按需打开设置窗（测懒加载重建）。

**顺手修的真 bug**：API Key 输入框显示的是掩码（`sk-••••f216`），点「保存并测试」会把**掩码本身**写进 `settings.json`，之后余额永远 401。现在：保存时遇到 `•` 就忽略；读配置时丢弃含 `•` 的旧值（用户需重填一次）。

## 11. 性能监控窗卡顿（v0.1.2 修复）

现象：切最大化/小窗、关窗都卡，运行一段时间后更明显。

**根因**：`Perf-Tick`（每秒一次）在 **UI 线程**上做重活，单次实测：

| 重活 | 单次耗时 |
|---|---|
| LHM `$hw.Update()`（54 个负载传感器） | 100–160 ms |
| 兜底 CIM `GPUEngine` / 热区查询 | **2–4 s** |
| `NetworkInterface.GetAllNetworkInterfaces()`（有 VPN/虚拟网卡时） | 2–4 s |
| PDH `PerformanceCounter.NextValue()`（计数器在后台 runspace 创建、却在 UI 线程调用） | **2–3 s** |

tick 卡住时整个窗口无响应，所以“切换/关闭”感觉卡——其实切换本身只要 2–15 ms。

**修法**（`templates/perf-window.ps1`）：

- 传感器采样搬到**两个后台 runspace**：`Start-PerfSensorSampler`（LHM）、`Start-PerfFallbackSampler`（CIM 兜底 + 网卡累计字节 + 磁盘 PDH），结果写进 `$script:PerfSensor`（Synchronized hashtable），UI 只读快照。
- **LHM 归后台独占**：UI 侧不再调用 `Update-LhmTemps`，避免两线程抢驱动（抢了反而 3.7 s）。
- 磁盘计数器在**创建它的线程**里 `NextValue()`，跨线程会卡。
- tick 加重入保护（`$u.busy`）+ 慢 tick 日志（>120 ms 写 `%TEMP%\aihub-perf.log`）。
- 关窗前先 `timer.Stop()` 并置 `$script:PerfSensor.stop`，不再和 tick 撞车。

**验收**：`AIHUB_PERF_AUTO=1` + `AIHUB_PERF_MODES=max,mini,normal,max,close` + `AIHUB_PERF_MODES_MS=1500`；日志里 `tick slow` 应消失（修复前稳定 2–4 s），`mode: redraw/rendered` 保持个位数~十几 ms。

## 12. 安全 / 告警 / 数据导出（v0.1.2 之后）

**API Key 加密（DPAPI）**

- `settings.json` 不再有明文 key：只存 `apiKeyEnc`（`ProtectedData` + `CurrentUser`，Base64）。
- 旧版明文 `apiKey` 在加载时读取并**自动迁移**，下一次保存就只剩密文；含 `•` 的掩码值直接丢弃。
- 换用户 / 换机器后密文解不开 → 记日志「需要重新填写」，不会崩。
- 日志里从不输出 key 本体（只有掩码提示）。

**温度 / 内存告警**

- 阈值来源：**设置窗口 → 「温度提示」**（CPU/GPU 各一个下拉，65~95°C，存 settings.json 的 `alertCpu/alertGpu`），
  由设置端写进 pet-config 的每只 `alert = @{ cpu; gpu }`；性能监控从 `.st.Cfg.alert` 读。
- 开关来源：**碎碎念设置 → 「性能提醒」** 里的「✅ 温度提醒」，存 pet prefs 的 `alertOn`（默认开）。
- 台词模板在 `:AlertTemplates`（`{t}`=温度、`{v}`=百分比），碎碎念设置里原样预览，发送时替换成实时值。
- 节流：同类告警 5 分钟冷却 + **全局 60 秒间隔**（避免 CPU/GPU 同一秒连冒两条）；环境变量 `AIHUB_ALERT_CPU/GPU/MEM/COOLDOWN` 可临时覆盖。
- 触发时调用桌宠的 `Show-PetAlert`，信息框只显示「名字 + 一句话」，10 秒后收起；同类告警默认 5 分钟冷却。
- 前提：**性能监控窗开着**才判定（不常驻采样，避免又一份后台开销）。
- 验收：`AIHUB_ALERT_TEST=1` 强制触发一条（30 秒冷却），配合 `AIHUB_PERF_AUTO=1` 截图；`AIHUB_DEBUG_OPEN=mutter` 直接打开碎碎念设置。
- 已知限制：性能窗**最大化**时会盖住桌宠，气泡看不见（桌宠是 Topmost，但被铺满屏幕的监控窗挡住）。要看得见就切回小窗/标准模式。

**风扇 / 热点 / CSV**

- 后台采样额外读 LHM 的 `Fan` 传感器与名字含 `Hot/热点` 的温度；桌宠的 CPU/GPU 明细行会追加「风扇 xxx RPM」「热点 xx°C」。
- **本机实测**：热点能读到（GPU 47°C），风扇读不到——这两块 AMD 卡 LHM 不暴露风扇，属硬件/驱动支持问题，不是代码问题。
- 录制结束除了 HTML，会写一份同名 `.csv`（逐秒 17 列：CPU/GPU 占用·温度·功耗·频率、内存、网速、功耗、FPS、1% Low、磁盘读写）。

**第三方组件**

- `assets/lhm/NOTICE.md`：LibreHardwareMonitor **0.9.4.0**，MPL-2.0。
- `assets/presentmon/NOTICE.md`：PresentMon **2.6.0**，MIT（exe 本身没嵌版本号）。
- 两个文件都会被 `pack.ps1` 原样带进 `dist`，安装包里也能看到。

## 13. 「⚡ 优化」按钮（性能监控标题栏）

**做了什么**（只做真的有效、可解释的部分）：

1. `GC.Collect` 回收托管内存，再对 `desktop-pet.ps1` / `AIGirlsHub.ps1` 这两个进程调 `EmptyWorkingSet`（psapi），把闲置页还给系统；
2. 按钮上直接回显「✓ 释放 NNN MB」，6 秒后恢复；同时桌宠冒气泡、写 `optimize:` 日志；
3. 若当前进程是管理员，额外 `NtSetSystemInformation(80, 4)` 清系统待命缓存（否则只提示“管理员模式可额外清理”，**不会弹 UAC**）。

**实测**：pet 进程 255.7 → 24.0 MB（释放 231.7 MB），耗时约 600 ms。

**必须知道的代价**（也写进了按钮 tooltip）：工作集被收走不等于内存真正变少——应用下次操作会缺页重新读盘，**切换/打开会略慢一点**；这是这类“一键加速”通病，所以做成手动按钮而不是自动定时。

**做不到的**（别对外承诺）：我们无法降低其它程序的 CPU/GPU 占用；只能收自己这两个 PowerShell 进程的闲置内存。性能监控里显示的其它软件占用只能看，不能动。

**验收钩子**：`AIHUB_OPT_TEST=1`（配合 `AIHUB_PERF_AUTO=1`）→ 窗口打开 5 秒后自动点一次「优化」，日志里看 `optimize:` 行。
