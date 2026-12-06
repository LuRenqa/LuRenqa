param([string]$OutFile, [string]$StopFile, [int]$InitialPid = 0, [int]$ParentPid = 0, [int]$TargetPid = 0)
try {
  Add-Type @"
using System;
using System.Runtime.InteropServices;
public class FgWin {
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
}
"@
} catch {}
$pmPath = Join-Path $PSScriptRoot 'presentmon\PresentMon.exe'
$diagPath = Join-Path $env:TEMP 'aihub-fps-diag.log'
$curPid = $InitialPid
$curApp = ''
$zeroStreak = 0
$useName = $false
try {
  if ($curPid -gt 0) {
    $ip = Get-Process -Id $curPid -ErrorAction SilentlyContinue
    if ($ip -and ($ip.ProcessName -match 'powershell|pwsh')) { $curPid = 0 }
  }
} catch {}

function Diag([string]$m) {
  try {
    $p = $diagPath
    try { if ((Test-Path -LiteralPath $p) -and ((Get-Item $p).Length -gt 200KB)) { Remove-Item $p -Force } } catch {}
    Add-Content -LiteralPath $p -Value ((Get-Date).ToString('HH:mm:ss.fff') + '  ' + $m) -Encoding UTF8
  } catch {}
}

# 把 PresentMon 的输出按列解析成 FPS。
# 关键：OpenGL / Vulkan 应用没有 msBetweenPresents（Runtime = Other），要依次退到
# msBetweenDisplayChange / msUntilDisplayed，否则会一直算成 0（读不到帧率）。
function Get-FpsFromCsv($lines, [ref]$src) {
  $src.Value = ''
  if (-not $lines -or $lines.Count -lt 2) { return -1 }
  $cols = @(([string]$lines[0]).Split(','))
  for ($i = 0; $i -lt $cols.Count; $i++) { $cols[$i] = $cols[$i].Trim() }
  $cands = @('msBetweenPresents', 'msBetweenDisplayChange', 'msBetweenAppStart', 'msUntilDisplayed')
  foreach ($c in $cands) {
    $idx = -1
    for ($i = 0; $i -lt $cols.Count; $i++) { if ($cols[$i] -eq $c) { $idx = $i; break } }
    if ($idx -lt 0) { continue }
    $sum = 0.0; $n = 0
    for ($i = 1; $i -lt $lines.Count; $i++) {
      $p = ([string]$lines[$i]).Split(',')
      if ($p.Count -le $idx) { continue }
      $v = 0.0
      if ([double]::TryParse($p[$idx], [ref]$v) -and $v -gt 0.05) { $sum += $v; $n++ }
    }
    if ($n -gt 0 -and $sum -gt 0) {
      $src.Value = $c
      return [math]::Round(1000 / ($sum / $n), 0)
    }
  }
  return -1
}

while (-not (Test-Path $StopFile)) {
  if ($ParentPid -gt 0) { try { if (-not (Get-Process -Id $ParentPid -ErrorAction SilentlyContinue)) { break } } catch {} }
  $fps = 0
  $app = ''
  $src = ''
  $note = ''
  # 记录模式：只跟这个 pid；进程没了就退出
  if ($TargetPid -gt 0) {
    $tp = Get-Process -Id $TargetPid -ErrorAction SilentlyContinue
    if (-not $tp) {
      try { Set-Content -LiteralPath $OutFile -Value ('0|' + $curApp + '|gone') -Encoding UTF8 } catch {}
      break
    }
    $curPid = $TargetPid
    $curApp = [string]$tp.ProcessName
  }
  try {
    if ($TargetPid -le 0) {
      # 未记录：跟前台窗口
      $hwnd = [FgWin]::GetForegroundWindow()
      $fgPid = 0
      [void][FgWin]::GetWindowThreadProcessId($hwnd, [ref]$fgPid)
      if ($fgPid -gt 0) {
        $fgProc = Get-Process -Id $fgPid -ErrorAction SilentlyContinue
        if ($fgProc) {
          $fgApp = [string]$fgProc.ProcessName
          if ($fgPid -ne $PID -and -not ($fgApp -match 'powershell|pwsh|dsh|deepseek')) {
            $curPid = $fgPid
            $curApp = $fgApp
          }
        }
      }
      if ($curPid -le 0 -or $curApp -match 'powershell|pwsh|dsh|deepseek') {
        $cand = Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 -and $_.MainWindowTitle -and $_.ProcessName -notmatch 'powershell|pwsh|explorer' } | Sort-Object -Property WorkingSet64 -Descending | Select-Object -First 1
        if ($cand) { $curPid = [int]$cand.Id; $curApp = [string]$cand.ProcessName }
      }
    }
    if ($curPid -gt 0) {
      $proc = Get-Process -Id $curPid -ErrorAction SilentlyContinue
      if ($proc) {
        $app = if ($curApp) { $curApp } else { [string]$proc.ProcessName }
        $filter = @('--process_id', [string]$curPid)
        if ($useName -and $app) { $filter = @('--process_name', [string]$app) }
        $lines = @(& $pmPath @filter --timed 1 --output_stdout --v1_metrics --no_console_stats --stop_existing_session 2>$null)
        $f = Get-FpsFromCsv $lines ([ref]$src)
        if ($f -gt 0) {
          $fps = $f
          $zeroStreak = 0
        } else {
          $zeroStreak++
          # 诊断：把表头和第一行数据记下来，便于事后定位（只在连续读不到时记，避免刷屏）
          if ($zeroStreak -le 2 -and $lines.Count -gt 0) {
            Diag ('no-fps pid=' + [string]$curPid + ' app=' + $app + ' rows=' + [string]$lines.Count)
            Diag ('  header: ' + ([string]$lines[0]))
            if ($lines.Count -gt 1) { Diag ('  row1:   ' + ([string]$lines[1])) }
          }
          # 连续 3 次读不到：可能选中的是启动器/子进程，改用同名进程再试
          if ($TargetPid -gt 0 -and $zeroStreak -ge 3 -and -not $useName -and $app) {
            $useName = $true
            Diag ('switch to --process_name ' + $app + ' (pid ' + [string]$curPid + ' 没有帧事件)')
          }
          $note = 'noframes'
        }
      }
    }
  } catch { $note = 'err' }
  try { Set-Content -LiteralPath $OutFile -Value ("$fps|$app|$src|$note") -Encoding UTF8 } catch {}
  Start-Sleep -Milliseconds 700
}
