@echo off
cd /d "%~dp0"
echo === self-test: assets / peak hours / config ===
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0AIGirlsHub.ps1" -SelfTest
echo.
echo === foreground run (close this window to quit) ===
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0AIGirlsHub.ps1"
pause
