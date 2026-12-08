# ============================================================================
# AI娘集中营 F0.0.1-alpha 卸载脚本
# 用法：uninstall.ps1 [-RemoveConfig]
#   默认保留用户配置（%LOCALAPPDATA%\AI娘集中营），只删程序文件与快捷方式
# ============================================================================
param(
  [switch]$RemoveConfig,
  [switch]$Silent
)
$ErrorActionPreference = 'Continue'
$here = $PSScriptRoot
$appName = 'AI娘集中营 F0'

function Say($m) { if (-not $Silent) { Write-Host $m } }

Get-CimInstance Win32_Process -Filter "Name='AIGirlsHubNext.exe'" -ErrorAction SilentlyContinue |
  ForEach-Object { try { Stop-Process -Id $_.ProcessId -Force } catch {} }

$desktop = [Environment]::GetFolderPath('Desktop')
$startMenu = Join-Path ([Environment]::GetFolderPath('Programs')) ($appName + '.lnk')
foreach ($p in @((Join-Path $desktop ($appName + '.lnk')), $startMenu)) {
  if (Test-Path $p) { Remove-Item $p -Force -ErrorAction SilentlyContinue; Say ('删除快捷方式：' + $p) }
}

$uninstKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\AIGirlsHub-F0'
if (Test-Path $uninstKey) { Remove-Item $uninstKey -Recurse -Force -ErrorAction SilentlyContinue; Say '移除卸载登记' }

if ($RemoveConfig) {
  $cfg = Join-Path $env:LOCALAPPDATA 'AI娘集中营'
  if (Test-Path $cfg) { Remove-Item $cfg -Recurse -Force -ErrorAction SilentlyContinue; Say ('已删除配置：' + $cfg) }
} else {
  Say '已保留用户配置（如需删除加 -RemoveConfig）'
}

# 删除自身目录（脚本在安装目录里，延迟到进程退出后删）
$target = $here
Say ('删除安装目录：' + $target)
Start-Process -FilePath 'powershell.exe' -WindowStyle Hidden -ArgumentList @(
  '-NoProfile', '-Command', ('Start-Sleep -Milliseconds 600; Remove-Item -LiteralPath "' + $target + '" -Recurse -Force -ErrorAction SilentlyContinue')
) | Out-Null
Say '卸载完成'
