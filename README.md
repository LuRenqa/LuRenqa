# DSH Gemini娘挂件（dsh-neko-widget）

DeepSeek Harness（DSH）Web 界面右下角的一只常驻桌宠：**Gemini娘**。
点她会冒出气泡，显示账户余额、今日已用、峰谷时段与每轮对话消耗；气泡内容、字体、颜色、音效、角色图都能自己改。

本项目是二次创作，基于 [MeteorNOX/DeepSeek-Balance-Whale-Widget](https://github.com/MeteorNOX/DeepSeek-Balance-Whale-Widget)（MIT）的小鲸鱼余额挂件，
并沿用 [aklnaaw/dsh-xiaoke-widget](https://github.com/aklnaaw/dsh-xiaoke-widget) 的隔离改造底座（路由 / 存储 / DOM 全部独立），把角色换成了 **Gemini娘**。

![Gemini娘](assets/neko1.png)

## 独立版（桌面 App，不需要 DSH）

> **「AI娘集中营 · 独立版」可以直接装在 Windows 上用，不依赖 DeepSeek Harness。**
> 九只 AI 娘桌宠 + 性能监控 + 可交互性能报告，全部打包成一个安装程序。

### 演示视频（120 秒 · 2K）

[![演示视频](docs/standalone/demo-poster.jpg)](https://github.com/LuRenqa/LuRenqa/releases/download/v0.1.2-beta/AI-Niang-Demo-v0.1.2-beta.mp4)

> 点击封面播放（2560×1440 · 120 秒，全程 16:9）：开屏动画 → 安装（1.25×）→ 桌宠与壁纸 → 切换语言 / 碎碎念 / 音效（快速特写）→ 设置与电竞模式 → 性能监控 → 我的世界实机 → 性能报告（完整流程 1.25×）→ 结尾动画。素材均来自实机录屏。

### 下载

| 版本 | 说明 | 下载 |
|---|---|---|
| **v0.1.2-beta** | 当前测试版（Win11 / Win10 均可）· 性能监控与隐私修复 | [**AI-Niang-Ji-Zhong-Ying-Setup-v0.1.2-beta.exe**](https://github.com/LuRenqa/LuRenqa/releases/download/v0.1.2-beta/AI-Niang-Ji-Zhong-Ying-Setup-v0.1.2-beta.exe) · [Release 说明](https://github.com/LuRenqa/LuRenqa/releases/tag/v0.1.2-beta) |
| v0.1.1-beta | 上一版 | [下载](https://github.com/LuRenqa/LuRenqa/releases/download/v0.1.1-beta/AI-Niang-Ji-Zhong-Ying-Setup-v0.1.1-beta.exe) |
| v0.1.0-beta | 首个测试版 | [下载](https://github.com/LuRenqa/LuRenqa/releases/download/v0.1.0-beta/AI-Niang-Ji-Zhong-Ying-Setup-v0.1.0-beta.exe) |

全部版本见 [Releases](https://github.com/LuRenqa/LuRenqa/releases)。

### v0.1.2-beta 更新内容

- **性能监控不再卡顿**：传感器/网卡/磁盘采样移到后台线程，切最大化/小窗、关窗不再卡住（修复前每秒 tick 会卡 2~4 秒）
- **温度提示**：设置里可选 CPU/GPU 提醒温度（65~95°C），超过时桌宠冒一句；开关与台词在「碎碎念设置 → 性能提醒」
- **隐私**：API Key 改用 Windows DPAPI 加密保存，`settings.json` 里不再有明文；旧版明文会自动迁移
- **内存**：设置窗默认只驻留托盘、关掉即释放，常驻内存 508 MB → 385 MB（-24%）
- **监控数据**：新增 GPU 热点温度；录制结束除 HTML 报告外，额外导出逐秒 CSV
- **启动反馈**：升级后第一次启动弹一次设置窗；每次启动桌宠会亮一次信息卡
- **合规**：补充 LibreHardwareMonitor / PresentMon 的版本与许可说明

> 想改这个项目？先看 [开发与维护笔记](docs/DEV-NOTES.md)：构建/发布流程、数据源、编码坑、已知问题都在里面。

### 安装

1. 下载上面的 `.exe`（约 44 MB），双击运行；
2. 按提示选择安装位置（默认装到 `D:\AI娘集中营`，没有 D 盘会落到用户目录）；
3. 启动后程序常驻**托盘**，右键托盘图标可以打开设置、开关桌宠、退出；
4. 首次运行会生成配置：`%LOCALAPPDATA%\AI娘集中营\pet-config.json`（设置、余额、桌宠位置都在里面）。

> Windows 10 / 11 均可运行。**不需要**安装 .NET SDK、Node 或 DSH。

### 功能

- **九只桌宠**：DeepSeek / Gemini / GLM / Grok / Claude / GPT / Kimi / 千问 / MIMO，各自独立开关，支持双形态切换
- **余额与峰谷**：气泡显示余额、今日消耗、峰谷时段（填 DeepSeek API Key 后自动获取）
- **电竞模式**：九张专属电竞立绘 + 深色霓虹菜单（每只娘跟随自己的主色）
- **性能监控**（独立窗口）：标准 / 最大化 / 小窗三态
  - 帧率与 **1% Low**（PresentMon 采集，支持 DX11/DX12/Vulkan/OpenGL，例如我的世界）
  - CPU / GPU：占用、温度、频率、功耗（LibreHardwareMonitor + 系统计数器兜底）
  - 内存、网络上下行、**指定硬盘的读写速度**、显示器信息
- **性能报告**：点「开始记录」自动采样，结束后生成**自包含 HTML**（十几条曲线、鼠标悬停看逐秒数据、CPU/GPU 功耗、磁盘读写、1% Low），可分享
- **液态玻璃界面**：设置窗口 Win11 走 DWM 亚克力（真·实时磨砂），Win10 用分层透明 + 模块磨砂
- **笔记本适配**：按屏幕尺寸开窗、显示器分辨率兜底、GPU 占用走系统 GPU 引擎计数器

### 截图

**桌宠 + 余额/峰谷气泡**

![桌宠](docs/standalone/pet.jpg)

**设置界面**（液态玻璃、启动方式、温度提示、九只角色开关）

![设置界面](docs/standalone/settings.jpg)

**性能监控**（最大化：占用曲线 + 温度 + 功耗 + 风扇/热点 + 帧率 / 1% Low）

![性能监控](docs/standalone/monitor.png)

**电竞菜单**（霓虹风格，跟随每只娘的主色）

![电竞菜单](docs/standalone/menu.png)

**九张电竞立绘**

![电竞立绘](docs/standalone/esports.jpg)

### 已知问题

- **Win10 没有系统级亚克力**：`DWMWA_SYSTEMBACKDROP_TYPE` 只在 Win11 22H2+ 存在，Win10 上「透明」是纯透明（不模糊）
- **部分笔记本 CPU 温度显示「—」**：新版 Windows 把 LibreHardwareMonitor 的内核驱动列入不兼容黑名单，读不到 CPU 温度/功耗时程序会用系统计数器兜底，仍读不到就显示「—」
- 性能监控的录制上限为 1 小时，到点自动结束并出报告

---

## AI娘集中营（本仓库插件，自包含）

本仓库还带一个**自包含**的管理插件 [`dsh-ai-widget-hub/`](dsh-ai-widget-hub/README.md)：
**它已经把下面全部 9 只余额桌宠的运行时内置在自己包里**（`widgets/<id>/`，含 MIMO娘；约 76 MiB），
9 只均支持**双形态**（菜单「角色形态」按钮切换）、**角色/气泡大小独立调节**、点击冷却、**显示到电脑桌面**（透明桌面宠物）、**防卡死重新居中**，
在 DSH 左侧栏增加**一个入口「AI娘集中营」**，打开后是一页卡片式的管理面板，
每张卡片一个开关，**即时开 / 关**；开启后 AI娘以**透明桌面挂件**显示（DSH 内不再显示本体）。

**只安装 `dsh-ai-widget-hub` 就够了**：仓库里的 8 个独立挂件包不再需要安装（MIMO娘只随 hub 提供）。
开关由 hub 自己用 Cordis child plugin **挂载 / 卸载**内置挂件（无需重启），状态存在
`$DSH_HOME/dsh-ai-widget-hub.json`；它与独立挂件包**不要同时安装**（同一批 `/dsh-*` 路由会重复注册）。

- 入口：左侧栏「AI娘集中营」（panel id `ai-widgets`）；当前版本 **v0.4.0**
- 界面：搜索、全部开启 / 全部关闭、刷新；卡片显示头像 / 版本 / 描述 / 启用状态
- 首次安装后桌面客户端需完整重启一次（页面注入表在启动时缓存）；之后开关都即时生效
- 技术细节、安全栅栏、安装与限制见 [`dsh-ai-widget-hub/README.md`](dsh-ai-widget-hub/README.md)

## 本仓库内容

| 位置 | 内容 | 主题 | 路由 | 说明 |
| --- | --- | --- | --- | --- |
| 根目录 | **Gemini娘**（`dsh-neko-widget`） | 紫色 | `/dsh-neko/` | 独立版（装 hub 就不需要） |
| [`dsh-kimi-widget/`](dsh-kimi-widget/README.md) | **Kimi娘**（`dsh-kimi-widget`） | 反光银灰 | `/dsh-kimi/` | 独立版（装 hub 就不需要） |
| [`dsh-glm-widget/`](dsh-glm-widget/README.md) | **GLM娘**（`dsh-glm-widget`） | 纯黑 | `/dsh-glm/` | 独立版（装 hub 就不需要） |
| [`dsh-qwen-widget/`](dsh-qwen-widget/README.md) | **千问娘**（`dsh-qwen-widget`） | 浅蓝 | `/dsh-qwen/` | 独立版（装 hub 就不需要） |
| [`dsh-grok-widget/`](dsh-grok-widget/README.md) | **Grok娘**（`dsh-grok-widget`） | 金色 | `/dsh-grok/` | 独立版（装 hub 就不需要） |
| [`dsh-whale-widget/`](dsh-whale-widget/README.md) | **DeepSeek娘**（`dsh-whale-widget`） | 蓝 | `/dsh-whale/` | 独立版（装 hub 就不需要） |
| [`dsh-xiaoke-widget/`](dsh-xiaoke-widget/README.md) | **Claude娘**（`dsh-xiaoke-widget`） | 珊瑚橙 | `/dsh-xiaoke/` | 独立版（装 hub 就不需要） |
| [`dsh-gpt-niang-widget/`](dsh-gpt-niang-widget/README.md) | **GPT娘**（`dsh-gpt-niang-widget`） | 青绿 | `/dsh-gptniang/` | 独立版（装 hub 就不需要） |
| [`dsh-ai-widget-hub/`](dsh-ai-widget-hub/README.md) | **AI娘挂件中心**（`dsh-ai-widget-hub`）—— 内置全部 9 只，统一开关 | 挂件管理面板 | 左侧栏「AI娘」 | **自包含：装它即可** |
| [`ai-widget-standalone/`](ai-widget-standalone/README.md) | **AI娘集中营 独立版**（不依赖 DSH，Windows 桌面应用；支持 简/繁/英 安装与界面） | 独立应用 | 桌面托盘 |

上表前 8 行是挂件本身，功能一致，路由 / 存储 / DOM 全部隔离，彼此可以**同时安装、同时显示**（每只的详细说明见各自目录）。
最后一行「AI娘挂件中心」不是挂件，而是**把 9 只挂件的运行时打包在一起**的管理插件：

- **推荐用法（省事）**：只装 `dsh-ai-widget-hub`，9 只全部自带，左侧栏「AI娘」里逐只开关；
  此时**不要**再装上面 8 个独立包（会重复注册 `/dsh-*` 路由）。
- **独立用法（只想要一两只）**：只装对应的独立挂件包，不使用 hub。

## 第三方挂件收录（标注原作者）

以下为**第三方作者的 MIT 作品**，原样收录在本仓库，版权归原作者；收录目的仅为个人备份与集中安装，**未作功能性修改**。若原作者不希望被收录，提出后可立即移除。

| 目录 | 挂件 | 原作者 | 原仓库 | 许可 |
| --- | --- | --- | --- | --- |
| [`dsh-whale-widget/`](dsh-whale-widget/ATTRIBUTION.md) | DeepSeek娘（小鲸鱼） | [MeteorNOX](https://github.com/MeteorNOX) | [DeepSeek-Balance-Whale-Widget](https://github.com/MeteorNOX/DeepSeek-Balance-Whale-Widget) | MIT |
| [`dsh-xiaoke-widget/`](dsh-xiaoke-widget/ATTRIBUTION.md) | Claude娘（小克） | [aklnaaw](https://github.com/aklnaaw) | [dsh-xiaoke-widget](https://github.com/aklnaaw/dsh-xiaoke-widget) | MIT（素材 CC BY-NC-SA 4.0） |
| [`dsh-gpt-niang-widget/`](dsh-gpt-niang-widget/ATTRIBUTION.md) | GPT娘 | [xixingyingmie](https://github.com/xixingyingmie) | [dsh-gpt-niang-widget](https://github.com/xixingyingmie/dsh-gpt-niang-widget) | MIT |

> 本仓库自制的 5 只挂件（Gemini娘 / Kimi娘 / GLM娘 / 千问娘 / Grok娘）均**二创自 MeteorNOX 的上游项目**，
> 隔离改造底座参考了 [aklnaaw/dsh-xiaoke-widget](https://github.com/aklnaaw/dsh-xiaoke-widget) 的工程结构，在此一并致谢。

## 功能

- 💰 **余额 / 今日已用**：读取 DSH 凭据里的 `DEEPSEEK_API_KEY`，或复用 DSH 账号登录态；60 秒自动刷新，点角色手动刷新
- ⏰ **峰谷定价**：工作日高峰 / 空闲时段自动切换，气泡里显示当前时段
- 💬 **每轮对话消耗**：按模型真实 usage 统计，每轮结束冒一个消耗泡泡
- 🫧 **泡泡系统**：点击序列、模块化排版（文本 / 余额 / 今日 / 峰谷 / 图片 / 随机语句 / 并列加权）、逐行字体与配色
- 🔊 **音效**：按压 / 松开、任务结束、提问 / 授权提示，支持自定义音效组与音量
- 🐾 **交互**：拖拽、四边吸附、贴左时水平镜像翻转、按压 Q 弹、菜单可隐藏
- 🎨 **自定义**：菜单里可换角色图、改大小、调气泡内容与音效
- 📒 **记账**：余额观测 + 会话事件估算，支持 90 天逐轮明细

## 与其它桌宠并存

路由前缀 `/dsh-neko/`、bundle id `neko-widget`、数据文件 `.dshnk-*`、DOM class `dshnkv-*` 全部独立，
可以和 `dsh-whale-widget`（`/dsh-whale/`）、`dsh-xiaoke-widget`（`/dsh-xiaoke/`）、`dsh-gpt-niang-widget`（`/dsh-gptniang/`）同时安装、同时显示。

## 安装

插件未发布到 npm，按本地包安装：

```bash
git clone https://github.com/LuRenqa/LuRenqa.git
# 然后在 DSH 里（把 <绝对路径> 换成上面的目录）：
dsh plugin --profile <profile> add link:<绝对路径>
```

桌面客户端（Electron）的 profile 由宿主管理时，可在 `~/.dsh/profiles/<profile>` 下建 junction 指向本目录，
并把包名加入 `package.json` 的 `dependencies` 与 `dsh.profile.bundles`（等价于 `dsh plugin add link:` 的效果）。

装完重启 DSH（或重载 profile），浏览器 / 客户端刷新页面即可看到。

## 配置余额来源

- **推荐**：在 DSH 凭据服务里配置 `DEEPSEEK_API_KEY`（DeepSeek 平台 API Key）
- **或者**：在 DSH「设置 → 账号与余额」登录 DeepSeek 账号，没配 key 时挂件会自动使用账号登录态

## 数据位置

均在 `$DSH_HOME`（默认 `~/.dsh`）下：

| 文件 | 用途 |
| --- | --- |
| `.dshnk-size.json` | 外观与开关（缩放、吸附、音量等） |
| `.dshnk-usage.json` | 记账账本与用量设置 |
| `.dshnk-bubble.json` | 自定义泡泡配置 |
| `.dshnk-turn.json` | 每轮消耗序号 |
| `neko-roles/`、`neko-audio/`、`neko-bubble-imgs/` | 自定义角色、音频片段、泡泡图 |

## 说明与限制

- 主要开发和验证环境是 Windows + DSH 桌面客户端；其它平台欢迎反馈
- 余额取数依赖 DSH 的凭据 / 账号服务，DSH 版本过旧时可能不可用
- 所有网络请求只发往 DeepSeek 官方接口（或用户自行配置的厂商接口）

## 许可与致谢

- **代码**：MIT，见 [LICENSE](LICENSE)；原始版权归 [MeteorNOX](https://github.com/MeteorNOX)（上游）
- **角色美术**（`assets/neko1.png`、`icon.png`、`neko-anim-*.webp`）：**CC BY-NC-SA 4.0**，**不可商用**，见 [LICENSE-ARTWORK](LICENSE-ARTWORK)
- **上游继承的音效 / 泡泡图**：沿用上游说明，见 [upstream/PROVENANCE.upstream.md](upstream/PROVENANCE.upstream.md)
- 完整的素材来源与许可范围见 [PROVENANCE.md](PROVENANCE.md)

特别感谢：

- [MeteorNOX](https://github.com/MeteorNOX) —— 上游余额挂件（记账、峰谷计价、泡泡系统等底子）
- [aklnaaw](https://github.com/aklnaaw) —— 隔离改造底座与工程结构参考
- [AirsEDA](https://github.com/AirsEDA) —— 动态素材参考

本项目与 Google / Gemini 官方无隶属关系，角色名称仅为个人使用习惯。
