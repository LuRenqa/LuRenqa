# 第三方组件说明（独立版随包分发）

本目录下的 `PresentMon.exe` 属于 **Intel PresentMon**，用于采集游戏的帧率与帧生成时间（1% Low）。

| 项目 | 内容 |
|---|---|
| 组件 | PresentMon（PresentMon.exe） |
| 版本 | **2.6.0**（见下方说明） |
| 上游 | https://github.com/GameTechDev/PresentMon |
| 许可 | **MIT License** |
| 获取方式 | 由构建脚本从 `dsh-ai-widget-hub/assets/presentmon/` 原样复制，未做修改 |

注意事项：

- PresentMon 通过 ETW 会话采集帧数据，**需要管理员权限**：普通权限下打开「性能监控」会弹一次 UAC。若用户拒绝提权，帧率一栏会显示「—」，但 CPU/GPU/内存/磁盘等指标照常工作。
- 采集进程被强制结束时会残留 ETW 会话，之后采集全空；程序调用时带 `--stop_existing_session` 自愈。
- 该 exe 没有嵌入文件版本信息（`FileVersion` 为空），上面的版本号取自上游发布页；如需精确核对，可对比 `PresentMon.exe` 的 SHA256 与官方 2.6.0 发布包。
