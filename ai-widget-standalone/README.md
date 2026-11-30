# AI娘集中营 · 独立版（不依赖 DSH）

把 **AI娘集中营** 从「DSH 插件」抽出来做成一个**独立应用**：不需要安装 DeepSeek Harness，双击就能在 Windows 桌面上养 9 只 AI娘。

> 与 DSH 版（[`../dsh-ai-widget-hub/`](../dsh-ai-widget-hub/README.md)）同源：桌宠脚本 `desktop-pet.ps1`
> 由 DSH 版的 `assets/desktop-pet.ps1` **自动生成**（见 `build.mjs`），只去掉依赖 DSH 的部分。

## 它是什么

一个原生 Windows 桌面程序（WPF + PowerShell 5.1，免安装、无第三方依赖）：

- **9 只 AI娘桌宠**：Gemini / Kimi / GLM / 千问 / Grok / DeepSeek / Claude / GPT / MIMO
- 每只可单独开关（设置窗口里的卡片），支持**双形态**（2 秒内连点三下切换，形态2 默认大 3 档）
- **常驻信息框**：名字 / 余额 / 峰谷时段倒计时（余额来自 DeepSeek 官方接口，需填 API Key）
- **桌面菜单**：大小、文本框大小、形态、电竞模式、粒子特效、音效设置、碎碎念设置、
  「语音（即将推出）」「表情包（即将推出）」、性能监控
- **性能监控**：CPU / GPU 型号与温度、占用、电压、功耗，内存，网速，每台显示器分辨率与帧率曲线
  （内置 LibreHardwareMonitor 与 PresentMon，首次打开可能弹一次 UAC）
- **碎碎念**：桌宠会按台词库自言自语（台词文件 `mutter-lines.txt`，可自己改）
- 托盘图标：打开设置 / 全部开启 / 全部关闭 / 重新居中 / 退出

## 与 DSH 版的区别（去掉了什么）

| 项 | DSH 版 | 独立版 |
| --- | --- | --- |
| 运行方式 | 作为 DSH 插件，随 DSH 启动 | 双击 `启动.bat`，托盘常驻 |
| 左侧栏「AI娘集中营」页面 | 有（Web UI） | **没有** → 换成 WPF 设置窗口（右键托盘或设置窗口） |
| 今日消耗 / 本次消耗 | 有（来自 DSH 会话记账） | **已删除**（拿不到 DSH 会话数据） |
| 菜单「记账（余额 / 今日消耗）」 | 有 | **已删除** |
| 菜单「切换专属背景」 | 有（DSH 页面背景） | **已删除**（独立版没有宿主页面） |
| 余额 / 峰谷 | 走 DSH 凭据或 API Key | **自己填 DeepSeek API Key**，直连官方接口 |
| 碎碎念 / 语音占位 / 表情包占位 | 有 | **保留** |
| 性能监控 | 有 | **保留** |

## 运行要求

- Windows 10 / 11
- PowerShell 5.1（系统自带）
- 首次打开性能监控时允许一次 UAC（加载 LibreHardwareMonitor 需要管理员权限）

## 安装（推荐：单文件 EXE）

直接双击 **`AI娘集中营-安装程序.exe`**（约 25 MB，自带全部程序与美术资源）：

- 自动解压到临时目录并弹出安装界面，安装完成/取消后临时文件自动清理
- 安装界面可选择 **语言（简体中文 / 繁體中文 / English）**、**安装位置**、**桌面/开始菜单快捷方式**
- 首次运行 Windows 可能弹 SmartScreen 提示（安装包未做代码签名），点「更多信息 → 仍要运行」即可
- 静默安装同样可用：`AI娘集中营-安装程序.exe -Silent -InstallDir "D:\Apps\AI娘集中营" -Lang en`

图标：安装包与桌面快捷方式都用 （由  从角色立绘生成多尺寸 ICO）；换图标后重新跑  与  即可。

构建这个单文件 EXE（不需要 Inno/NSIS，用系统自带 csc）：

```powershell
powershell -ExecutionPolicy Bypass -File pack.ps1                 # 先产出便携目录 dist\AI娘集中营
powershell -ExecutionPolicy Bypass -File installer\build-exe.ps1 # 再编译单文件安装程序（并复制到桌面）
```

## 安装（备用：安装包目录）

## 安装（推荐：安装包）

双击 `dist/AI娘集中营-安装包/安装.bat`（由 `pack.ps1` 生成），安装界面可以：

