@echo off
chcp 65001 >nul
cd /d "%~dp0"
echo === 自检（资产路径 / 峰谷计算 / 配置写入）===
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0AI娘集中营.ps1" -SelfTest
echo.
echo === 前台启动（关闭本窗口即退出程序）===
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0AI娘集中营.ps1"
pause
