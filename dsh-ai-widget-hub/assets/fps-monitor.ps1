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
$curPid = $InitialPid
$curApp = ''
try {
  if ($curPid -gt 0) {
    $ip = Get-Process -Id $curPid -ErrorAction SilentlyContinue
    if ($ip -and ($ip.ProcessName -match 'powershell|pwsh')) { $curPid = 0 }
  }
} catch {}
while (-not (Test-Path $StopFile)) {
  if ($ParentPid -gt 0) { try { if (-not (Get-Process -Id $ParentPid -ErrorAction SilentlyContinue)) { break } } catch {} }
  $fps = 0
  $app = ''
  # recording: follow this pid only (do not chase the foreground window); exit when it dies
  if ($TargetPid -gt 0) {
    $tp = Get-Process -Id $TargetPid -ErrorAction SilentlyContinue
    if (-not $tp) {
      try { Set-Content -LiteralPath $OutFile -Value ('0|' + $curApp) -Encoding UTF8 } catch {}
      break
    }
    $curPid = $TargetPid
    $curApp = [string]$tp.ProcessName
  }
  try {
    if ($TargetPid -gt 0) { $hwnd = [IntPtr]::Zero } else { $hwnd = [FgWin]::GetForegroundWindow() }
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
    if ($curPid -gt 0) {
      $proc = Get-Process -Id $curPid -ErrorAction SilentlyContinue
      if ($proc) {
        $app = if ($curApp) { $curApp } else { [string]$proc.ProcessName }
        $lines = @(& $pmPath --process_id $curPid --timed 1 --output_stdout --v1_metrics --no_console_stats --stop_existing_session 2>$null)
        if ($lines.Count -gt 2) {
          $cols = ([string]$lines[0]).Split(',')
          $idx = -1
          for ($i = 0; $i -lt $cols.Count; $i++) { if ($cols[$i].Trim() -eq 'msBetweenPresents') { $idx = $i; break } }
          if ($idx -ge 0) {
            $sum = 0.0; $n = 0
            for ($i = 1; $i -lt $lines.Count; $i++) {
              $p = ([string]$lines[$i]).Split(',')
              if ($p.Count -gt $idx) {
                $v = 0.0
                if ([double]::TryParse($p[$idx], [ref]$v) -and $v -gt 0) { $sum += $v; $n++ }
              }
            }
            if ($n -gt 0) { $fps = [math]::Round(1000 / ($sum / $n), 0) }
          }
        }
      }
    }
  } catch {}
  try { Set-Content -LiteralPath $OutFile -Value ("$fps|$app") -Encoding UTF8 } catch {}
  Start-Sleep -Milliseconds 700
}