1. **选择语言**：简体中文 / 繁體中文 / English（安装界面、主程序、托盘、桌宠信息框与菜单都会跟随）
2. **选择安装位置**：默认 `%LOCALAPPDATA%\Programs\AI娘集中营`，点「浏览…」可改到任意目录
3. **创建快捷方式**：桌面快捷方式、开始菜单快捷方式（含「卸载」），默认都勾选
4. 可选「安装完成后立即启动」

静默安装（给脚本/批量用）：

```powershell
powershell -ExecutionPolicy Bypass -File 安装.ps1 -Silent -InstallDir "D:\Apps\AI娘集中营" -Lang zh-TW
```

参数：`-Lang zh-CN|zh-TW|en`、`-NoDesktopShortcut`、`-NoStartMenu`、`-NoLaunch`。

卸载：开始菜单 →「卸载 AI娘集中营」，或直接运行安装目录里的 `卸载.ps1`
（会结束程序与桌宠进程、删除快捷方式与安装目录；询问是否保留 `%LOCALAPPDATA%\AI娘集中营` 里的设置与日志）。

## 界面与观感

- **背景直接显示**：所选壁纸原图铺满设置窗口（不模糊）。可选 9 位 AI娘各自壁纸，或「大合照（普通风格）」
- **液态玻璃**：头部信息块、9 张 AI娘卡片、底部按钮条都是半透明磨砂面板——面板底用**当前背景的模糊版**来做，
  背景清晰可见、面板像真玻璃一样透出后面的画面（不是白色实心）
- **圆角药丸按钮**：保存并测试 / 刷新余额 / 全部开启 / 全部关闭 / 设为背景 / 桌宠重新居中 / 退出程序，
  以及卡片上的 开/关 开关，全部圆角（悬停变亮、按下变暗）
- **AI娘专属背景**：卡片上的「设为背景」一点即换（顶部「界面背景」下拉同步），也可以直接在下拉里选
- **桌宠文本框固定白底**：桌宠信息卡片不铺图，余额/峰谷始终清晰
- **性能监控帧率**：平滑折线 + 面积填充，每秒重画（火花字符已彻底移除）

壁纸素材：`wallpapers/<id>.jpg`（原图，设置窗口用）、`ui/`（模糊版，玻璃面板用）、`card/`（磨砂版，备选）。
由 `tools/make-wallpapers.py` 从 `dsh-ai-widget-hub/assets/wallpapers` 生成；大合照 `group.jpg` 为独立素材。

调试：设置环境变量 `AIHUB_PERF_AUTO=1` 启动后会自动打开性能监控窗口（自测用）。

## 语言

支持 **简体中文 / 繁體中文 / English**，出现在：

| 位置 | 是否跟随语言 |
| --- | --- |
| 安装程序界面 | ✅ |
| 主程序（设置窗口、托盘菜单、余额/峰谷文字、错误提示） | ✅ |
| 桌宠信息框（余额 / 峰谷 / 剩余时间） | ✅ |
| 桌宠菜单（大小 / 文本框 / 形态 / 电竞 / 粒子 / 音效 / 碎碎念 / 语音占位 / 表情包占位 / 性能监控 / 关闭菜单） | ✅ |
| 性能监控窗口（标题、刷新/关闭按钮） | ✅ |
| 深层面板（音效片段编辑、碎碎念台词编辑、角色导入、性能监控卡片内部标签） | ❌ 目前仍是中文 |

语言存在 `%LOCALAPPDATA%\AI娘集中营\settings.json` 的 `lang` 字段；在设置窗口里切换后
桌宠会重启一次以套用新文案。

## 快速开始

1. 双击 **`启动.bat`**（或 `调试启动.bat` 看控制台输出 / 自检）
2. 弹出的设置窗口里：
   - 粘贴 **DeepSeek API Key**（`sk-…`，开放平台 → API keys），点「保存并测试」
   - 在 9 张卡片上开关想要的 AI娘（默认只开 MIMO娘）
   - 「全部开启 / 全部关闭 / 刷新余额 / 桌宠重新居中」按需使用
3. 关掉设置窗口不会退出程序，程序在**托盘**里（双击托盘图标可再打开设置）

余额与峰谷每 60 秒自动刷新一次；没填 Key 时信息框显示「余额 —」。

## 数据与文件

