# 第三方组件说明（独立版随包分发）

本目录下的文件属于 **LibreHardwareMonitor**，用于读取 CPU/GPU 温度、频率、功耗、风扇等传感器。

| 项目 | 内容 |
|---|---|
| 组件 | LibreHardwareMonitor（LibreHardwareMonitorLib.dll 等） |
| 版本 | **0.9.4.0**（随包 DLL 的实际程序集版本） |
| 上游 | https://github.com/LibreHardwareMonitor/LibreHardwareMonitor |
| 许可 | **Mozilla Public License 2.0（MPL-2.0）** |
| 获取方式 | 由构建脚本从 `dsh-ai-widget-hub/assets/lhm/` 原样复制，未做修改 |

注意事项：

- LHM 需要加载内核驱动（winring0 一类）才能读到主板/CPU 传感器；**Windows 11 的部分机型会把该驱动列入黑名单**，此时温度会显示「—」，程序会退回 CIM/PDH 兜底读法，属于已知限制。
- 若需替换版本，请同时更新本文件并重新打包（`pack.ps1` 会把整个目录复制进产物）。
