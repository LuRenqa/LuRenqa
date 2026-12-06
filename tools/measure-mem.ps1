# =============================================================================
# measure-mem.ps1 — 内存测量（P0 优化用的同一把尺子）
# -----------------------------------------------------------------------------
# 启动 AI娘集中营，等它稳定后按时间点采样各进程工作集，然后收拾干净。
#
# 用法：
#   powershell -File tools\measure-mem.ps1                    # 完整启动（hub+pet+设置窗）
#   powershell -File tools\measure-mem.ps1 -Mode pet           # 只启桌宠本体
#   powershell -File tools\measure-mem.ps1 -Settle 10 -Sample 30
#   powershell -File tools\measure-mem.ps1 -KeepRunning        # 量完不杀（手动看界面）
#
# 输出：每个进程的 WS（工作集，和任务管理器「内存」口径一致）、Private、峰值。
# 说明：设置窗/菜单是 WPF，工作集里包含图片解码、渲染表面；对比只看同一根机器同一模式。
# =============================================================================
param(
  [ValidateSet('full', 'pet')]
  [string]$Mode = 'full',
  [int]$Settle = 10,
  [int]$Sample = 20,
  [string]$Root = 'D:\AI娘集中营',
  [switch]$KeepRunning
)

$ErrorActionPreference = 'Stop'
$petPat = 'desktop-' + 'pet.ps1'
$hubPat = 'AIGirls' + 'Hub.ps1'
$configFile = Join-Path $env:LOCALAPPDATA 'AI娘集中营\pet-config.json'
$posFile = Join-Path $env:LOCALAPPDATA 'AI娘集中营\pet-pos.json'

function Get-AppProcs {
  Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" |
    Where-Object {
      $_.ProcessId -ne $PID -and $_.CommandLine -and
      ($_.CommandLine -match $petPat -or $_.CommandLine -match $hubPat)
    }
}

function Stop-App {
  foreach ($pr in Get-AppProcs) {
    try { Stop-Process -Id $pr.ProcessId -Force -ErrorAction Stop } catch {}
  }
  # 采集器残留（LHM / PresentMon）也一并收掉，避免影响下一次测量
  foreach ($n in 'LibreHardwareMonitor', 'PresentMon') {
    Get-Process -Name $n -ErrorAction SilentlyContinue | ForEach-Object {
      try { Stop-Process -Id $_.Id -Force -ErrorAction Stop } catch {}
    }
  }
}

function Snapshot([string]$label) {
  $procs = Get-AppProcs
  $total = 0
  $rows = @()
  foreach ($pr in $procs) {
    $gp = Get-Process -Id $pr.ProcessId -ErrorAction SilentlyContinue
    if (-not $gp) { continue }
    $name = if ($pr.CommandLine -match $petPat) { 'pet' } else { 'hub' }
    $total += $gp.WorkingSet64
    $rows += [pscustomobject]@{
      t    = $label
      who  = $name
      pid  = $pr.ProcessId
      ws   = [math]::Round($gp.WorkingSet64 / 1MB, 1)
      priv = [math]::Round($gp.PrivateMemorySize64 / 1MB, 1)
      peak = [math]::Round($gp.PeakWorkingSet64 / 1MB, 1)
    }
  }
  return [pscustomobject]@{ rows = $rows; total = [math]::Round($total / 1MB, 1) }
}

Write-Host ("=== 测量 {0} 模式  root={1} ===" -f $Mode, $Root) -ForegroundColor Cyan
Stop-App | Out-Null
Start-Sleep -Milliseconds 400

$petScript = Join-Path $Root 'desktop-pet.ps1'
$hubScript = Join-Path $Root 'AIGirlsHub.ps1'

if ($Mode -eq 'full') {
  if (-not (Test-Path -LiteralPath $hubScript)) { throw "找不到 $hubScript" }
  $null = Start-Process -FilePath 'powershell.exe' -WindowStyle Hidden -PassThru -ArgumentList @(
    '-NoProfile', '-ExecutionPolicy', 'Bypass', '-WindowStyle', 'Hidden', '-File', $hubScript
  ) -RedirectStandardOutput (Join-Path $env:TEMP 'measure-hub.out') -RedirectStandardError (Join-Path $env:TEMP 'measure-hub.err')
} else {
  if (-not (Test-Path -LiteralPath $petScript)) { throw "找不到 $petScript" }
  if (-not (Test-Path -LiteralPath $configFile)) { throw "找不到 $configFile（先运行一次独立版）" }
  $null = Start-Process -FilePath 'powershell.exe' -WindowStyle Hidden -PassThru -ArgumentList @(
    '-NoProfile', '-ExecutionPolicy', 'Bypass', '-WindowStyle', 'Hidden', '-File', $petScript,
    '-ConfigFile', $configFile, '-PosFile', $posFile
  ) -RedirectStandardOutput (Join-Path $env:TEMP 'measure-pet.out') -RedirectStandardError (Join-Path $env:TEMP 'measure-pet.err')
}

Start-Sleep -Seconds $Settle
$s1 = Snapshot ('{0}s' -f $Settle)
Start-Sleep -Seconds $Sample
$s2 = Snapshot ('{0}s' -f ($Settle + $Sample))

foreach ($s in @($s1, $s2)) {
  foreach ($r in $s.rows) {
    '{0,-5} {1,-4} pid={2,-7} WS={3,7:N1} MB  Priv={4,7:N1} MB  Peak={5,7:N1} MB' -f $r.t, $r.who, $r.pid, $r.ws, $r.priv, $r.peak
  }
  '{0,-5} --------------------------- TOTAL WS = {1:N1} MB' -f $s.t, $s.total
}

if (-not $KeepRunning) {
  Stop-App | Out-Null
  Write-Host '已清理进程' -ForegroundColor DarkGray
} else {
  Write-Host '保持运行中（-KeepRunning）' -ForegroundColor DarkGray
}
