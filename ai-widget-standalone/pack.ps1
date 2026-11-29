# 打包「AI娘集中营 独立版」为自包含目录（dist），目标机器只需要 Windows + PowerShell 5.1
param(
  [string]$OutDir = ''
)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$repo = Split-Path -Parent $here
$hub = Join-Path $repo 'dsh-ai-widget-hub'
if (-not $OutDir) { $OutDir = Join-Path $repo 'dist\AI娘集中营' }
if (Test-Path -LiteralPath $OutDir) { Remove-Item -LiteralPath $OutDir -Recurse -Force }
New-Item -ItemType Directory -Path $OutDir -Force | Out-Null

function Copy-IfExists([string]$src, [string]$dst) {
  if (Test-Path -LiteralPath $src) {
    $dir = Split-Path -Parent $dst
    if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    Copy-Item -LiteralPath $src -Destination $dst -Force
    return $true
  }
  Write-Warning ('缺少：' + $src)
  return $false
}

# 1) 脚本与说明
foreach ($f in @('AI娘集中营.ps1', 'desktop-pet.ps1', 'mutter-lines.txt', '启动.bat', '调试启动.bat', 'README.md')) {
  Copy-IfExists (Join-Path $here $f) (Join-Path $OutDir $f) | Out-Null
}

# 2) 9 只挂件：只带桌宠需要的图与音效（<id>1.png / <id>2.png / D1.mp3）
$widgets = @('neko','kimi','glm','qwen','grok','whale','xiaoke','gptniang','mimo')
$altFirst = @{ whale = 'DSniang1.png' }
foreach ($id in $widgets) {
  $srcDir = Join-Path $hub ('widgets\' + $id + '\assets')
  $dstDir = Join-Path $OutDir ('widgets\' + $id + '\assets')
  $first = $id + '1.png'
  if ($altFirst.ContainsKey($id)) { $first = $altFirst[$id] }
  Copy-IfExists (Join-Path $srcDir $first) (Join-Path $dstDir $first) | Out-Null
  Copy-IfExists (Join-Path $srcDir ($id + '2.png')) (Join-Path $dstDir ($id + '2.png')) | Out-Null
  Copy-IfExists (Join-Path $srcDir 'D1.mp3') (Join-Path $dstDir 'D1.mp3') | Out-Null
}

# 3) 电竞立绘 + 卡片头像
foreach ($id in $widgets) {
  Copy-IfExists (Join-Path $hub ('assets\esports\' + $id + '.png')) (Join-Path $OutDir ('esports\' + $id + '.png')) | Out-Null
  Copy-IfExists (Join-Path $hub ('assets\icons\' + $id + '.png')) (Join-Path $OutDir ('icons\' + $id + '.png')) | Out-Null
}

# 4) 性能监控依赖：LHM（温度/电压/功耗）+ PresentMon（真实 FPS）+ 采样脚本
Copy-Item -LiteralPath (Join-Path $hub 'assets\lhm') -Destination (Join-Path $OutDir 'lhm') -Recurse -Force
Copy-Item -LiteralPath (Join-Path $hub 'assets\presentmon') -Destination (Join-Path $OutDir 'presentmon') -Recurse -Force
Copy-IfExists (Join-Path $hub 'assets\fps-monitor.ps1') (Join-Path $OutDir 'fps-monitor.ps1') | Out-Null

$all = @(Get-ChildItem -LiteralPath $OutDir -Recurse -File)
$size = [math]::Round((($all | Measure-Object -Property Length -Sum).Sum) / 1MB, 1)
Write-Output ('已打包：' + $OutDir)
Write-Output ('文件 ' + $all.Count + ' 个，约 ' + $size + ' MB')
Write-Output '把整个目录拷到目标机器，双击「启动.bat」即可；首次在设置窗口里填 DeepSeek API Key。'
