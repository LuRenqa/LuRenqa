# ============================================================================
# AI娘集中营 F0.0.3-alpha 安装脚本
# 默认装到 D:\AI娘集中营-F0（没有 D 盘则装到 %LOCALAPPDATA%\AI娘集中营-F0）
# 用法：
#   install.ps1                # 交互式
#   install.ps1 -Target D:\x -Silent -NoLaunch
# ============================================================================
param(
  [string]$Target = '',
  [switch]$Silent,
  [switch]$NoLaunch,
  [switch]$Force
)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$appName = 'AI娘集中营 F0'
$ver = 'F0.0.3-alpha'

function Say($m) { if (-not $Silent) { Write-Host $m } }

if (-not $Target) {
  if (Test-Path 'D:\') { $Target = 'D:\AI娘集中营-F0' }
  else { $Target = (Join-Path $env:LOCALAPPDATA 'AI娘集中营-F0') }
}
Say ("安装目录：" + $Target)

# 自包含发布：无需预装 .NET 运行时
Say '自包含发布，无需预装 .NET 运行时'

# 复制文件（先清理旧版本文件，避免自包含/框架依赖混装）
New-Item -ItemType Directory -Path $Target -Force | Out-Null
if (Test-Path (Join-Path $Target 'AIGirlsHubNext.exe')) {
  Get-ChildItem -LiteralPath $Target -Force | Where-Object { $_.Name -ne 'uninstall.ps1' } | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
  Say '已清理旧版本文件'
}
Get-CimInstance Win32_Process -Filter "Name='AIGirlsHubNext.exe'" -ErrorAction SilentlyContinue |
  ForEach-Object { try { Stop-Process -Id $_.ProcessId -Force } catch {} }
Copy-Item (Join-Path $here '*') $Target -Recurse -Force
Say '文件已复制'

# 快捷方式
$exe = Join-Path $Target 'AIGirlsHubNext.exe'
$shell = New-Object -ComObject WScript.Shell
function MakeLink($path, $desc) {
  try {
    $lnk = $shell.CreateShortcut($path)
    $lnk.TargetPath = $exe
    $lnk.WorkingDirectory = $Target
    $lnk.Description = $desc
    $lnk.Save()
    Say ('快捷方式：' + $path)
  } catch { Say ('快捷方式失败：' + $_) }
}
$desktop = [Environment]::GetFolderPath('Desktop')
MakeLink (Join-Path $desktop ($appName + '.lnk')) $appName
$startMenu = Join-Path ([Environment]::GetFolderPath('Programs')) ($appName + '.lnk')
MakeLink $startMenu $appName

# 卸载登记
$uninstKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\AIGirlsHub-F0'
New-Item -Path $uninstKey -Force | Out-Null
Set-ItemProperty $uninstKey -Name DisplayName -Value ($appName + ' ' + $ver)
Set-ItemProperty $uninstKey -Name DisplayVersion -Value $ver
Set-ItemProperty $uninstKey -Name Publisher -Value '阴阳同盟'
Set-ItemProperty $uninstKey -Name InstallLocation -Value $Target
Set-ItemProperty $uninstKey -Name DisplayIcon -Value $exe
Set-ItemProperty $uninstKey -Name UninstallString -Value ('powershell.exe -NoProfile -ExecutionPolicy Bypass -File "' + (Join-Path $Target 'uninstall.ps1') + '"')
Say '已登记到「应用与功能」'

if (-not $NoLaunch) {
  Say '启动中…'
  Start-Process -FilePath $exe -WorkingDirectory $Target | Out-Null
}
Say ('安装完成：' + $Target)