| 位置 | 内容 |
| --- | --- |
| `%LOCALAPPDATA%\AI娘集中营\settings.json` | API Key、9 只开关（明文保存，仅本机） |
| `%LOCALAPPDATA%\AI娘集中营\pet-config.json` | 程序写给桌宠的配置（自动生成，别手改） |
| `%LOCALAPPDATA%\AI娘集中营\pet-pos.json`（+ `.prefs.json`） | 桌宠位置与每个人偏好（大小/形态/音效…） |
| `%LOCALAPPDATA%\AI娘集中营\app.log` | 运行日志（双击没反应时先看它） |
| `%LOCALAPPDATA%\DSH-AI-Widget-Hub\lhm` | 自动复制过去的 LibreHardwareMonitor |

## 打包给别的机器用

```powershell
powershell -ExecutionPolicy Bypass -File .\pack.ps1
```

生成 `../dist/AI娘集中营/`（自包含：脚本 + 9 只立绘/状态图 + 电竞立绘 + LHM + PresentMon，约 30–40 MB）。
把整个目录拷到目标机器，双击里面的 `启动.bat` 即可，**不需要仓库、不需要 DSH、不需要联网安装依赖**。

## 开发：改桌宠脚本

桌宠脚本是**生成物**，不要手改：

- 源文件：`../dsh-ai-widget-hub/assets/desktop-pet.ps1`（DSH 版）
- 生成：`node build.mjs`（补丁点见脚本内注释）
- 校验：`node build.mjs --check`（CI/提交前用）

补丁点覆盖：删「本次消耗 / 今日消耗」两行、删「记账」「切换专属背景」菜单项与记账窗口、
删 DSH 的 authUrl 会话预取、资源根回退（仓库里开发时借用 `../dsh-ai-widget-hub/assets`）、
单实例互斥量改名（独立版与 DSH 版桌宠可以同时运行）。

### 性能监控窗：改 `templates/perf-window.ps1`

性能监控窗（`function Load-HardwareInfo` → `Update-PerfCards` 一整段）**不在 build.mjs 的补丁链里**：

- 唯一真源：`templates/perf-window.ps1`
- `build.mjs` 只做一件事：把 DSH 版那一段整段切掉、把模板注入回去
- 所以改监控窗的布局/曲线/三态（normal / mini / max），只动这一个文件，不用碰补丁锚点

三态由 `Perf-Set-Mode` 统一管理（按钮是 toggle）：小窗 430×264 只留帧率+曲线+一行
CPU/GPU/内存参数；最大化按工作区铺开，CPU/GPU 卡片左边占用曲线、右边温度曲线。
`Perf-Tick` 每秒采样一次，隐藏的曲线直接跳过重画；WMI 与 LHM 初始化都在后台 runspace，
窗口 200ms 内出来，数据随后补上。

验收钩子（都靠环境变量，正常启动不生效）：

| 变量 | 作用 |
|---|---|
| `AIHUB_PERF_AUTO=1` | 启动 3 秒后自动打开性能监控窗 |
| `AIHUB_PERF_MODES=max,mini,normal` | 按顺序自动切模式（`close`/`open` 可测关闭重开） |
| `AIHUB_PERF_MODES_MS=4000` | 上面每步的间隔（默认 2500ms） |
| `AIHUB_PERF_DEBUG_COLORS=1` | 记录几何尺寸到 `%TEMP%\aihub-perf.log` |

日志：`%TEMP%\aihub-perf.log`（开机 → 显示耗时、模式切换、LHM 就绪、fps 提权路径）。

## 已知限制

- 只支持 Windows（WPF + PowerShell）
- 余额只支持 DeepSeek 官方接口（填 Key）；不接其它厂商
- 今日消耗 / 每轮消耗需要 DSH 会话数据，独立版没有，故已删除
- 性能监控里 OpenGL 程序（如 Minecraft Java）读不到真实 FPS；AMD 平台温度传感器可能不全
- API Key 明文保存在本机 `%LOCALAPPDATA%`（与大多数本地工具一致）

## 许可与致谢

代码 MIT（与仓库根 [LICENSE](../LICENSE) 一致）；角色美术来自本仓库各挂件，
沿用 **CC BY-NC-SA 4.0（不可商用）**，来源见 [PROVENANCE.md](../PROVENANCE.md)。
上游参考：[MeteorNOX/DeepSeek-Balance-Whale-Widget](https://github.com/MeteorNOX/DeepSeek-Balance-Whale-Widget)、
[aklnaaw/dsh-xiaoke-widget](https://github.com/aklnaaw/dsh-xiaoke-widget)。
