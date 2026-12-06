# ============================================================================
# 性能监控窗（独立模板）—— desktop-pet.ps1 的这一整段由 build.mjs 从本文件注入
# 本文件是性能监控窗的唯一真源：改这里、node build.mjs 重新生成即可。
# 依赖主脚本里的：New-Brush / New-RoundButton / T
#
# 三态布局：
#   normal  帧率 + CPU/GPU(占用曲线) + 内存 + 显示器 + 网络 + 功耗  560x760
#   mini    帧率 + 曲线 + 一行 CPU/GPU/内存 参数文字               430x264
#   max     占满工作区；CPU/GPU 卡片 = 左占用曲线 + 右温度曲线（同一行）
# 日志：%TEMP%\aihub-perf.log
# ============================================================================

# ── 0. 日志 ──────────────────────────────────────────────────────────────────
# 后台传感器采样槽：LHM 的 $hw.Update() 单次 100ms~3s，网卡枚举可达数秒，全部放后台线程
$script:PerfSensor = [hashtable]::Synchronized(@{ stop = $false; seq = 0; temps = $null; fb = $null; net = $null; err = ""; at = 0 })
$script:PerfSensorPs = $null
$script:PerfSensorAsync = $null
$script:PerfFallbackPs = $null
$script:PerfFallbackAsync = $null

$script:AlertAt = @{}
$script:AlertEnabled = $true
function Perf-Log([string]$msg) {
  try {
    $p = Join-Path $env:TEMP 'aihub-perf.log'
    try { if ((Test-Path -LiteralPath $p) -and ((Get-Item -LiteralPath $p).Length -gt 400KB)) { Remove-Item -LiteralPath $p -Force -ErrorAction SilentlyContinue } } catch {}
    Add-Content -LiteralPath $p -Value ((Get-Date).ToString('MM-dd HH:mm:ss.fff') + '  ' + $msg) -Encoding UTF8
  } catch {}
}

# ── 0.5 原生计数器（GetSystemTimes / GlobalMemoryStatusEx）──────────────────
# 不用 System.Diagnostics.PerformanceCounter：第一次 New-Object 要 2 秒以上，
# 打开窗口时会卡在 Show() 之前，而且每秒 NextValue 也贵。
function Perf-InitNative {
  try {
    if ('PerfNative' -as [type]) { return $true }
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public class PerfNative {
  [StructLayout(LayoutKind.Sequential)]
  public struct FILETIME { public uint dwLowDateTime; public uint dwHighDateTime; }
  [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
  public struct MEMORYSTATUSEX {
    public uint dwLength; public uint dwMemoryLoad;
    public ulong ullTotalPhys; public ulong ullAvailPhys;
    public ulong ullTotalPageFile; public ulong ullAvailPageFile;
    public ulong ullTotalVirtual; public ulong ullAvailVirtual; public ulong ullAvailExtendedVirtual;
  }
  [DllImport("kernel32.dll", SetLastError = true)]
  static extern bool GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user);
  [DllImport("kernel32.dll", SetLastError = true)]
  static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);
  static ulong L(FILETIME f) { return ((ulong)f.dwHighDateTime << 32) | (ulong)f.dwLowDateTime; }
  static long _i0 = -1, _k0 = -1, _u0 = -1;
  public static double CpuPercent() {
    FILETIME i, k, u;
    if (!GetSystemTimes(out i, out k, out u)) { return -1; }
    long idle = (long)L(i), kern = (long)L(k), usr = (long)L(u);
    if (_i0 < 0) { _i0 = idle; _k0 = kern; _u0 = usr; return -1; }
    long di = idle - _i0, dk = kern - _k0, du = usr - _u0;
    _i0 = idle; _k0 = kern; _u0 = usr;
    long total = dk + du;
    if (total <= 0) { return -1; }
    double busy = (double)(total - di);
    if (busy < 0) { busy = 0; }
    return Math.Round(100.0 * busy / (double)total, 1);
  }
  public static int[] MemStatus() {
    MEMORYSTATUSEX m = new MEMORYSTATUSEX();
    m.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
    if (!GlobalMemoryStatusEx(ref m)) { return null; }
    return new int[] { (int)m.dwMemoryLoad, (int)(m.ullTotalPhys / 1048576), (int)(m.ullAvailPhys / 1048576) };
  }
}
'@
    Perf-Log 'native: 计数器已编译'
    return $true
  } catch { Perf-Log ('native: 编译失败 ' + $_.Exception.Message); return $false }
}

# ── 1. 硬件信息（WMI，低频；菜单里的硬件面板留着，逻辑不变）────────────────
function Load-HardwareInfo($st) {
  try {
    if ($st.HwInfo) { return $st.HwInfo }
    $cpu = Get-CimInstance Win32_Processor -ErrorAction SilentlyContinue | Select-Object -First 1
    $gpus = @(Get-CimInstance Win32_VideoController -ErrorAction SilentlyContinue | Where-Object { $_.Name -and $_.Name -notlike '*Microsoft Basic*' })
    $st.HwInfo = @{ cpu = $cpu; gpus = $gpus; at = [DateTime]::Now }
    return $st.HwInfo
  } catch { return $null }
}

function Update-HardwareInfo($st) {
  try {
    $st.HwInfo = $null
    $info = Load-HardwareInfo $st
    if (-not $info) { return }
    if ($st.CpuText -and $info.cpu) {
      $c = $info.cpu
      $clk = if ([double]$c.MaxClockSpeed -gt 0) { [math]::Round([double]$c.MaxClockSpeed / 1000, 2) } else { 0 }
      $st.CpuText.Text = ([string]$c.Name).Trim() + [char]10 + [string]$c.NumberOfCores + 'C/' + [string]$c.NumberOfLogicalProcessors + 'T  ' + [string]$clk + 'GHz'
    }
    if ($st.GpuText -and $info.gpus.Count -gt 0) {
      $g = $info.gpus[0]
      $vram = 0
      try { $vram = [math]::Round([double]$g.AdapterRAM / 1GB, 1) } catch { $vram = 0 }
      $st.GpuText.Text = ([string]$g.Name).Trim() + [char]10 + '显存 ' + [string]$vram + 'GB  ' + [string]$g.CurrentHorizontalResolution + '×' + [string]$g.CurrentVerticalResolution
    }
  } catch {}
}

# ── 2. 图表与卡片工具 ───────────────────────────────────────────────────────
function New-PerfCard([string]$title) {
  $b = New-Object System.Windows.Controls.Border
  $b.CornerRadius = New-Object System.Windows.CornerRadius(10)
  $b.Background = New-Brush '#0b1330' 0.78
  $b.BorderThickness = New-Object System.Windows.Thickness(1)
  $b.BorderBrush = New-Brush '#6ff7ff' 0.35
  $b.Padding = New-Object System.Windows.Thickness(10, 8, 10, 8)
  $b.Margin = New-Object System.Windows.Thickness(0, 0, 0, 8)
  $s = New-Object System.Windows.Controls.StackPanel
  $t = New-Object System.Windows.Controls.TextBlock
  $t.Text = $title
  $t.FontSize = 13
  $t.FontWeight = [System.Windows.FontWeights]::SemiBold
  $t.Foreground = New-Brush '#6ff7ff' 1
  [void]$s.Children.Add($t)
  $b.Child = $s
  return @{ border = $b; stack = $s }
}

function Add-PerfLine($card, [string]$text, [int]$size = 15, [string]$color = '#dff6ff') {
  $tb = New-Object System.Windows.Controls.TextBlock
  $tb.Text = $text
  $tb.FontSize = $size
  $tb.Foreground = New-Brush $color 1
  $tb.TextWrapping = [System.Windows.TextWrapping]::Wrap
  [void]$card.stack.Children.Add($tb)
  return $tb
}

# 一条曲线：Canvas + Polyline + 历史
function New-PerfPlot($parent, [double]$h = 54, [string]$color = '#6ff7ff') {
  $c = New-Object System.Windows.Controls.Canvas
  $c.Height = $h
  $c.MinWidth = 24
  $c.Background = New-Brush '#071026' 0.55
  $c.ClipToBounds = $true
  $c.Margin = New-Object System.Windows.Thickness(0, 3, 0, 0)
  $p = New-Object System.Windows.Shapes.Polyline
  $p.Stroke = New-Brush $color 1
  $p.StrokeThickness = 2
  $p.StrokeLineJoin = [System.Windows.Media.PenLineJoin]::Round
  [void]$c.Children.Add($p)
  [void]$parent.Children.Add($c)
  return @{ canvas = $c; poly = $p; hist = New-Object System.Collections.ArrayList }
}

# 画一条曲线（隐藏的图直接跳过：切换模式后不用重画看不见的东西）
function Perf-Draw($plot, [double]$maxVal = 100, [double]$minVal = 0) {
  try {
    if ($null -eq $plot) { return }
    $c = $plot.canvas
    if (-not $c.IsVisible) { return }
    if ($maxVal -le $minVal) { $maxVal = $minVal + 1 }
    $w = [double]$c.ActualWidth
    if ($w -le 2) { return }
    $h = [double]$c.ActualHeight
    if ($h -le 2) { $h = [double]$c.Height }
    $vals = $plot.hist
    $n = $vals.Count
    if ($n -lt 1) { return }
    $pts = New-Object System.Windows.Media.PointCollection
    for ($i = 0; $i -lt $n; $i++) {
      $x = 2 + ($w - 4) * $i / [math]::Max(1, ($n - 1))
      $v = [double]$vals[$i]
      if ($v -lt $minVal) { $v = $minVal }
      if ($v -gt $maxVal) { $v = $maxVal }
      $y = ($h - 3) - ($h - 6) * (($v - $minVal) / ($maxVal - $minVal))
      [void]$pts.Add((New-Object System.Windows.Point($x, $y)))
    }
    $plot.poly.Points = $pts
  } catch {}
}

function Perf-Push($plot, [double]$v, [int]$cap = 40) {
  try {
    if ($null -eq $plot) { return }
    [void]$plot.hist.Add($v)
    while ($plot.hist.Count -gt $cap) { $plot.hist.RemoveAt(0) }
  } catch {}
}

# CPU / GPU 卡片：左=占用曲线，右=温度曲线（温度列只在最大化时出现）
function New-PerfMetricCard([string]$title) {
  $card = New-PerfCard $title
  # UniformGrid：两列时严格等分（Star 列会被内容实际宽度带偏）
  $grid = New-Object System.Windows.Controls.Primitives.UniformGrid
  $grid.Columns = 2

  $left = New-Object System.Windows.Controls.StackPanel
  $left.Margin = New-Object System.Windows.Thickness(0, 2, 5, 0)
  $capL = New-Object System.Windows.Controls.TextBlock
  $capL.Text = '占用'
  $capL.FontSize = 11
  $capL.Foreground = New-Brush '#7fb6d9' 1
  [void]$left.Children.Add($capL)
  $loadPlot = New-PerfPlot $left 52 '#6ff7ff'
  [void]$grid.Children.Add($left)

  $right = New-Object System.Windows.Controls.StackPanel
  $right.Margin = New-Object System.Windows.Thickness(5, 2, 0, 0)
  $right.Visibility = [System.Windows.Visibility]::Collapsed
  $capR = New-Object System.Windows.Controls.TextBlock
  $capR.Text = '温度'
  $capR.FontSize = 11
  $capR.Foreground = New-Brush '#ffd166' 1
  [void]$right.Children.Add($capR)
  $tempPlot = New-PerfPlot $right 52 '#ffd166'
  [void]$grid.Children.Add($right)

  return @{ card = $card; grid = $grid; left = $left; right = $right; load = $loadPlot; temp = $tempPlot }
}

# ── 3. LHM（温度）───────────────────────────────────────────────────────────
# 后台 runspace 初始化成功时 $st.Lhm 已经被塞好，这里只做兜底初始化。
function Initialize-Lhm($st) {
  try {
    if ($st.LhmTried) { return }
    $st.LhmTried = $true
    $dir = Join-Path $env:LOCALAPPDATA 'DSH-AI-Widget-Hub\lhm'
    if (-not (Test-Path (Join-Path $dir 'LibreHardwareMonitorLib.dll'))) {
      New-Item -ItemType Directory -Force -Path $dir | Out-Null
      $src = Join-Path $script:AssetRoot 'lhm'
      if (Test-Path $src) { Copy-Item (Join-Path $src '*') $dir -Recurse -Force -ErrorAction SilentlyContinue }
    }
    $dll = Join-Path $dir 'LibreHardwareMonitorLib.dll'
    if (-not (Test-Path $dll)) { Perf-Log 'lhm: 找不到 dll'; return }
    try { Get-ChildItem $dir -Filter *.dll | Unblock-File -ErrorAction SilentlyContinue } catch {}
    $hid = Join-Path $dir 'HidSharp.dll'
    try { if (Test-Path $hid) { [System.Reflection.Assembly]::LoadFrom($hid) | Out-Null } } catch {}
    [System.Reflection.Assembly]::LoadFrom($dll) | Out-Null
    $c = New-Object LibreHardwareMonitor.Hardware.Computer
    $c.IsCpuEnabled = $true
    $c.IsGpuEnabled = $true
    $c.IsMotherboardEnabled = $false
    $c.Open()
    $st.Lhm = $c
    Perf-Log 'lhm: 主线程兜底初始化完成'
  } catch { Perf-Log ('lhm: 兜底初始化失败 ' + $_.Exception.Message) }
}

# LHM 驱动被系统拦（Win11 把 winring0 列入不兼容驱动黑名单）时的兜底。
# 优先用 CIM 的 Win32_PerfFormattedData_*（与语言/计数器名无关，最稳），
# 再退到 Get-Counter。每 2 秒最多跑一次，避免拖慢界面。
function Update-FallbackSensors([bool]$needGpuLoad, [bool]$needCpuTemp) {
  try {
    $now = Get-Date
    if ($script:FbAt -and ($now - $script:FbAt).TotalSeconds -lt 2) { return }
    $script:FbAt = $now
    if ($needGpuLoad) {
      $got = $false
      # 1) CIM（推荐）：所有 GPU 引擎实例里最忙的那个
      try {
        $eng = @(Get-CimInstance -ClassName Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine -ErrorAction Stop)
        if ($eng.Count -gt 0) {
          $mx = ($eng | Measure-Object -Property UtilizationPercentage -Maximum).Maximum
          if ($null -ne $mx) {
            $script:FbGpuLoad = [int][math]::Min(100, [double]$mx)
            $got = $true
          }
        }
      } catch {}
      # 2) 退回 PDH
      if (-not $got) {
        try {
          $g = (Get-Counter '\GPU Engine(*)\Utilization Percentage' -ErrorAction Stop).CounterSamples |
               Measure-Object -Property CookedValue -Maximum
          if ($null -ne $g.Maximum) {
            $script:FbGpuLoad = [int][math]::Min(100, [double]$g.Maximum)
            $got = $true
          }
        } catch {}
      }
      if (-not $got) { Perf-Log 'fallback: GPU 占用两种方式都没读到' }
    }
    if ($needCpuTemp) {
      # 热区计数器（有则很准，没有就算了）
      try {
        $tz = @(Get-CimInstance -ClassName Win32_PerfFormattedData_Counters_ThermalZoneInformation -ErrorAction Stop)
        $best = -1
        foreach ($z in $tz) {
          $v = [double]$z.Temperature
          $c = $v
          if ($v -gt 2000 -and $v -lt 4000) { $c = ($v / 10.0) - 273.15 }
          elseif ($v -gt 200 -and $v -lt 400) { $c = $v - 273.15 }
          if ($c -gt $best -and $c -gt 5 -and $c -lt 115) { $best = $c }
        }
        if ($best -gt 0) { $script:FbCpuTemp = [math]::Round($best, 1) }
      } catch {}
      if ($null -eq $script:FbCpuTemp) {
        try {
          $samples = (Get-Counter '\Thermal Zone Information(*)\Temperature' -ErrorAction Stop).CounterSamples
          $best = -1
          foreach ($s in $samples) {
            $v = [double]$s.CookedValue
            $c = $v
            if ($v -gt 2000 -and $v -lt 4000) { $c = ($v / 10.0) - 273.15 }
            elseif ($v -gt 200 -and $v -lt 400) { $c = $v - 273.15 }
            if ($c -gt $best -and $c -gt 5 -and $c -lt 115) { $best = $c }
          }
          if ($best -gt 0) { $script:FbCpuTemp = [math]::Round($best, 1) }
        } catch {}
      }
    }
  } catch {}
}

function Update-LhmTemps($st) {
  $res = @{ cpu = -1; cpuClk = -1; cpuPow = -1; gpus = @(); loads = @(); volts = @(); powers = @(); mems = @(); clks = @() }
  try {
    if (-not $st.Lhm) { return $res }
    $cpuVals = @()
    $cpuClks = @()
    $cpuPows = @()
    $cpuPkgPow = -1
    $gpuT = @(); $gpuL = @(); $gpuV = @(); $gpuP = @(); $gpuM = @(); $gpuC = @()
    foreach ($hw in $st.Lhm.Hardware) {
      try { $hw.Update() } catch {}
      $ht = [string]$hw.HardwareType
      if ($ht -like '*Cpu*') {
        foreach ($sen in $hw.Sensors) {
          try {
            $stype = [string]$sen.SensorType
            if ($null -eq $sen.Value) { continue }
            if ($stype -eq 'Temperature') { $cpuVals += [double]$sen.Value }
            elseif ($stype -eq 'Clock') { $cpuClks += [double]$sen.Value }
            elseif ($stype -eq 'Power') {
              $cpuPows += [double]$sen.Value
              $nm2 = [string]$sen.Name
              if ($nm2 -eq 'Package' -or $nm2 -like '*Package*') { $cpuPkgPow = [double]$sen.Value }
            }
          } catch {}
        }
      } elseif ($ht -like '*Gpu*') {
        $tv = 0; $lv = -1; $vv = -1; $pv = -1; $mv = 0; $ck = -1
        $loadCands = @(); $loadOther = @()
        foreach ($sen in $hw.Sensors) {
          try {
            $stype = [string]$sen.SensorType
            $nm = [string]$sen.Name
            if ($null -eq $sen.Value) { continue }
            $val = [double]$sen.Value
            if ($stype -eq 'Temperature') {
              if ($nm -match 'GPU Core|GPU Hot Spot|GPU Diode') { if ($nm -eq 'GPU Core') { $tv = $val } elseif ($tv -le 0) { $tv = $val } }
              elseif ($tv -le 0 -and $nm -match 'GPU') { $tv = $val }
            } elseif ($stype -eq 'Load') {
              # 负载：不同驱动/笔记本叫法不同，先收集再挑
              if ($nm -eq 'GPU Core') { $loadCands += [double]$val }
              elseif ($nm -match 'Core|D3D|3D') { $loadCands += [double]$val }
              elseif ($nm -match 'Memory|Bus|Video|Encoder|Decoder|Power|Fan') { }
              else { $loadOther += [double]$val }
            } elseif ($stype -eq 'Voltage' -and $nm -eq 'GPU Core') { $vv = $val }
            elseif ($stype -eq 'Power' -and $nm -like 'GPU Package*') { $pv = $val }
            elseif ($stype -eq 'SmallData' -and $nm -eq 'GPU Memory Total') { $mv = $val }
            elseif ($stype -eq 'Clock' -and $nm -eq 'GPU Core') { $ck = $val }
          } catch {}
        }
        if ($loadCands.Count -gt 0) {
          $lv = [double](($loadCands | Measure-Object -Maximum).Maximum)
        } elseif ($loadOther.Count -gt 0) {
          $lv = [double](($loadOther | Measure-Object -Maximum).Maximum)
        }
        if ($tv -le 0) {
          $allT = @()
          foreach ($sen in $hw.Sensors) { try { if ([string]$sen.SensorType -eq 'Temperature' -and $null -ne $sen.Value) { $allT += [double]$sen.Value } } catch {} }
          if ($allT.Count -gt 0) { $tv = [double](($allT | Where-Object { $_ -gt 0 } | Measure-Object -Maximum).Maximum) }
        }
        $gpuT += $tv; $gpuL += $lv; $gpuV += $vv; $gpuP += $pv; $gpuM += $mv; $gpuC += $ck
      }
    }
    if (-not $script:LhmDiagDone) {
      $script:LhmDiagDone = $true
      try {
        $cntT = 0; $cntP = 0; $cntL = 0; $hwList = @()
        foreach ($hw2 in $st.Lhm.Hardware) {
          $hwList += ([string]$hw2.HardwareType + '/' + [string]$hw2.Name)
          foreach ($s2 in $hw2.Sensors) {
            $tp = [string]$s2.SensorType
            if ($tp -eq 'Temperature') { $cntT++ }
            elseif ($tp -eq 'Power') { $cntP++ }
            elseif ($tp -eq 'Load') { $cntL++ }
          }
        }
        Perf-Log ('lhm diag: hw=' + ($hwList -join ' | ') + ' temps=' + [string]$cntT + ' powers=' + [string]$cntP + ' loads=' + [string]$cntL)
      } catch {}
    }
    if ($cpuVals.Count -gt 0) {
      $best = ($cpuVals | Where-Object { $_ -gt 0 } | Measure-Object -Maximum).Maximum
      if ($null -ne $best) { $res.cpu = [math]::Round([double]$best, 1) }
    }
    # LHM 驱动加载失败（Win11 开了内存完整性时常见）→ CPU 温度为空，用 WMI 热区兜底
    if ($res.cpu -le 0) {
      try {
        $nowT = Get-Date
        if (-not $script:WmiThermalAt -or ($nowT - $script:WmiThermalAt).TotalSeconds -ge 15) {
          $script:WmiThermalAt = $nowT
          $tz = @(Get-CimInstance -Namespace 'root/WMI' -ClassName MSAcpi_ThermalZoneTemperature -ErrorAction SilentlyContinue)
          $bestT = -1
          foreach ($z in $tz) {
            try {
              $c2 = ([double]$z.CurrentTemperature - 2732.0) / 10.0
              if ($c2 -gt $bestT -and $c2 -lt 115) { $bestT = $c2 }
            } catch {}
          }
          $script:WmiThermal = $bestT
        }
        if ($script:WmiThermal -gt 0) { $res.cpu = [math]::Round([double]$script:WmiThermal, 1) }
      } catch {}
    }
    if ($cpuPkgPow -gt 0) { $res.cpuPow = [math]::Round($cpuPkgPow, 1) }
    elseif ($cpuPows.Count -gt 0) {
      $pbest = ($cpuPows | Where-Object { $_ -gt 0 } | Measure-Object -Maximum).Maximum
      if ($null -ne $pbest) { $res.cpuPow = [math]::Round([double]$pbest, 1) }
    }
    if ($cpuClks.Count -gt 0) {
      $cbest = ($cpuClks | Where-Object { $_ -gt 0 } | Measure-Object -Maximum).Maximum
      if ($null -ne $cbest) { $res.cpuClk = [math]::Round([double]$cbest, 0) }
    }
    $res.gpus = @($gpuT | Where-Object { $_ -gt 0 })
    # 保留 -1 占位，否则没有负载的 GPU 会被过滤掉，导致卡片错位
    $res.loads = @($gpuL)
    $res.volts = @($gpuV | Where-Object { $_ -gt 0 })
    $res.powers = @($gpuP | Where-Object { $_ -ge 0 })
    $res.mems = @($gpuM | Where-Object { $_ -gt 0 })
    $res.clks = @($gpuC | Where-Object { $_ -gt 0 })
  } catch {}
  return $res
}

# ── 4. 三态布局（唯一状态机）────────────────────────────────────────────────
$script:PerfMode = 'normal'
$script:PerfRect = $null

function Perf-Set-Mode([string]$mode) {
  $u = $script:PerfUI
  if (-not $u -or -not $u.win) { Perf-Log ('mode: 窗口还没建好，忽略 ' + $mode); return }
  $win = $u.win
  $prev = [string]$script:PerfMode
  if ($script:PerfLock -and $mode -ne 'mini') {
    Perf-Log ('mode: 记录中，禁止切到 ' + $mode)
    return
  }
  if ($prev -eq $mode) { Perf-Log ('mode: 已经是 ' + $mode + '，忽略'); return }
  Perf-Log ('mode: ' + $prev + ' -> ' + $mode)
  try {
    if ($prev -eq 'normal' -and $mode -ne 'normal') {
      $script:PerfRect = @{ l = [double]$win.Left; t = [double]$win.Top; w = [double]$win.Width; h = [double]$win.Height }
    }
    $wa = [System.Windows.SystemParameters]::WorkArea
    # 1) 尺寸 / 位置
    $shrinking = ($mode -eq 'mini' -and $prev -ne 'mini')
    if ($shrinking) { try { $win.Opacity = 0 } catch {} }
    if ($mode -eq 'mini') {
      $win.Width = 430
      $win.Height = 264
    } elseif ($mode -eq 'max') {
      $win.Width = [math]::Max(760, [math]::Round($wa.Width - 20))
      $win.Height = [math]::Max(540, [math]::Round($wa.Height - 20))
      $win.Left = [math]::Round($wa.Left + 10)
      $win.Top = [math]::Round($wa.Top + 10)
    } else {
      $r = $script:PerfRect
      if ($r) { $win.Width = $r.w; $win.Height = $r.h; $win.Left = $r.l; $win.Top = $r.t }
      else { $win.Width = 560; $win.Height = 760 }
    }
    if ($win.Left -lt $wa.Left) { $win.Left = $wa.Left }
    if ($win.Top -lt $wa.Top) { $win.Top = $wa.Top }
    if (($win.Left + $win.Width) -gt ($wa.Right + 1)) { $win.Left = [math]::Max($wa.Left, $wa.Right - $win.Width) }
    if (($win.Top + $win.Height) -gt ($wa.Bottom + 1)) { $win.Top = [math]::Max($wa.Top, $wa.Bottom - $win.Height) }

    # 2) 卡片显隐
    $isMini = ($mode -eq 'mini')
    $showMain = if ($isMini) { [System.Windows.Visibility]::Collapsed } else { [System.Windows.Visibility]::Visible }
    foreach ($c in $u.mainCards) { try { $c.Visibility = $showMain } catch {} }
    try { $u.fpsCard.border.Visibility = [System.Windows.Visibility]::Visible } catch {}
    try { $u.miniLine.Visibility = if ($isMini) { [System.Windows.Visibility]::Visible } else { [System.Windows.Visibility]::Collapsed } } catch {}
    try { $u.fpsPlot.canvas.Visibility = [System.Windows.Visibility]::Visible } catch {}

    # 3) CPU/GPU 温度列（只最大化显示）：UniformGrid 列数 2↔1
    $showTemp = ($mode -eq 'max')
    $cols = 1
    if ($showTemp) { $cols = 2 }
    $tempVis = if ($showTemp) { [System.Windows.Visibility]::Visible } else { [System.Windows.Visibility]::Collapsed }
    foreach ($m in $u.metricCards) {
      try { $m.grid.Columns = $cols } catch {}
      try { $m.right.Visibility = $tempVis } catch {}
    }

    # 4) 按钮高亮
    $miniBg = '#1b2456'; if ($isMini) { $miniBg = '#2f6fd0' }
    $maxBg = '#1b2456'; if ($mode -eq 'max') { $maxBg = '#2f6fd0' }
    try { $u.btnMini.Background = New-Brush $miniBg 1 } catch {}
    try { $u.btnMax.Background = New-Brush $maxBg 1 } catch {}

    # 记录按钮：最大化时出现；记录中一直出现（还要用它结束）
    try {
      if ($u.targetBar) {
        if ($mode -eq 'max') { $u.targetBar.Visibility = [System.Windows.Visibility]::Visible }
        else { $u.targetBar.Visibility = [System.Windows.Visibility]::Collapsed }
      }
      if ($u.btnRecord) {
        $showRec = (($mode -eq 'max') -or $script:PerfLock)
        if ($showRec) { $u.btnRecord.Visibility = [System.Windows.Visibility]::Visible }
        else { $u.btnRecord.Visibility = [System.Windows.Visibility]::Collapsed }
      }
      # 记录中藏掉会改形态的按钮，避免误触
      $lockVis = [System.Windows.Visibility]::Collapsed
      if ($script:PerfLock) {
        $u.btnMini.Visibility = $lockVis
        $u.btnMax.Visibility = $lockVis
        if ($u.btnMin) { $u.btnMin.Visibility = $lockVis }
        if ($u.btnClose) { $u.btnClose.Visibility = $lockVis }
      } else {
        $u.btnMini.Visibility = [System.Windows.Visibility]::Visible
        $u.btnMax.Visibility = [System.Windows.Visibility]::Visible
        if ($u.btnMin) { $u.btnMin.Visibility = [System.Windows.Visibility]::Visible }
        if ($u.btnClose) { $u.btnClose.Visibility = [System.Windows.Visibility]::Visible }
      }
    } catch {}

    $script:PerfMode = $mode
    Perf-Log ('mode: applied ' + $mode + ' ' + [int]$win.Width + 'x' + [int]$win.Height + ' @' + [int]$win.Left + ',' + [int]$win.Top)
    # 5) 立刻重画一次（尺寸变了，曲线要按新宽度重排）
    $tr0 = [System.Diagnostics.Stopwatch]::StartNew()
    Perf-Redraw $u
    $msRedraw = $tr0.ElapsedMilliseconds
    # 强制跑一次渲染，量出"用户真正感觉到"的耗时
    try { $win.Dispatcher.Invoke([System.Windows.Threading.DispatcherPriority]::Render, [System.Action]{ }) } catch {}
    Perf-Log ("mode: redraw " + [string]$msRedraw + " ms / rendered " + [string]$tr0.ElapsedMilliseconds + " ms")
    if ($shrinking) { try { $win.Opacity = 1 } catch {} }
  } catch {
    Perf-Log ('mode: 切换失败 ' + $_.Exception.Message + ' @ ' + $_.ScriptStackTrace)
  }
}

function Perf-Redraw($u) {
  try {
    if (-not $u) { return }
    if ($u.cpuCard) { Perf-Draw $u.cpuCard.load 100 0; Perf-Draw $u.cpuCard.temp 100 0 }
    foreach ($m in $u.metricCards) {
      Perf-Draw $m.load 100 0
      Perf-Draw $m.temp 100 0
    }
    Perf-Draw $u.fpsPlot 100 0
    Perf-Draw $u.memPlot 100 0
    Perf-Draw $u.netRx 1048576 0
    Perf-Draw $u.netTx 1048576 0
    Perf-Draw $u.powPlot 500 0
  } catch {}
}

function Perf-Toggle-Mini {
  if ($script:PerfMode -eq 'mini') { Perf-Set-Mode 'normal' } else { Perf-Set-Mode 'mini' }
}

function Perf-Toggle-Max {
  if ($script:PerfMode -eq 'max') { Perf-Set-Mode 'normal' } else { Perf-Set-Mode 'max' }
}

# 兼容旧名字（别的代码/事件可能还按这两个名字调用）
function Perf-Mini-Mode { Perf-Set-Mode 'mini' }
function Perf-Max-Mode { Perf-Set-Mode 'max' }

# ── 5. 打开窗口（先出窗口，数据后到）────────────────────────────────────────
# ── 一键优化：收工作集 / 清缓存 / （管理员时）清系统待命缓存 ──────────────
if (-not ('PerfTrim' -as [type])) {
  Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public class PerfTrim {
  [DllImport("psapi.dll", SetLastError = true)] static extern bool EmptyWorkingSet(IntPtr hProcess);
  [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(int access, bool inherit, int pid);
  [DllImport("kernel32.dll", SetLastError = true)] static extern bool CloseHandle(IntPtr h);
  [DllImport("ntdll.dll")] static extern int NtSetSystemInformation(int cls, ref int info, int len);
  public static bool Trim(int pid) {
    IntPtr h = OpenProcess(0x0100 | 0x1000, false, pid);
    if (h == IntPtr.Zero) { return false; }
    try { return EmptyWorkingSet(h); } finally { CloseHandle(h); }
  }
  public static bool ClearStandby() {
    try { int cmd = 4; return NtSetSystemInformation(80, ref cmd, 4) == 0; } catch { return false; }
  }
}
'@
}

function Perf-FreeMB() {
  try {
    $ms = [PerfNative]::MemStatus()
    if ($ms) { return [math]::Round([double]$ms[1] * (1.0 - ([double]$ms[0] / 100.0)), 0) }
  } catch {}
  return -1
}

function Perf-Optimize($u) {
  try {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $wsBefore = [math]::Round((Get-Process -Id $PID).WorkingSet64 / 1MB, 1)
    $freeBefore = Perf-FreeMB
    # 1) 先回收托管内存（GC），再把工作集还给系统
    try { [GC]::Collect(); [GC]::WaitForPendingFinalizers(); [GC]::Collect() } catch {}
    $dead = 0; $hit = 0
    try {
      $me = Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" | Where-Object { $_.CommandLine -and ($_.CommandLine -match 'desktop-pet.ps1' -or $_.CommandLine -match 'AIGirlsHub.ps1') }
      foreach ($pr in @($me)) {
        try { if ([PerfTrim]::Trim([int]$pr.ProcessId)) { $hit++ } else { $dead++ } } catch { $dead++ }
      }
    } catch {}
    # 2) 系统待命缓存（需要管理员；普通权限就跳过，不弹 UAC）
    $isAdmin = $false
    try { $isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator) } catch {}
    $standbyOk = $false
    if ($isAdmin) { try { $standbyOk = [PerfTrim]::ClearStandby() } catch {} }
    Start-Sleep -Milliseconds 450
    $wsAfter = [math]::Round((Get-Process -Id $PID).WorkingSet64 / 1MB, 1)
    $freeAfter = Perf-FreeMB
    $freed = [math]::Round($wsBefore - $wsAfter, 1)
    if ($freed -lt 0) { $freed = 0 }
    $msg = "优化完成：本工具内存 " + [string]$wsBefore + " → " + [string]$wsAfter + " MB（释放 " + [string]$freed + " MB）"
    if ($freeBefore -gt 0 -and $freeAfter -gt 0) {
      $msg = $msg + "；系统可用 " + [string][math]::Round($freeBefore / 1024.0, 1) + " → " + [string][math]::Round($freeAfter / 1024.0, 1) + " GB"
    }
    if ($standbyOk) { $msg = $msg + "；已清理系统待命缓存" }
    elseif (-not $isAdmin) { $msg = $msg + "（管理员模式可额外清理系统缓存）" }
    try { Show-PetAlert $u.st $msg 12 } catch {}
    try {
      if ($u -and $u.btnOpt) {
        $u.btnOpt.Content = "✓ 释放 " + [string][int]$freed + " MB"
        $tBtn = New-Object System.Windows.Threading.DispatcherTimer
        $tBtn.Interval = [TimeSpan]::FromSeconds(6)
        $tBtn.Tag = $u.btnOpt
        $tBtn.add_Tick({ param($s2, $e2) try { $s2.Stop(); $s2.Tag.Content = "⚡ 优化" } catch {} })
        $tBtn.Start()
      }
    } catch {}
    Perf-Log ("optimize: " + $msg + "  trimmed=" + [string]$hit + " skipped=" + [string]$dead + " admin=" + [string]$isAdmin + " " + [string]$sw.ElapsedMilliseconds + "ms")
  } catch { Perf-Log ("optimize: 失败 " + $_.Exception.Message) }
}

function Open-Performance($st) {
  try {
    if ($script:PerfUI -and $script:PerfUI.win) {
      try { $script:PerfUI.win.Activate() } catch {}
      return
    }
    $t0 = [System.Diagnostics.Stopwatch]::StartNew()
    Perf-Log 'open: begin'

    Perf-Log ('open: win obj ' + $t0.ElapsedMilliseconds)
    $win = New-Object System.Windows.Window
    $win.WindowStyle = [System.Windows.WindowStyle]::None
    # 分层窗口(AllowsTransparency)在 4K 上放大缩小时会掉帧/留下残影，这里用不透明窗
    $win.AllowsTransparency = $false
    $win.Background = New-Brush '#0d1530' 1
    $win.ShowInTaskbar = $true
    $win.Title = [string]$st.Cfg.name + (T 'perfTitle')
    $win.Topmost = $true
    $win.ResizeMode = [System.Windows.ResizeMode]::NoResize
    $win.Width = 560
    $win.Height = 760

    $border = New-Object System.Windows.Controls.Border
    # 窗口本身是不透明方角窗：内框也用方角，四角才不会露出窗口底色
    $border.CornerRadius = New-Object System.Windows.CornerRadius(0)
    $border.Background = New-Brush '#0d1530' 0.98
    $border.BorderThickness = New-Object System.Windows.Thickness(1.5)
    $border.BorderBrush = New-Brush '#6ff7ff' 0.9
    $border.Padding = New-Object System.Windows.Thickness(12)
    $win.Content = $border

    $root = New-Object System.Windows.Controls.Grid
    $border.Child = $root
    $r0 = New-Object System.Windows.Controls.RowDefinition
    $r0.Height = [System.Windows.GridLength]::Auto
    $r1 = New-Object System.Windows.Controls.RowDefinition
    $r1.Height = [System.Windows.GridLength]::Auto
    $r2 = New-Object System.Windows.Controls.RowDefinition
    $r2.Height = New-Object System.Windows.GridLength(1, [System.Windows.GridUnitType]::Star)
    [void]$root.RowDefinitions.Add($r0)
    [void]$root.RowDefinitions.Add($r1)
    [void]$root.RowDefinitions.Add($r2)

    # 标题栏：标题 + [小窗][最大化][−][✕]
    $titleBar = New-Object System.Windows.Controls.Border
    $titleBar.Background = [System.Windows.Media.Brushes]::Transparent
    $titleBar.Margin = New-Object System.Windows.Thickness(0, 0, 0, 8)
    $titleGrid = New-Object System.Windows.Controls.Grid
    $titleText = New-Object System.Windows.Controls.TextBlock
    $titleText.Text = '⚡ 性能监控 · ' + [string]$st.Cfg.name
    $titleText.FontSize = 17
    $titleText.FontWeight = [System.Windows.FontWeights]::SemiBold
    $titleText.Foreground = New-Brush '#6ff7ff' 1
    $titleText.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
    $titleText.TextTrimming = [System.Windows.TextTrimming]::CharacterEllipsis
    [void]$titleGrid.Children.Add($titleText)

    $btnStack = New-Object System.Windows.Controls.StackPanel
    $btnStack.Orientation = [System.Windows.Controls.Orientation]::Horizontal
    $btnStack.HorizontalAlignment = [System.Windows.HorizontalAlignment]::Right
    $btnStack.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
    $btnStack.Margin = New-Object System.Windows.Thickness(0)

    $btnMini = New-RoundButton (T 'miniMode') '#1b2456' '#e6f7ff' 26 9
    $btnMini.Width = 56; $btnMini.Height = 28
    $btnMini.Margin = New-Object System.Windows.Thickness(0, 0, 6, 0)
    $btnMini.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
    $btnMini.add_MouseLeftButtonUp({ param($sender, $e) try { $e.Handled = $true; Perf-Toggle-Mini } catch { Perf-Log ('btn mini: ' + $_.Exception.Message) } })
    [void]$btnStack.Children.Add($btnMini)

    $btnMax = New-RoundButton (T 'maxMode') '#1b2456' '#e6f7ff' 26 9
    $btnMax.Width = 62; $btnMax.Height = 28
    $btnMax.Margin = New-Object System.Windows.Thickness(0, 0, 6, 0)
    $btnMax.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
    $btnMax.add_MouseLeftButtonUp({ param($sender, $e) try { $e.Handled = $true; Perf-Toggle-Max } catch { Perf-Log ('btn max: ' + $_.Exception.Message) } })
    [void]$btnStack.Children.Add($btnMax)

    $btnOpt = New-RoundButton '⚡ 优化' '#1b2456' '#e6f7ff' 26 9
    $btnOpt.Width = 64; $btnOpt.Height = 28
    $btnOpt.Margin = New-Object System.Windows.Thickness(0, 0, 6, 0)
    $btnOpt.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
    $btnOpt.ToolTip = "把本工具闲置的内存还给系统；下次切换/打开会略慢一点（管理员模式还会顺手清理系统待命缓存）"
    $btnOpt.add_MouseLeftButtonDown({ param($sender, $e) try { $e.Handled = $true } catch {} })
    $btnOpt.add_MouseLeftButtonUp({ param($sender, $e) try { $e.Handled = $true; Perf-Optimize $script:PerfUI } catch { Perf-Log ('btn opt: ' + $_.Exception.Message) } })
    [void]$btnStack.Children.Add($btnOpt)
    $btnRecord = New-RoundButton (T 'startRecord') '#1b2456' '#e6f7ff' 26 9
    $btnRecord.Width = 72; $btnRecord.Height = 28
    $btnRecord.Margin = New-Object System.Windows.Thickness(0, 0, 6, 0)
    $btnRecord.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
    $btnRecord.Visibility = [System.Windows.Visibility]::Collapsed
    $btnRecord.add_MouseLeftButtonDown({ param($sender, $e) try { $e.Handled = $true } catch {} })
    $btnRecord.add_MouseLeftButtonUp({ param($sender, $e) try { $e.Handled = $true; Perf-Record-Toggle $script:PerfUI } catch { Perf-Log ('btn record: ' + $_.Exception.Message) } })
    [void]$btnStack.Children.Add($btnRecord)

    $minBtn = New-RoundButton '−' '#1b2456' '#e6f7ff' 28 9
    $minBtn.Width = 34; $minBtn.Height = 28
    $minBtn.Margin = New-Object System.Windows.Thickness(0, 0, 6, 0)
    $minBtn.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
    try { $minBtn.Child.FontSize = 14; $minBtn.Child.FontFamily = New-Object System.Windows.Media.FontFamily('Segoe UI Symbol') } catch {}
    $minBtn.add_MouseLeftButtonUp({ param($sender, $e) try { $e.Handled = $true; $script:PerfUI.win.WindowState = [System.Windows.WindowState]::Minimized } catch {} })
    [void]$btnStack.Children.Add($minBtn)

    $closeBtn = New-RoundButton '✕' '#1b2456' '#e6f7ff' 28 9
    $closeBtn.Width = 34; $closeBtn.Height = 28
    $closeBtn.Margin = New-Object System.Windows.Thickness(0, 0, 0, 0)
    $closeBtn.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
    try { $closeBtn.Child.FontSize = 14; $closeBtn.Child.FontFamily = New-Object System.Windows.Media.FontFamily('Segoe UI Symbol') } catch {}
    $closeBtn.add_MouseLeftButtonUp({
      param($sender, $e)
      try {
        $e.Handled = $true
        if ($script:PerfLock) { Perf-Log 'close: 记录中，先点「结束记录」'; return }
        try { $uu = $script:PerfUI; if ($uu -and $uu.timer) { $uu.timer.Stop() } } catch {}
        try { $script:PerfSensor.stop = $true } catch {}
        $script:PerfUI.win.Close()
      } catch {}
    })
    [void]$btnStack.Children.Add($closeBtn)

    # 标题栏整块可拖动 —— 按钮必须先吃掉 MouseDown，否则拖动会 CaptureMouse，
    # 随后的 MouseUp 被标题栏接手，按钮的 click 永远不触发（上一版就是这个坑）
    foreach ($b in @($btnMini, $btnMax, $btnRecord, $minBtn, $closeBtn)) {
      $b.add_MouseLeftButtonDown({ param($sender, $e) try { $e.Handled = $true } catch {} })
    }

    [void]$titleGrid.Children.Add($btnStack)
    $titleBar.Child = $titleGrid
    [System.Windows.Controls.Grid]::SetRow($titleBar, 0)
    [void]$root.Children.Add($titleBar)

    Perf-Log ('open: shell built ' + $t0.ElapsedMilliseconds)
    # 监控软件栏（只有最大化时显示）：选一个正在运行的软件，就只记它的帧率
    $targetBar = New-Object System.Windows.Controls.StackPanel
    $targetBar.Orientation = [System.Windows.Controls.Orientation]::Horizontal
    $targetBar.Margin = New-Object System.Windows.Thickness(0, 0, 0, 8)
    $targetBar.Visibility = [System.Windows.Visibility]::Collapsed
    $tgtLabel = New-Object System.Windows.Controls.TextBlock
    $tgtLabel.Text = (T 'recTarget') + '：'
    $tgtLabel.FontSize = 12.5
    $tgtLabel.Foreground = New-Brush '#9fc3e0' 1
    $tgtLabel.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
    [void]$targetBar.Children.Add($tgtLabel)
    $targetCombo = New-Object System.Windows.Controls.ComboBox
    $targetCombo.Width = 330
    $targetCombo.Height = 26
    $targetCombo.FontSize = 12
    $targetCombo.Margin = New-Object System.Windows.Thickness(0, 0, 8, 0)
    [void]$targetBar.Children.Add($targetCombo)
    $diskLabel = New-Object System.Windows.Controls.TextBlock
    $diskLabel.Text = '  硬盘：'
    $diskLabel.FontSize = 12.5
    $diskLabel.Foreground = New-Brush '#9fc3e0' 1
    $diskLabel.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
    [void]$targetBar.Children.Add($diskLabel)
    $diskCombo = New-Object System.Windows.Controls.ComboBox
    $diskCombo.Width = 120
    $diskCombo.Height = 26
    $diskCombo.FontSize = 12
    $diskCombo.Margin = New-Object System.Windows.Thickness(0, 0, 8, 0)
    try {
      $drvList = @([System.IO.DriveInfo]::GetDrives() | Where-Object { $_.DriveType -eq [System.IO.DriveType]::Fixed } | ForEach-Object { $_.Name.Substring(0, 2) } | Sort-Object -Unique)
    } catch { $drvList = @('C:') }
    if (-not $drvList -or $drvList.Count -eq 0) { $drvList = @('C:') }
    foreach ($dv in $drvList) { [void]$diskCombo.Items.Add($dv) }
    $diskCombo.SelectedIndex = 0
    [void]$targetBar.Children.Add($diskCombo)

    $btnRefreshApps = New-RoundButton (T 'recRefresh') '#1b2456' '#e6f7ff' 26 10
    $btnRefreshApps.Width = 62; $btnRefreshApps.Height = 26
    $btnRefreshApps.Margin = New-Object System.Windows.Thickness(0, 0, 10, 0)
    $btnRefreshApps.add_MouseLeftButtonDown({ param($sender, $e) try { $e.Handled = $true } catch {} })
    $btnRefreshApps.add_MouseLeftButtonUp({ param($sender, $e) try { $e.Handled = $true; Perf-Fill-AppList $script:PerfUI } catch {} })
    [void]$targetBar.Children.Add($btnRefreshApps)
    $tgtHint = New-Object System.Windows.Controls.TextBlock
    $tgtHint.Text = (T 'recTargetTxt')
    $tgtHint.FontSize = 11
    $tgtHint.Foreground = New-Brush '#7f97b3' 1
    $tgtHint.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
    [void]$targetBar.Children.Add($tgtHint)
    [System.Windows.Controls.Grid]::SetRow($targetBar, 1)
    [void]$root.Children.Add($targetBar)

    $scroll = New-Object System.Windows.Controls.ScrollViewer
    # 滚动条太丑：隐藏掉，只留鼠标滚轮滚动
    $scroll.VerticalScrollBarVisibility = [System.Windows.Controls.ScrollBarVisibility]::Hidden
    $scroll.HorizontalScrollBarVisibility = [System.Windows.Controls.ScrollBarVisibility]::Disabled
    [System.Windows.Controls.Grid]::SetRow($scroll, 2)
    [void]$root.Children.Add($scroll)
    $cards = New-Object System.Windows.Controls.StackPanel
    $scroll.Content = $cards

    # ── 帧率卡 ──
    $fpsCard = New-PerfCard '帧率'
    $fpsText = Add-PerfLine $fpsCard '当前界面 — 帧' 26
    try { $fpsText.FontFamily = New-Object System.Windows.Media.FontFamily('Segoe UI Symbol'); $fpsText.Foreground = New-Brush '#6ff7ff' 1; $fpsText.TextWrapping = [System.Windows.TextWrapping]::NoWrap } catch {}
    $fpsPlot = New-PerfPlot $fpsCard.stack 84 '#6ff7ff'
    $miniLine = New-Object System.Windows.Controls.TextBlock
    $miniLine.Text = 'CPU —   GPU —'
    $miniLine.FontSize = 13
    $miniLine.FontFamily = New-Object System.Windows.Media.FontFamily('Consolas, Microsoft YaHei')
    $miniLine.Foreground = New-Brush '#6ff7ff' 1
    $miniLine.TextWrapping = [System.Windows.TextWrapping]::Wrap
    $miniLine.Margin = New-Object System.Windows.Thickness(0, 6, 0, 0)
    $miniLine.Visibility = [System.Windows.Visibility]::Collapsed
    [void]$fpsCard.stack.Children.Add($miniLine)
    [void]$cards.Children.Add($fpsCard.border)

    # ── CPU 卡 ──
    $cpuCard = New-PerfMetricCard 'CPU'
    $cpuName = Add-PerfLine $cpuCard.card '正在读取…' 15
    $cpuDetail = Add-PerfLine $cpuCard.card '占用 —   温度 —' 12
    [void]$cpuCard.card.stack.Children.Add($cpuCard.grid)
    [void]$cards.Children.Add($cpuCard.card.border)

    # ── GPU 卡（先建 1 张，硬件信息回来再补）──
    $gpuHost = New-Object System.Windows.Controls.StackPanel
    [void]$cards.Children.Add($gpuHost)
    $metricCards = New-Object System.Collections.ArrayList
    [void]$metricCards.Add($cpuCard)

    $gpuCards = New-Object System.Collections.ArrayList
    $gpu0 = New-PerfMetricCard 'GPU'
    $gpu0Name = Add-PerfLine $gpu0.card '正在读取…' 15
    $gpu0Detail = Add-PerfLine $gpu0.card '占用 —   温度 —' 12
    [void]$gpu0.card.stack.Children.Add($gpu0.grid)
    [void]$gpuHost.Children.Add($gpu0.card.border)
    [void]$gpuCards.Add(@{ metric = $gpu0; name = $gpu0Name; detail = $gpu0Detail })
    [void]$metricCards.Add($gpu0)

    # ── 内存卡 ──
    $memCard = New-PerfCard '内存'
    $memText = Add-PerfLine $memCard '正在读取…' 15
    $memPlot = New-PerfPlot $memCard.stack 52 '#6ff7ff'
    [void]$cards.Children.Add($memCard.border)

    # ── 显示器卡 ──
    $dispCard = New-PerfCard '显示器'
    $dispText = Add-PerfLine $dispCard '正在读取…' 13
    [void]$cards.Children.Add($dispCard.border)

    # ── 网络卡 ──
    $netCard = New-PerfCard '网络'
    $netText = Add-PerfLine $netCard '↑ 0 KB/s    ↓ 0 KB/s' 14
    $netRx = New-PerfPlot $netCard.stack 40 '#6ff7ff'
    $netTx = New-PerfPlot $netCard.stack 40 '#ff9f43'
    [void]$cards.Children.Add($netCard.border)

    # ── 功耗卡 ──
    $powCard = New-PerfCard '功耗'
    $powText = Add-PerfLine $powCard '当前 — W / 峰值 — W' 14
    $powPlot = New-PerfPlot $powCard.stack 46 '#a0ffcf'
    [void]$cards.Children.Add($powCard.border)

    Perf-Log ('open: cards built ' + $t0.ElapsedMilliseconds)
    $ui = @{
      win = $win
      st = $st
      title = $titleText
      fpsCard = $fpsCard
      fpsText = $fpsText
      fpsPlot = $fpsPlot
      miniLine = $miniLine
      cpuCard = $cpuCard
      cpuName = $cpuName
      cpuDetail = $cpuDetail
      gpuHost = $gpuHost
      gpuCards = $gpuCards
      memCard = $memCard
      memText = $memText
      memPlot = $memPlot
      dispCard = $dispCard
      dispText = $dispText
      netCard = $netCard
      netText = $netText
      netRx = $netRx
      netTx = $netTx
      powCard = $powCard
      powText = $powText
      powPlot = $powPlot
      metricCards = $metricCards
      mainCards = @($cpuCard.card.border, $gpuHost, $memCard.border, $dispCard.border, $netCard.border, $powCard.border)
      btnMini = $btnMini
      btnMax = $btnMax
      btnRecord = $btnRecord
      targetBar = $targetBar
      targetCombo = $targetCombo
      diskCombo = $diskCombo
      diskList = @($drvList)
      targetList = @(@{ pid = 0; name = '' })
      btnMin = $minBtn
      btnOpt = $btnOpt
      btnClose = $closeBtn
      rec = $null
      btnStack = $btnStack
      mini = $false
      ticks = 0
      gameFps = 0
      cpuTemp = -1
      cpuPct = -1
      memPct = -1
      memTotalMB = 0
      memFreq = ''
      fpsAll = New-Object System.Collections.ArrayList
      low1 = 0
      fpsFile = ''
      lastRx = -1
      lastTx = -1
      lastTick = [DateTime]::Now
      powPeak = 0
      glMode = $false
      bgBusy = $false
    }
    $script:PerfUI = $ui
    $script:PerfMode = 'normal'
    # 初始就是普通态：温度列收起（UniformGrid 只留 1 列）
    foreach ($m in $metricCards) { try { $m.grid.Columns = 1; $m.right.Visibility = [System.Windows.Visibility]::Collapsed } catch {} }

    # 拖动
    $drag = @{ on = $false; sx = 0; sy = 0; wx = 0.0; wy = 0.0 }
    $titleBar.Tag = @{ win = $win; drag = $drag; btns = $btnStack }
    $titleBar.Add_MouseLeftButtonDown({
      param($sender, $e)
      try {
        $tg = $sender.Tag; $w = $tg.win; $d = $tg.drag
        if ($tg.btns -and $tg.btns.IsMouseOver) { return }
        if ([string]$script:PerfMode -eq 'max') { Perf-Log 'drag: 最大化状态下不拖'; return }
        $p = $sender.PointToScreen($e.GetPosition($sender))
        $d.on = $true; $d.sx = $p.X; $d.sy = $p.Y; $d.wx = $w.Left; $d.wy = $w.Top
        try { $d.dpi = [System.Windows.Media.VisualTreeHelper]::GetDpi($w) } catch { $d.dpi = $null }
        [void]$sender.CaptureMouse(); $e.Handled = $true
      } catch {}
    })
    $titleBar.Add_MouseMove({
      param($sender, $e)
      try {
        $tg = $sender.Tag; $w = $tg.win; $d = $tg.drag
        if (-not $d.on) { return }
        $p = $sender.PointToScreen($e.GetPosition($sender))
        $dpi = $d.dpi
        if ($null -eq $dpi) { $dpi = [System.Windows.Media.VisualTreeHelper]::GetDpi($w) }
        $dx = ($p.X - $d.sx) / $dpi.DpiScaleX; $dy = ($p.Y - $d.sy) / $dpi.DpiScaleY
        $wa = [System.Windows.SystemParameters]::WorkArea
        $nl = $d.wx + $dx; $nt = $d.wy + $dy
        if ($nl -lt $wa.Left) { $nl = $wa.Left }
        if ($nt -lt $wa.Top) { $nt = $wa.Top }
        if ($nl -gt ($wa.Right - $w.Width)) { $nl = $wa.Right - $w.Width }
        if ($nt -gt ($wa.Bottom - $w.Height)) { $nt = $wa.Bottom - $w.Height }
        $w.Left = $nl; $w.Top = $nt
      } catch {}
    })
    $titleBar.Add_MouseLeftButtonUp({
      param($sender, $e)
      try { [void]$sender.ReleaseMouseCapture(); $sender.Tag.drag.on = $false; $e.Handled = $true } catch {}
    })

    # 定位：默认贴在宠物窗口左边
    $wa = [System.Windows.SystemParameters]::WorkArea
    $left = [double]($st.Win.Left - 580)
    if ($left -lt $wa.Left) { $left = [double]($st.Win.Left + $st.Win.Width + 8) }
    if (($left + $win.Width) -gt $wa.Right) { $left = [double]($wa.Right - $win.Width) }
    $top = [double]($st.Win.Top + $st.Win.Height - $win.Height)
    if ($top -lt $wa.Top) { $top = [double]$wa.Top }
    if (($top + $win.Height) -gt $wa.Bottom) { $top = [double]($wa.Bottom - $win.Height) }
    $win.Left = $left; $win.Top = $top

    # 关闭清理
    $win.Add_Closed({
      param($sender, $e)
      try {
        $u = $script:PerfUI
        if ($u -and $u.timer) { $u.timer.Stop() }
        if ($u -and $u.poll) { $u.poll.Stop() }
        if ($u -and $u.dbg) { $u.dbg.Stop() }
        if ($u -and $u.render) { [System.Windows.Media.CompositionTarget]::remove_Rendering($u.render) }
        try { $u = $script:PerfUI; if ($u -and $u.lhmTimer) { $u.lhmTimer.Stop() } } catch {}
        try { if ($u -and $u.bg) { $u.bg.Dispose() } } catch {}
        try { Set-Content -LiteralPath (Join-Path $env:TEMP 'dsh-ai-hub-fps.stop') -Value 'stop' -Encoding ASCII } catch {}
        $script:PerfUI = $null
        $script:PerfMode = 'normal'
        try { $script:PerfSensor.stop = $true } catch {}
        Perf-Log 'closed'
      } catch {}
    })

    # 每秒采样
    $ui.render = [System.EventHandler]{ param($s, $e) try { $script:PerfFrames += 1 } catch {} }
    $script:PerfFrames = 0
    try { [System.Windows.Media.CompositionTarget]::add_Rendering($ui.render) } catch {}
    # 计数器类型在后台编译（见 Perf-Bootstrap）；这里只预热一次调用
    try { if ('PerfNative' -as [type]) { [void][PerfNative]::CpuPercent() } } catch {}

    $timer = New-Object System.Windows.Threading.DispatcherTimer
    $timer.Interval = [TimeSpan]::FromSeconds(1)
    $timer.Tag = $ui
    $timer.add_Tick({ param($sender, $e) try { $tt = $sender.Tag; if ($tt.busy) { return }; $tt.busy = $true; $swTk = [System.Diagnostics.Stopwatch]::StartNew(); try { Perf-Tick $tt } finally { $tt.busy = $false; if ($swTk.ElapsedMilliseconds -gt 120) { Perf-Log ('tick slow: ' + [string]$swTk.ElapsedMilliseconds + ' ms mode=' + [string]$script:PerfMode) } } } catch { Perf-Log ('tick: ' + $_.Exception.Message) } })
    $ui.timer = $timer

    Perf-Log ('open: before show ' + $t0.ElapsedMilliseconds)
    Perf-Fill-AppList $ui
    $win.Show()
    Perf-Log ('open: shown in ' + $t0.ElapsedMilliseconds + ' ms')

    # 窗口先画出来，再做重活（WMI / LHM / fps 监视器都扔到后台）
    $boot = New-Object System.Windows.Threading.DispatcherTimer
    $boot.Interval = [TimeSpan]::FromMilliseconds(70)
    $boot.Tag = $ui
    $boot.add_Tick({ param($sender, $e) try { $sender.Stop(); Perf-Bootstrap $sender.Tag } catch { Perf-Log ('bootstrap: ' + $_.Exception.Message) } })
    $boot.Start()
    $ui.boot = $boot
    # 验收用：AIHUB_OPT_TEST=1 时窗口出来后自动点一次「优化」
    try {
      if ($env:AIHUB_OPT_TEST -eq '1') {
        $optT = New-Object System.Windows.Threading.DispatcherTimer
        $optT.Interval = [TimeSpan]::FromSeconds(5)
        $optT.Tag = $ui
        $optT.add_Tick({ param($s2, $e2) try { $s2.Stop(); Perf-Optimize $s2.Tag } catch { Perf-Log ('opt test: ' + $_.Exception.Message) } })
        $optT.Start()
      }
    } catch {}
    $timer.Start()

    # 验收用：AIHUB_PERF_MODES=mini,max,normal 时每 2.5 秒按顺序切模式
    try {
      $seq = [string]$env:AIHUB_PERF_MODES
      if ($seq) {
        $steps = @($seq.Split(','))
        $dbg = New-Object System.Windows.Threading.DispatcherTimer
        $ms = 2500
        try { if ($env:AIHUB_PERF_MODES_MS) { $ms = [int]$env:AIHUB_PERF_MODES_MS } } catch {}
        $dbg.Interval = [TimeSpan]::FromMilliseconds($ms)
        $dbg.Tag = @{ steps = $steps; i = 0; st = $st; u = $ui }
        $dbg.add_Tick({
          param($sender, $e)
          try {
            $t = $sender.Tag
            Perf-Log ('debug: tick i=' + [string]$t.i + '/' + [string]$t.steps.Count)
            if ($t.i -ge $t.steps.Count) { $sender.Stop(); return }
            $m = [string]$t.steps[$t.i]
            $t.i = $t.i + 1
            Perf-Log ('debug: 执行 ' + $m)
            if ($m -eq 'close') { try { $script:PerfUI.win.Close() } catch { Perf-Log ('debug close: ' + $_.Exception.Message) } }
            elseif ($m -eq 'record') { try { Perf-Record-Toggle $t.u } catch { Perf-Log ('debug record: ' + $_.Exception.Message) } }
            elseif ($m -eq 'open') { try { Open-Performance $t.st } catch { Perf-Log ('debug open: ' + $_.Exception.Message) } }
            else { Perf-Set-Mode $m }
          } catch { Perf-Log ('debug: ' + $_.Exception.Message) }
        })
        $dbg.Start()
        $ui.dbg = $dbg
      }
    } catch { Perf-Log ('debug hook: ' + $_.Exception.Message) }
  } catch {
    Perf-Log ('open: 失败 ' + $_.Exception.Message + ' @ ' + $_.ScriptStackTrace)
  }
}

# ── 6. 后台初始化（WMI + LHM + fps 监视器）──────────────────────────────────
function Perf-Bootstrap($u) {
  try {
    if (-not $u -or -not $u.win) { return }
    $u.ticks = 0
    Perf-Log 'bootstrap: begin'
    [void](Perf-InitNative)
    $lhmDir = Join-Path $env:LOCALAPPDATA 'DSH-AI-Widget-Hub\lhm'
    $assetRoot = [string]$script:AssetRoot

    $sb = {
      param($d, $asset)
      $out = @{ ok = $true; cpu = $null; memTotalMB = 0; memSpeed = 0; gpus = @(); mons = @(); lhm = $null; lhmErr = '' }
      try {
        $c = Get-CimInstance Win32_Processor -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($c) { $out.cpu = @{ name = ([string]$c.Name).Trim(); cores = [int]$c.NumberOfCores; threads = [int]$c.NumberOfLogicalProcessors; mhz = [int]$c.MaxClockSpeed; load = [int]$c.LoadPercentage } }
      } catch {}
      try {
        $os = Get-CimInstance Win32_OperatingSystem -ErrorAction Stop
        $out.memTotalMB = [math]::Round([double]$os.TotalVisibleMemorySize / 1KB, 0)
        $out.memFreeMB = [math]::Round([double]$os.FreePhysicalMemory / 1KB, 0)
      } catch {}
      try {
        $rams = @(Get-CimInstance Win32_PhysicalMemory -ErrorAction SilentlyContinue)
        if ($rams.Count -gt 0) { $out.memSpeed = [int](($rams | ForEach-Object { [int]$_.Speed } | Measure-Object -Maximum).Maximum) }
      } catch {}
      try {
        $out.gpus = @(Get-CimInstance Win32_VideoController -ErrorAction SilentlyContinue | Where-Object { $_.Name -and $_.Name -notlike '*Microsoft Basic*' } | ForEach-Object {
          @{ name = ([string]$_.Name).Trim(); vram = [double]$_.AdapterRAM; driver = [string]$_.DriverVersion; w = [int]$_.CurrentHorizontalResolution; h = [int]$_.CurrentVerticalResolution; rate = [int]$_.CurrentRefreshRate }
        })
      } catch {}
      try {
        $out.mons = @(Get-CimInstance Win32_DesktopMonitor -ErrorAction SilentlyContinue | ForEach-Object { @{ w = [int]$_.ScreenWidth; h = [int]$_.ScreenHeight } })
      } catch {}
      # 磁盘读写计数器（PDH：LogicalDisk 实例名是 "C:" 这种）
      try {
        $out.disks = @{}
        $drvs = @([System.IO.DriveInfo]::GetDrives() | Where-Object { $_.DriveType -eq [System.IO.DriveType]::Fixed } | ForEach-Object { $_.Name.Substring(0, 2) } | Sort-Object -Unique)
        foreach ($dv in $drvs) {
          try {
            $r = New-Object System.Diagnostics.PerformanceCounter('LogicalDisk', 'Disk Read Bytes/sec', $dv)
            $w = New-Object System.Diagnostics.PerformanceCounter('LogicalDisk', 'Disk Write Bytes/sec', $dv)
            [void]$r.NextValue()
            [void]$w.NextValue()
            $out.disks[$dv] = @{ read = $r; write = $w }
          } catch {}
        }
      } catch { $out.diskErr = $_.Exception.Message }

      # LHM：先加载依赖，再加载主库（不用 AssemblyResolve，避免后台线程没有 runspace）
      try {
        if (-not (Test-Path (Join-Path $d 'LibreHardwareMonitorLib.dll'))) {
          New-Item -ItemType Directory -Force -Path $d | Out-Null
          Copy-Item (Join-Path $asset 'lhm\*') $d -Recurse -Force -ErrorAction SilentlyContinue
        }
        $dll = Join-Path $d 'LibreHardwareMonitorLib.dll'
        if (Test-Path $dll) {
          Get-ChildItem $d -Filter *.dll | Unblock-File -ErrorAction SilentlyContinue
          $hid = Join-Path $d 'HidSharp.dll'
          if (Test-Path $hid) { [System.Reflection.Assembly]::LoadFrom($hid) | Out-Null }
          [System.Reflection.Assembly]::LoadFrom($dll) | Out-Null
          $comp = New-Object LibreHardwareMonitor.Hardware.Computer
          $comp.IsCpuEnabled = $true
          $comp.IsGpuEnabled = $true
          $comp.IsMotherboardEnabled = $false
          $comp.Open()
          $out.lhm = $comp
        } else { $out.lhmErr = 'dll missing' }
      } catch { $out.lhmErr = $_.Exception.Message }
      return $out
    }

    $psRun = [powershell]::Create()
    [void]$psRun.AddScript($sb.ToString()).AddArgument($lhmDir).AddArgument($assetRoot)
    $u.bg = $psRun
    $u.bgAsync = $psRun.BeginInvoke()
    $u.bgBusy = $true

    $poll = New-Object System.Windows.Threading.DispatcherTimer
    $poll.Interval = [TimeSpan]::FromMilliseconds(120)
    $poll.Tag = $u
    $poll.add_Tick({
      param($sender, $e)
      $u2 = $sender.Tag
      try {
        if (-not $u2 -or -not $u2.bgAsync) { $sender.Stop(); return }
        if (-not $u2.bgAsync.IsCompleted) { return }
        $sender.Stop()
        $u2.bgBusy = $false
        $res = @($u2.bg.EndInvoke($u2.bgAsync))
        if ($res.Count -gt 0 -and $res[0]) { Perf-Apply-Facts $u2 $res[0] }
    try { Start-PerfFallbackSampler } catch {}
        Perf-Log 'bootstrap: done'
      } catch { Perf-Log ('bootstrap poll: ' + $_.Exception.Message) }
    })
    $u.poll = $poll
    $poll.Start()

    # fps 监视器（要 UAC 提权，必须异步，不然会话窗口卡住）
    Perf-Start-FpsMonitor $u
  } catch { Perf-Log ('bootstrap: 失败 ' + $_.Exception.Message) }
}

function Perf-Start-FpsMonitor($u, [int]$targetPid = 0, [bool]$force = $false) {
  try {
    $fpsFile = Join-Path $env:TEMP 'dsh-ai-hub-fps.txt'
    $fpsStop = Join-Path $env:TEMP 'dsh-ai-hub-fps.stop'
    $u.fpsFile = $fpsFile
    $fresh = $false
    try { if (Test-Path -LiteralPath $fpsFile) { if (((Get-Date) - (Get-Item -LiteralPath $fpsFile).LastWriteTime).TotalSeconds -lt 20) { $fresh = $true } } } catch {}
    if ($force) {
      # 换目标：先让旧监视器退出
      try { Set-Content -LiteralPath $fpsStop -Value 'stop' -Encoding ASCII } catch {}
      Start-Sleep -Milliseconds 450
      try { Remove-Item -LiteralPath $fpsStop -Force -ErrorAction SilentlyContinue } catch {}
      $fresh = $false
    }
    if ($fresh) { Perf-Log 'fps: 监视器还活着'; return }
    try { Remove-Item -LiteralPath $fpsStop -Force -ErrorAction SilentlyContinue } catch {}
    $monScript = Join-Path $script:AssetRoot 'fps-monitor.ps1'
    if (-not (Test-Path -LiteralPath $monScript)) { Perf-Log ('fps: 找不到 ' + $monScript); return }
    $argList = @('-NoProfile', '-WindowStyle', 'Hidden', '-ExecutionPolicy', 'Bypass', '-File', $monScript, '-OutFile', $fpsFile, '-StopFile', $fpsStop, '-InitialPid', '0', '-ParentPid', "$PID")
    if ($targetPid -gt 0) { $argList += @('-TargetPid', [string]$targetPid) }
    $argJson = $argList | ConvertTo-Json -Compress
    $sb = {
      param($json, $admin)
      try {
        $a = @($json | ConvertFrom-Json)
        if ($admin -eq '1') {
          # 已经提权：直接隐藏启动，不会弹 UAC、也不会闪控制台
          Start-Process -FilePath 'powershell.exe' -WindowStyle Hidden -ArgumentList $a -ErrorAction Stop
        } else {
          # 普通权限：PresentMon 需要管理员，只能 RunAs（会弹 UAC）
          Start-Process -FilePath 'powershell.exe' -Verb RunAs -WindowStyle Hidden -ArgumentList $a -ErrorAction Stop
        }
        return 'ok'
      } catch { return ('fail: ' + $_.Exception.Message) }
    }
    $admin = '0'
    try { if (([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { $admin = '1' } } catch {}
    Perf-Log ('fps: admin=' + $admin)
    $ps2 = [powershell]::Create()
    [void]$ps2.AddScript($sb.ToString()).AddArgument($argJson).AddArgument($admin)
    $u.fpsPs = $ps2
    $u.fpsAsync = $ps2.BeginInvoke()
    Perf-Log 'fps: 监视器已异步拉起'
  } catch { Perf-Log ('fps: 启动失败 ' + $_.Exception.Message) }
}

# ── 7. 后台结果落到界面 ─────────────────────────────────────────────────────
# ── 后台采样（LHM / 兜底 CIM / 网卡）───────────────────────────────────────
function Start-PerfSensorSampler($st) {
  try {
    if ($script:PerfSensorPs) { return }
    if (-not $st -or -not $st.Lhm) { return }
    $shared = $script:PerfSensor
    $shared.stop = $false
    $shared.temps = $null
    $sb = {
      param($shared, $lhm)
      while (-not $shared.stop) {
        try {
          $cpu = -1; $cpuClk = -1; $cpuPow = -1
          $gpus = @(); $loads = @(); $powers = @(); $clks = @()
          $cpuFan = -1; $fansG = @(); $hotG = @()
          foreach ($hw in $lhm.Hardware) {
            try { $hw.Update() } catch {}
            $ht = [string]$hw.HardwareType
            if ($ht -like "*Cpu*") {
              $vals = @(); $cl = @(); $pw = @(); $pkg = -1
              foreach ($sen in $hw.Sensors) {
                if ($null -eq $sen.Value) { continue }
                $t = [string]$sen.SensorType; $v = [double]$sen.Value
                if ($t -eq "Temperature") { $vals += $v }
                elseif ($t -eq "Fan") { if ($v -gt $cpuFan) { $cpuFan = $v } }
                elseif ($t -eq "Clock") { $cl += $v }
                elseif ($t -eq "Power") { $pw += $v; if ([string]$sen.Name -like "*Package*") { $pkg = $v } }
              }
              if ($vals.Count -gt 0) { $cpu = ($vals | Measure-Object -Maximum).Maximum }
              if ($cl.Count -gt 0) { $cpuClk = ($cl | Measure-Object -Maximum).Maximum }
              if ($pkg -gt 0) { $cpuPow = $pkg } elseif ($pw.Count -gt 0) { $cpuPow = ($pw | Measure-Object -Sum).Sum }
            } elseif ($ht -like "*Gpu*") {
              $gT = -1; $gL = -1; $gP = -1; $gC = -1
              $gF = -1; $gH = -1
              foreach ($sen in $hw.Sensors) {
                if ($null -eq $sen.Value) { continue }
                $t = [string]$sen.SensorType; $v = [double]$sen.Value
                if ($t -eq "Temperature" -and $v -gt $gT) { $gT = $v }
                if ($t -eq "Fan" -and $v -gt $gF) { $gF = $v }
                if ($t -eq "Temperature" -and ([string]$sen.Name -match "Hot|hot|热点")) { if ($v -gt $gH) { $gH = $v } }
                elseif ($t -eq "Load" -and $v -gt $gL) { $gL = $v }
                elseif ($t -eq "Power" -and $v -gt $gP) { $gP = $v }
                elseif ($t -eq "Clock" -and $v -gt $gC) { $gC = $v }
              }
              $gpus += $gT; $loads += $gL; $powers += $gP; $clks += $gC
              $fansG += $gF; $hotG += $gH
            }
          }
          $shared.temps = @{ cpu = $cpu; cpuClk = $cpuClk; cpuPow = $cpuPow; gpus = $gpus; loads = $loads; powers = $powers; volts = @(); mems = @(); clks = $clks; cpuFan = $cpuFan; gpuFans = $fansG; gpuHot = $hotG }
          $shared.at = [DateTimeOffset]::Now.ToUnixTimeMilliseconds()
          $shared.seq = [int]$shared.seq + 1
          $shared.err = ""
        } catch { $shared.err = $_.Exception.Message }
        Start-Sleep -Milliseconds 900
      }
    }
    $ps = [powershell]::Create()
    [void]$ps.AddScript($sb.ToString()).AddArgument($shared).AddArgument($st.Lhm)
    $script:PerfSensorPs = $ps
    $script:PerfSensorAsync = $ps.BeginInvoke()
    Perf-Log "sensor: 后台采样已启动"
  } catch { Perf-Log ("sensor: 启动失败 " + $_.Exception.Message) }
}

function Start-PerfFallbackSampler() {
  try {
    if ($script:PerfFallbackPs) { return }
    $shared = $script:PerfSensor
    $sb = {
      param($shared)
      $netIf = $null
      $netAt = 0
      $diskCtr = @{}
      while (-not $shared.stop) {
        $gl = -1; $ct = -1
        try {
          $eng = @(Get-CimInstance -ClassName Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine -ErrorAction Stop)
          if ($eng.Count -gt 0) {
            $mx = ($eng | Measure-Object -Property UtilizationPercentage -Maximum).Maximum
            if ($null -ne $mx) { $gl = [int][math]::Min(100, [double]$mx) }
          }
        } catch {}
        if ($gl -lt 0) {
          try {
            $g = (Get-Counter "\GPU Engine(*)\Utilization Percentage" -ErrorAction Stop).CounterSamples | Measure-Object -Property CookedValue -Maximum
            if ($null -ne $g.Maximum) { $gl = [int][math]::Min(100, [double]$g.Maximum) }
          } catch {}
        }
        try {
          $best = -1
          $tz = @(Get-CimInstance -ClassName Win32_PerfFormattedData_Counters_ThermalZoneInformation -ErrorAction Stop)
          foreach ($z in $tz) {
            $v = [double]$z.Temperature; $c = $v
            if ($v -gt 2000 -and $v -lt 4000) { $c = ($v / 10.0) - 273.15 }
            elseif ($v -gt 200 -and $v -lt 400) { $c = $v - 273.15 }
            if ($c -gt $best -and $c -gt 5 -and $c -lt 115) { $best = $c }
          }
          if ($best -gt 0) { $ct = [math]::Round($best, 1) }
        } catch {}
        try {
          $nowMs = [DateTimeOffset]::Now.ToUnixTimeMilliseconds()
          if (-not $netIf -or ($nowMs - $netAt) -gt 60000) {
            $netIf = @([System.Net.NetworkInformation.NetworkInterface]::GetAllNetworkInterfaces() | Where-Object { $_.OperationalStatus -eq "Up" })
            $netAt = $nowMs
          }
          $rxT = 0.0; $txT = 0.0
          foreach ($n in $netIf) { try { $st2 = $n.GetIPStatistics(); $rxT += [double]$st2.BytesReceived; $txT += [double]$st2.BytesSent } catch {} }
          $shared.net = @{ rx = $rxT; tx = $txT; at = $nowMs }
        } catch {}
        # 磁盘读写：PDH 计数器必须在创建它的线程里 NextValue，跨线程会卡 2~3 秒
        try {
          if (-not $diskCtr) { $diskCtr = @{} }
          $diskOut = @{}
          foreach ($dv in @("C:", "D:", "E:")) {
            try {
              if (-not $diskCtr[$dv]) {
                $diskCtr[$dv] = @{
                  r = New-Object System.Diagnostics.PerformanceCounter("LogicalDisk", "Disk Read Bytes/sec", $dv)
                  w = New-Object System.Diagnostics.PerformanceCounter("LogicalDisk", "Disk Write Bytes/sec", $dv)
                }
                [void]$diskCtr[$dv].r.NextValue(); [void]$diskCtr[$dv].w.NextValue()
              }
              $diskOut[$dv] = @{ r = [math]::Max(0, [double]$diskCtr[$dv].r.NextValue()) / 1MB; w = [math]::Max(0, [double]$diskCtr[$dv].w.NextValue()) / 1MB }
            } catch {}
          }
          $shared.disk = $diskOut
        } catch {}
        $shared.fb = @{ gpuLoad = $gl; cpuTemp = $ct; at = [DateTimeOffset]::Now.ToUnixTimeMilliseconds() }
        Start-Sleep -Milliseconds 2500
      }
    }
    $ps = [powershell]::Create()
    [void]$ps.AddScript($sb.ToString()).AddArgument($shared)
    $script:PerfFallbackPs = $ps
    $script:PerfFallbackAsync = $ps.BeginInvoke()
    Perf-Log "fallback: 后台兜底采样已启动"
  } catch { Perf-Log ("fallback: 启动失败 " + $_.Exception.Message) }
}

function Perf-Apply-Facts($u, $facts) {
  try {
    if (-not $u -or -not $facts) { return }
    $st = $u.st
    # 磁盘计数器
    try {
      if ($facts.disks) { $script:DiskCtr = $facts.disks; Perf-Log ('disk: counters=' + [string]$facts.disks.Count) }
    } catch {}
    # LHM
    if ($facts.lhm) {
      $st.Lhm = $facts.lhm
      if (-not $script:PerfSensorPs) { try { Start-PerfSensorSampler $st } catch {} }
      $st.LhmTried = $true
      Perf-Log 'facts: LHM 就绪（后台）'
    } else {
      Perf-Log ('facts: LHM 未就绪 ' + [string]$facts.lhmErr + ' → 主线程兜底')
      Initialize-Lhm $st
    }
    # CPU
    if ($facts.cpu) {
      $c = $facts.cpu
      $clk = if ($c.mhz -gt 0) { [math]::Round([double]$c.mhz / 1000, 2) } else { 0 }
      $u.cpuName.Text = [string]$c.name
      $u.cpuDetail.Text = [string]$c.cores + 'C/' + [string]$c.threads + 'T  ' + [string]$clk + 'GHz  占用 —   温度 —'
    }
    # 内存
    if ($facts.memTotalMB -gt 0) { $u.memTotalMB = [double]$facts.memTotalMB }
    if ($facts.memSpeed -gt 0) { $u.memFreq = [string]$facts.memSpeed + 'MHz' }
    # GPU：按硬件数量补齐卡片
    $gpus = @($facts.gpus)
    $have = $u.gpuCards.Count
    $need = [math]::Max(1, [math]::Min(2, $gpus.Count))
    while ($u.gpuCards.Count -lt $need) {
      $idx = $u.gpuCards.Count
      $m = New-PerfMetricCard ('GPU' + [string]$idx)
      $nm = Add-PerfLine $m.card '正在读取…' 15
      $dt = Add-PerfLine $m.card '占用 —   温度 —' 12
      [void]$m.card.stack.Children.Add($m.grid)
      [void]$u.gpuHost.Children.Add($m.card.border)
      [void]$u.gpuCards.Add(@{ metric = $m; name = $nm; detail = $dt })
      [void]$u.metricCards.Add($m)
    }
    for ($i = 0; $i -lt $u.gpuCards.Count; $i++) {
      if ($i -ge $gpus.Count) { continue }
      $g = $gpus[$i]
      $vram = 0
      try { $vram = [math]::Round([double]$g.vram / 1GB, 1) } catch { $vram = 0 }
      $u.gpuCards[$i].name.Text = [string]$g.name
      $u.gpuCards[$i].info = '显存 ' + [string]$vram + 'GB   ' + [string]$g.w + '×' + [string]$g.h + '  ' + [string]$g.rate + 'Hz  驱动 ' + [string]$g.driver
      $u.gpuCards[$i].detail.Text = '占用 —   温度 —   ' + [string]$vram + 'GB  ' + [string]$g.rate + 'Hz'
    }
    # 显示器：WMI 的 Win32_DesktopMonitor 在笔记本/核显混合输出上经常是空或 0，
    # 用 Screen API 兜底（物理像素，进程已 DPI-aware）
    $mons = @($facts.mons | Where-Object { $_ -and [int]$_.w -gt 0 -and [int]$_.h -gt 0 })
    if ($mons.Count -eq 0) {
      try {
        Add-Type -AssemblyName System.Windows.Forms -ErrorAction SilentlyContinue
        $mons = @([System.Windows.Forms.Screen]::AllScreens | ForEach-Object { @{ w = [int]$_.Bounds.Width; h = [int]$_.Bounds.Height } })
      } catch {}
    }
    if ($mons.Count -gt 0) {
      $lines = @()
      for ($i = 0; $i -lt $mons.Count; $i++) {
        $lines += ([string]($i + 1) + ': ' + [string]$mons[$i].w + '×' + [string]$mons[$i].h)
      }
      $u.dispText.Text = ('共 ' + [string]$mons.Count + ' 台 · ' + ($lines -join '   '))
      Perf-Log ('disp: ' + ($lines -join ' / '))
    } else {
      $u.dispText.Text = '未读到显示器信息'
    }
    Perf-Log ('facts: applied (' + [string]$gpus.Count + ' gpu)')
  } catch { Perf-Log ('facts: 应用失败 ' + $_.Exception.Message) }
}

# ── 8. 每秒采样 ─────────────────────────────────────────────────────────────
function Perf-Tick($u) {
  try {
    if (-not $u -or -not $u.win) { return }
    $u.ticks = [int]$u.ticks + 1

    # 1) 帧率：读 fps-monitor 落盘的文件
    if ($u.fpsFile) {
      try {
        if (Test-Path -LiteralPath $u.fpsFile) {
          $raw = [string](Get-Content -LiteralPath $u.fpsFile -Raw -ErrorAction SilentlyContinue)
          if ($raw) {
            $parts = $raw.Trim().Split('|')
            $tmp = 0
            if ($parts.Count -ge 1 -and [int]::TryParse([string]$parts[0], [ref]$tmp)) {
              if ($tmp -gt 0) { $u.gameFps = $tmp }
              elseif ($u.gameFps -gt 0) { $u.gameFps = 0 }
            }
          }
        }
      } catch {}
    }
    $frames = [int]$script:PerfFrames
    $script:PerfFrames = 0
    $plotFps = if ($u.gameFps -gt 0) { [int]$u.gameFps } else { [math]::Min($frames, 60) }

    # 2) CPU / 内存（PerformanceCounter 很便宜）
    $cpuPct = -1
    try { $cpuPct = [int][math]::Round([double][PerfNative]::CpuPercent(), 0) } catch {}
    $u.cpuPct = $cpuPct
    $memPct = -1
    try {
      $ms = [PerfNative]::MemStatus()
      if ($ms) {
        $memPct = [double]$ms[0]
        if ($ms[1] -gt 0) { $u.memTotalMB = [double]$ms[1] }
      }
    } catch {}
    $u.memPct = $memPct

    # 3) 温度（LHM；没初始化好就跳过）
    $temps = $null
    $shS = $script:PerfSensor
    if ($u.st.Lhm -and $shS -and $shS.temps) { $temps = $shS.temps }
    # LHM 归后台线程独占：快照没就绪就这次不显示温度，绝不在 UI 线程抢驱动
    if ($shS -and $shS.err -and ($shS.err -ne $u.lastSensorErr)) {
      $u.lastSensorErr = $shS.err
      Perf-Log ("sensor: 采样线程报错 " + [string]$shS.err)
    }
    $cpuTemp = -1
    $gpuTemps = @()
    $gpuLoads = @()
    $gpuPowers = @()
    $cpuClkMHz = -1
    $gpuClkMHz = 0
    $cpuPowW = -1
    if ($temps) {
      $cpuTemp = [double]$temps.cpu
      $gpuTemps = @($temps.gpus)
      $gpuLoads = @($temps.loads)
      $gpuPowers = @($temps.powers)
      try { $cpuClkMHz = [double]$temps.cpuClk } catch {}
      try { $cpuPowW = [double]$temps.cpuPow } catch {}
    # LHM 读不到时用 PDH 兜底（GPU 占用 / CPU 温度）
    try {
      $needL = ($gpuLoads.Count -lt 1) -or (@($gpuLoads | Where-Object { $_ -ge 0 }).Count -lt 1)
      $needT = ([double]$cpuTemp -le 0)
      if ($needL -or $needT) {
        $fb0 = $shS.fb
        if ($fb0) {
          if ($needL -and $fb0.gpuLoad -ge 0) { $script:FbGpuLoad = $fb0.gpuLoad }
          if ($needT -and $fb0.cpuTemp -gt 0) { $script:FbCpuTemp = $fb0.cpuTemp }
        }
        if ($needL -and $null -ne $script:FbGpuLoad) {
          $gpuLoads = @([double]$script:FbGpuLoad)
          if ($needT -and $gpuTemps.Count -lt 1) { $gpuTemps = @(0) }
        }
        if ($needT -and $null -ne $script:FbCpuTemp -and [double]$script:FbCpuTemp -gt 0) {
          $cpuTemp = [double]$script:FbCpuTemp
        }
      }
    } catch {}


      try { if ($temps.clks.Count -gt 0) { $gpuClkMHz = [double]$temps.clks[0] } } catch {}
    }
    $u.cpuTemp = $cpuTemp
    $cpuFanRpm = -1; $gpuFanRpms = @(); $gpuHots = @()
    try { if ($temps) { $cpuFanRpm = [double]$temps.cpuFan; $gpuFanRpms = @($temps.gpuFans); $gpuHots = @($temps.gpuHot) } } catch {}

    # 3.5) 告警：温度/内存超阈值 → 桌宠冒一句（同类告警有冷却，测试用 AIHUB_ALERT_TEST=1）
    try {
      $cpuTh = 85; $gpuTh = 85; $memTh = 90; $coolS = 300
      $alertOn = $true
      try { if ($u.st -and $u.st.Prefs -and $null -ne $u.st.Prefs.alertOn) { $alertOn = [bool]$u.st.Prefs.alertOn } } catch {}
      try { if ($u.st -and $u.st.Cfg -and $u.st.Cfg.alert) { $cpuTh = [double]$u.st.Cfg.alert.cpu; $gpuTh = [double]$u.st.Cfg.alert.gpu } } catch {}
      try { if ($env:AIHUB_ALERT_CPU) { $cpuTh = [double]$env:AIHUB_ALERT_CPU } } catch {}
      try { if ($env:AIHUB_ALERT_GPU) { $gpuTh = [double]$env:AIHUB_ALERT_GPU } } catch {}
      try { if ($env:AIHUB_ALERT_MEM) { $memTh = [double]$env:AIHUB_ALERT_MEM } } catch {}
      try { if ($env:AIHUB_ALERT_COOLDOWN) { $coolS = [int]$env:AIHUB_ALERT_COOLDOWN } } catch {}
      if ($u.ticks -eq 3) { Perf-Log ("alert: 阈值 cpu=" + [string]$cpuTh + " gpu=" + [string]$gpuTh + " on=" + [string]$alertOn) }
      $nowA = [DateTime]::Now
      $alertMsg = ""
      $alertGapOk = $true
      try { if ($script:AlertAt["last"] -and ($nowA - $script:AlertAt["last"]).TotalSeconds -lt 60) { $alertGapOk = $false } } catch {}
      if ($alertOn -and $alertGapOk -and ($env:AIHUB_ALERT_TEST -eq "1")) {
        $tv = -1; try { $tv = [double]($gpuTemps[0]) } catch {}
        $tvTxt = if ($tv -gt 0) { "（" + [string][math]::Round($tv) + "°C）" } else { "" }
        if (-not $script:AlertAt["test"] -or ($nowA - $script:AlertAt["test"]).TotalSeconds -ge 30) {
          $script:AlertAt["test"] = $nowA
          $alertMsg = "主人，显卡有点热啦" + $tvTxt + "，注意散热哦！"
        }
      } elseif ($alertOn -and $alertGapOk -and $cpuTemp -ge $cpuTh) {
        if (-not $script:AlertAt["cpu"] -or ($nowA - $script:AlertAt["cpu"]).TotalSeconds -ge $coolS) {
          $script:AlertAt["cpu"] = $nowA
          $alertMsg = ([string]$script:AlertTemplates[0]).Replace("{t}", [string][int]$cpuTemp)
        }
      }
      if ($alertOn -and $alertGapOk -and -not $alertMsg -and $gpuTemps.Count -gt 0) {
        $gHot = ($gpuTemps | Measure-Object -Maximum).Maximum
        if ([double]$gHot -ge $gpuTh -and (-not $script:AlertAt["gpu"] -or ($nowA - $script:AlertAt["gpu"]).TotalSeconds -ge $coolS)) {
          $script:AlertAt["gpu"] = $nowA
          $gHotTxt = if ($gHot -gt 0) { "（" + [string][int]$gHot + "°C）" } else { "" }
          $alertMsg = ([string]$script:AlertTemplates[1]).Replace("{t}", [string][int]$gHot)
        }
      }
      if ($alertOn -and $alertGapOk -and -not $alertMsg -and $memPct -ge $memTh -and (-not $script:AlertAt["mem"] -or ($nowA - $script:AlertAt["mem"]).TotalSeconds -ge $coolS)) {
        $script:AlertAt["mem"] = $nowA
        $alertMsg = ([string]$script:AlertTemplates[2]).Replace("{v}", [string][int]$memPct)
      }
      if ($alertMsg) {
        try { $script:AlertAt["last"] = $nowA } catch {}
        try { Show-PetAlert $u.st $alertMsg 10 } catch {}
        Perf-Log ("alert: " + $alertMsg)
      }
    } catch {}
    # 4) OpenGL 场景（java 进程）——每 5 秒查一次就够
    if (($u.ticks % 5) -eq 1) {
      try { $u.glMode = (@(Get-Process -Name java, javaw -ErrorAction SilentlyContinue).Count -gt 0) } catch { $u.glMode = $false }
    }

    # 5) 帧率曲线 + 1% Low
    Perf-Push $u.fpsPlot ([double]$plotFps) 40
    try {
      [void]$u.fpsAll.Add($plotFps)
      while ($u.fpsAll.Count -gt 300) { $u.fpsAll.RemoveAt(0) }
      if (($u.ticks % 3) -eq 1 -and $u.fpsAll.Count -ge 10) {
        $sorted = @($u.fpsAll | Sort-Object)
        $li = [int][math]::Floor($sorted.Count * 0.01)
        if ($li -ge $sorted.Count) { $li = $sorted.Count - 1 }
        if ($li -lt 0) { $li = 0 }
        $u.low1 = [int]$sorted[$li]
      }
    } catch {}
    $fpsLabel = if ($u.gameFps -gt 0) { '游戏 ' + [string]$plotFps + ' 帧' } else { '当前界面 ' + [string]$plotFps + ' 帧' }
    $lowTxt = if ($u.low1 -gt 0) { '   ·   1% Low ' + [string]$u.low1 } else { '' }
    $tgtMissing = ($script:PerfLock -and $u.rec -and [int]$u.rec.target -gt 0 -and $u.gameFps -le 0)
    if ($tgtMissing) {
      $nm = [string]$u.rec.targetName
      if ($u.fpsText) { $u.fpsText.Text = '未读到 ' + $nm + ' 的帧率' }
      try { $u.fpsText.Foreground = New-Brush '#ffb86b' 1 } catch {}
    } else {
      if ($u.fpsText) { $u.fpsText.Text = $fpsLabel + $lowTxt; try { $u.fpsText.Foreground = New-Brush '#6ff7ff' 1 } catch {} }
    }
    $mn = 1000.0; $mx = 0.0
    foreach ($v in $u.fpsPlot.hist) { $x = [double]$v; if ($x -lt $mn) { $mn = $x }; if ($x -gt $mx) { $mx = $x } }
    if ($mn -gt $mx) { $mn = 0; $mx = 60 }
    if (($mx - $mn) -lt 8) { $mx = $mn + 8 }
    Perf-Draw $u.fpsPlot ($mx + 2) ([math]::Max(0, $mn - 2))

    # 6) CPU 卡片
    Perf-Push $u.cpuCard.load ([double]([math]::Max(0, $cpuPct))) 40
    Perf-Push $u.cpuCard.temp ([double]([math]::Max(0, $cpuTemp))) 40
    Perf-Draw $u.cpuCard.load 100 0
    Perf-Draw $u.cpuCard.temp 100 0
    $cpuT = if ($cpuTemp -gt 0) { [string][math]::Round($cpuTemp) + '°C' } else { '—' }
    $cpuP = if ($cpuPct -ge 0) { [string]$cpuPct + '%' } else { '—' }
    $cpuW = if ($cpuPowW -gt 0) { '   ' + [string][math]::Round($cpuPowW) + ' W' } else { '' }
    if ($u.cpuDetail) { $u.cpuDetail.Text = '占用 ' + $cpuP + '   温度 ' + $cpuT + $cpuW + $(if ($cpuFanRpm -gt 0) { '   风扇 ' + [string][math]::Round($cpuFanRpm) + ' RPM' } else { '' }) }

    # 7) GPU 卡片
    for ($i = 0; $i -lt $u.gpuCards.Count; $i++) {
      $m = $u.gpuCards[$i].metric
      $gl = if ($i -lt $gpuLoads.Count) { [double]$gpuLoads[$i] } else { 0 }
      $gt = if ($i -lt $gpuTemps.Count) { [double]$gpuTemps[$i] } else { 0 }
      Perf-Push $m.load $gl 40
      Perf-Push $m.temp $gt 40
      Perf-Draw $m.load 100 0
      Perf-Draw $m.temp 100 0
      $glT = if ($gl -gt 0) { [string][math]::Round($gl) + '%' } else { '—' }
      $gtT = if ($gt -gt 0) { [string][math]::Round($gt) + '°C' } else { '—' }
      $pw = if ($i -lt $gpuPowers.Count) { [string][math]::Round([double]$gpuPowers[$i]) + 'W' } else { '' }
      if ($u.gpuCards[$i].detail) { $u.gpuCards[$i].detail.Text = '占用 ' + $glT + '   温度 ' + $gtT + $(if ($pw) { '   功耗 ' + $pw } else { '' }) + $(if ($i -lt $gpuFanRpms.Count -and $gpuFanRpms[$i] -gt 0) { '   风扇 ' + [string][math]::Round($gpuFanRpms[$i]) + ' RPM' } else { '' }) + $(if ($i -lt $gpuHots.Count -and $gpuHots[$i] -gt 0) { '   热点 ' + [string][math]::Round($gpuHots[$i]) + '°C' } else { '' }) }
    }

    # 8) 内存
    if ($memPct -ge 0) {
      Perf-Push $u.memPlot $memPct 40
      $mmn = 100.0; $mmx = 0.0
      foreach ($v in $u.memPlot.hist) { $x = [double]$v; if ($x -lt $mmn) { $mmn = $x }; if ($x -gt $mmx) { $mmx = $x } }
      if ($mmn -gt $mmx) { $mmn = 0; $mmx = 100 }
      Perf-Draw $u.memPlot ($mmx + 1) ([math]::Max(0, $mmn - 1))
      $usedGB = 0
      if ($u.memTotalMB -gt 0) { $usedGB = [math]::Round(($memPct / 100.0) * ($u.memTotalMB / 1024.0), 1) }
      $totGB = [math]::Round($u.memTotalMB / 1024.0, 1)
      if ($u.memText) { $u.memText.Text = '使用率 ' + [string]$memPct + '%   ' + [string]$usedGB + 'GB / ' + [string]$totGB + 'GB   ' + [string]$u.memFreq }
    }

    # 9) 网络
    $rxKB = 0.0; $txKB = 0.0
    try {
      $rx = 0.0; $tx = 0.0
      $netSnap = $null
      try { $netSnap = $script:PerfSensor.net } catch {}
      if ($netSnap) {
        $rx = [double]$netSnap.rx; $tx = [double]$netSnap.tx
      } else {
        if (-not $u.netIfaces -or (($u.ticks % 60) -eq 1)) {
          try { $u.netIfaces = @([System.Net.NetworkInformation.NetworkInterface]::GetAllNetworkInterfaces() | Where-Object { $_.OperationalStatus -eq "Up" }) } catch {}
        }
        foreach ($ni in @($u.netIfaces)) {
          try { $s = $ni.GetIPStatistics(); $rx += [double]$s.BytesReceived; $tx += [double]$s.BytesSent } catch {}
        }
      }
      $now = [DateTime]::Now
      if ($u.lastRx -ge 0) {
        $sec = [math]::Max(0.2, ($now - $u.lastTick).TotalSeconds)
        $rxRate = [math]::Max(0, ($rx - $u.lastRx) / $sec)
        $txRate = [math]::Max(0, ($tx - $u.lastTx) / $sec)
        $txKB = $txRate / 1KB; $rxKB = $rxRate / 1KB
        if ($u.netText) { $u.netText.Text = '↑ ' + [string]([math]::Round($txKB, 1)) + ' KB/s    ↓ ' + [string]([math]::Round($rxKB, 1)) + ' KB/s' }
        Perf-Push $u.netRx $rxRate 40
        Perf-Push $u.netTx $txRate 40
        Perf-Draw $u.netRx 4194304 0
        Perf-Draw $u.netTx 4194304 0
      }
      $u.lastRx = $rx; $u.lastTx = $tx; $u.lastTick = $now
    } catch {}

    # 10) 功耗
    $powTotal = 0.0
    if ($gpuPowers.Count -gt 0) {
      $tot = 0.0
      foreach ($p in $gpuPowers) { $tot += [double]$p }
      $powTotal = $tot
      if ($tot -gt $u.powPeak) { $u.powPeak = $tot }
      $cpuPart = 0.0
      try { if ($cpuPowW -gt 0) { $cpuPart = [double]$cpuPowW } } catch {}
      $all = $tot + $cpuPart
      if ($u.powText) {
        $u.powText.Text = '合计 ' + [string][math]::Round($all) + ' W（CPU ' + [string][math]::Round($cpuPart) + ' + GPU ' + [string][math]::Round($tot) + '）  峰值 ' + [string][math]::Round($u.powPeak) + ' W'
      }
      Perf-Push $u.powPlot $tot 40
      Perf-Draw $u.powPlot ([math]::Max(100, $u.powPeak + 40)) 0
    }

    # 磁盘读写（MB/s）
    $diskRMB = 0.0; $diskWMB = 0.0
    try {
      $dv = 'C:'
      if ($u.rec -and $u.rec.diskName) { $dv = [string]$u.rec.diskName }
      $dk = $null
      try { $dk = $script:PerfSensor.disk[$dv] } catch {}
      if ($dk) { $diskRMB = [double]$dk.r; $diskWMB = [double]$dk.w }
    } catch {}

    # 指定的软件关了 → 自动收尾出报告
    if ($u.rec -and [int]$u.rec.target -gt 0) {
      try {
        if (-not (Get-Process -Id ([int]$u.rec.target) -ErrorAction SilentlyContinue)) {
          Perf-Log ('record: 目标软件 pid=' + [string]$u.rec.target + ' 已退出，自动结束')
          Perf-Record-Stop $u
        }
      } catch {}
    }

    # 记录采样（1 秒 1 点）
    if ($u.rec) {
      $gpuPowW = 0.0
      try { if ($gpuPowers.Count -gt 0) { $gpuPowW = [double]$gpuPowers[0] } } catch {}
      try { Perf-Record-Sample $u $cpuPct $cpuTemp $gpuLoads $gpuTemps $rxKB $txKB $memPct $powTotal $plotFps $cpuClkMHz $gpuClkMHz $diskRMB $diskWMB $cpuPowW $gpuPowW $u.low1 } catch { Perf-Log ('record hook: ' + $_.Exception.Message) }
    }

    # 调试：几何尺寸（只有 AIHUB_PERF_DEBUG_COLORS=1 才记）
    if ($env:AIHUB_PERF_DEBUG_COLORS -eq '1') {
      try {
        foreach ($bd in @(@{ n = 'mini'; b = $u.btnMini }, @{ n = 'max'; b = $u.btnMax }, @{ n = 'rec'; b = $u.btnRecord }, @{ n = 'min'; b = $u.btnMin }, @{ n = 'close'; b = $u.btnClose })) {
          $bx = [double]$bd.b.ActualWidth / 2
          $by = [double]$bd.b.ActualHeight / 2
          $pt = $bd.b.PointToScreen((New-Object System.Windows.Point($bx, $by)))
          Perf-Log ('btn ' + $bd.n + ' ' + [int]$pt.X + ',' + [int]$pt.Y + ' ' + [int]$bd.b.ActualWidth + 'x' + [int]$bd.b.ActualHeight)
        }
      } catch { Perf-Log ('btn rect err: ' + $_.Exception.Message) }
    }
    if ($env:AIHUB_PERF_DEBUG_COLORS -eq '1') {
      try {
        $c0 = $u.cpuCard
        Perf-Log ('geom mode=' + [string]$script:PerfMode + ' card=' + [int]$c0.card.border.ActualWidth + ' grid=' + [int]$c0.grid.ActualWidth + ' L=' + [int]$c0.load.canvas.ActualWidth + ' R=' + [int]$c0.temp.canvas.ActualWidth + ' cols=' + [string]$c0.grid.Columns)
      } catch { Perf-Log ('geom err: ' + $_.Exception.Message) }
    }

    # 11) 小窗里的参数行
    if ($script:PerfMode -eq 'mini' -and $u.miniLine) {
      $g0p = if ($gpuLoads.Count -gt 0 -and $gpuLoads[0] -ge 0) { [string][math]::Round([double]$gpuLoads[0]) + '%' } else { '—' }
      $g0t = if ($gpuTemps.Count -gt 0 -and $gpuTemps[0] -gt 0) { [string][math]::Round([double]$gpuTemps[0]) + '°C' } else { '—' }
      $cpuPt = if ($cpuPct -ge 0) { [string]$cpuPct + '%' } else { '—' }
      $cpuTt = if ($cpuTemp -gt 0) { [string][math]::Round($cpuTemp) + '°C' } else { '—' }
      $memTt = if ($memPct -ge 0) { [string]$memPct + '%' } else { '—' }
      $u.miniLine.Text = 'CPU ' + $cpuPt + '  ' + $cpuTt + '     GPU ' + $g0p + '  ' + $g0t + '     MEM ' + $memTt
      if ($u.rec) {
        try {
          $el = [int]((Get-Date) - $u.rec.start).TotalSeconds
          $lm = [int][math]::Floor($el / 60); $ls = $el % 60
          $u.miniLine.Text = (T 'recHint') + ' ' + [string]$lm + ':' + ([string]$ls).PadLeft(2, '0') + '    ' + $u.miniLine.Text
        } catch {}
      }
    }
  } catch { Perf-Log ('tick 失败: ' + $_.Exception.Message) }
}

# ── 8.5 性能记录：采集 / 锁定 / 生成报告 ───────────────────────────────────
# 记录期间：强制小窗、禁止切模式、最多 1 小时；结束后回最大化并写出可交互的 HTML 报告。

$script:PerfLock = $false

# 列出当前有窗口的软件，第一项是「无（监测所有帧率）」
function Perf-Fill-AppList($u) {
  try {
    if (-not $u -or -not $u.targetCombo) { return }
    $combo = $u.targetCombo
    $sel = [int]$combo.SelectedIndex
    $combo.Items.Clear()
    [void]$combo.Items.Add((T 'recAllApps'))
    $list = @(@{ pid = 0; name = '' })
    $procs = @(Get-Process -ErrorAction SilentlyContinue |
      Where-Object { $_.MainWindowTitle -and $_.ProcessName -notmatch 'powershell|pwsh|conhost' } |
      Sort-Object -Property WorkingSet64 -Descending | Select-Object -First 14)
    foreach ($p in $procs) {
      $label = [string]$p.ProcessName + '.exe  (pid ' + [string]$p.Id + ')  ' + [string]$p.MainWindowTitle
      if ($label.Length -gt 48) { $label = $label.Substring(0, 47) + '…' }
      [void]$combo.Items.Add($label)
      $list += @{ pid = [int]$p.Id; name = [string]$p.ProcessName }
    }
    $u.targetList = $list
    if ($sel -ge 0 -and $sel -lt $combo.Items.Count) { $combo.SelectedIndex = $sel }
    else { $combo.SelectedIndex = 0 }
  } catch { Perf-Log ('appList: ' + $_.Exception.Message) }
}

function Perf-Record-Start($u) {
  try {
    if (-not $u) { return }
    if ($u.rec) { return }
    $limit = 3600
    try { if ($env:AIHUB_PERF_RECORD_SECONDS) { $limit = [int]$env:AIHUB_PERF_RECORD_SECONDS } } catch {}
    if ($limit -lt 5) { $limit = 5 }
    $u.rec = @{
      start = Get-Date
      limit = $limit
      t = New-Object System.Collections.ArrayList
      cpu = New-Object System.Collections.ArrayList
      cpuT = New-Object System.Collections.ArrayList
      cpuClk = New-Object System.Collections.ArrayList
      gpuL = New-Object System.Collections.ArrayList
      gpuT = New-Object System.Collections.ArrayList
      gpuClk = New-Object System.Collections.ArrayList
      rx = New-Object System.Collections.ArrayList
      tx = New-Object System.Collections.ArrayList
      mem = New-Object System.Collections.ArrayList
      pow = New-Object System.Collections.ArrayList
      fps = New-Object System.Collections.ArrayList
      low1 = New-Object System.Collections.ArrayList
      skip = $true
      last = @{ cpuT = 0.0; cpuClk = 0.0; gpuT = 0.0; gpuClk = 0.0; gpuL = 0.0; pow = 0.0; fps = 0.0; diskR = 0.0; diskW = 0.0 }
      cpuPow = New-Object System.Collections.ArrayList
      gpuPow = New-Object System.Collections.ArrayList
      diskR = New-Object System.Collections.ArrayList
      diskW = New-Object System.Collections.ArrayList
      diskName = ''
      fpsSrc = 'none'
      cpuName = ''
      memTotal = 0
      memFreq = ''
      disp = ''
      gpuInfo = @()
    }
    # 选中了哪个软件就只记它的帧率（0 = 无，跟之前一样跟随前台）
    $targetPid = 0
    $targetName = ''
    try {
      $idx = [int]$u.targetCombo.SelectedIndex
      if ($idx -gt 0 -and $u.targetList -and $idx -lt $u.targetList.Count) {
        $targetPid = [int]$u.targetList[$idx].pid
        $targetName = [string]$u.targetList[$idx].name
      }
    } catch {}
    # 选中的硬盘（同时只能选一个）
    $diskName = ''
    try {
      $di = [int]$u.diskCombo.SelectedIndex
      if ($di -ge 0 -and $u.diskList -and $di -lt $u.diskList.Count) { $diskName = [string]$u.diskList[$di] }
    } catch {}
    if (-not $diskName) { $diskName = 'C:' }
    $u.rec.diskName = $diskName
    Perf-Log ('record: disk=' + $diskName)
    try { if ($u.diskCombo) { $u.diskCombo.IsEnabled = $false } } catch {}
    $u.rec.target = $targetPid
    $u.rec.targetName = $targetName
    $script:PerfLock = $true
    Perf-Log ('record: start, limit=' + $limit + 's, target=' + [string]$targetPid + ' ' + $targetName)
    try { if ($u.targetCombo) { $u.targetCombo.IsEnabled = $false } } catch {}
    try { if ($u.btnRefreshApps) { $u.btnRefreshApps.IsEnabled = $false } } catch {}
    if ($targetPid -gt 0) {
      try { Perf-Start-FpsMonitor $u $targetPid $true } catch {}
    }
    # 强制小窗（锁定中，用户改不了）
    Perf-Set-Mode 'mini'
    try { $u.btnRecord.Child.Text = (T 'stopRecord') } catch {}
    try { $u.btnRecord.Background = New-Brush '#b0303a' 0.95 } catch {}
  } catch { Perf-Log ('record start: ' + $_.Exception.Message) }
}

function Perf-Record-Stop($u) {
  try {
    if (-not $u -or -not $u.rec) { return }
    $rec = $u.rec
    $u.rec = $null
    $script:PerfLock = $false
    Perf-Log ('record: stop, samples=' + $rec.t.Count)
    try { $u.btnRecord.Child.Text = (T 'startRecord') } catch {}
    try { $u.btnRecord.Background = New-Brush '#1b2456' 1 } catch {}
    try { if ($u.targetCombo) { $u.targetCombo.IsEnabled = $true } } catch {}
    try { if ($u.diskCombo) { $u.diskCombo.IsEnabled = $true } } catch {}
    try { if ($u.btnRefreshApps) { $u.btnRefreshApps.IsEnabled = $true } } catch {}
    if ([int]$rec.target -gt 0) {
      # 录完了，监视器回到"跟随前台"
      try { Perf-Start-FpsMonitor $u 0 $true } catch {}
    }
    Perf-Set-Mode 'max'
    $path = Perf-Write-Report $rec $u
    if ($path) {
      Perf-Log ('record: report -> ' + $path)
      try { Start-Process -FilePath $path | Out-Null } catch {}
    } else {
      Perf-Log 'record: 报告写入失败'
    }
  } catch { Perf-Log ('record stop: ' + $_.Exception.Message) }
}

function Perf-Record-Toggle($u) {
  if ($u -and $u.rec) { Perf-Record-Stop $u } else { Perf-Record-Start $u }
}

# 每秒往记录里塞一个采样点（和界面上的曲线同源）
function Perf-Record-Sample($u, $cpuPct, $cpuTemp, $gpuLoads, $gpuTemps, $rxKB, $txKB, $memPct, $powW, $fps, $cpuClk, $gpuClk, $diskRMB, $diskWMB, $cpuPowW, $gpuPowW, $low1) {
  try {
    if (-not $u -or -not $u.rec) { return }
    $rec = $u.rec
    # 刚点开始记录时 LibreHardwareMonitor 还没就绪：先不记，等有温度/频率了再开始计时
    if ($rec.skip) {
      $waited = ((Get-Date) - $rec.start).TotalSeconds
      $ready = ([double]$cpuTemp -gt 0) -or ([double]$cpuClk -gt 0)
      if ((-not $ready) -and ($waited -lt 6)) { return }
      $rec.skip = $false
      $rec.start = Get-Date
    }
    # 单项缺失（传感器偶尔返回 -1）沿用上一次的有效值，报告里就不会冒出 0
    $lv = $rec.last
    if ([double]$cpuTemp -le 0 -and $lv.cpuT -gt 0) { $cpuTemp = $lv.cpuT }
    if ([double]$cpuClk -le 0 -and $lv.cpuClk -gt 0) { $cpuClk = $lv.cpuClk }
    if ([double]$gpuClk -le 0 -and $lv.gpuClk -gt 0) { $gpuClk = $lv.gpuClk }
    if ([double]$powW -le 0 -and $lv.pow -gt 0) { $powW = $lv.pow }
    if ([double]$fps -le 0 -and $lv.fps -gt 0) { $fps = $lv.fps }
    if ([double]$diskWMB -le 0 -and $lv.diskW -gt 0) { $diskWMB = 0 }
    $el = [int]((Get-Date) - $rec.start).TotalSeconds
    if ([double]$cpuTemp -lt 0) { $cpuTemp = 0 }
    if ([double]$cpuPct -lt 0) { $cpuPct = 0 }
    if ([double]$memPct -lt 0) { $memPct = 0 }
    if ([double]$cpuClk -lt 0) { $cpuClk = 0 }
    if ([double]$gpuClk -lt 0) { $gpuClk = 0 }
    [void]$rec.t.Add($el)
    [void]$rec.cpu.Add([double]$cpuPct)
    [void]$rec.cpuT.Add([double]$cpuTemp)
    [void]$rec.cpuClk.Add([double]$cpuClk)
    $l0 = 0.0; $t0 = 0.0
    try { if ($gpuLoads.Count -gt 0) { $l0 = [double]$gpuLoads[0] } } catch {}
    try { if ($gpuTemps.Count -gt 0) { $t0 = [double]$gpuTemps[0] } } catch {}
    if ($l0 -lt 0) { $l0 = 0 }
    if ($t0 -lt 0) { $t0 = 0 }
    if ($t0 -le 0 -and $lv.gpuT -gt 0) { $t0 = $lv.gpuT }
    [void]$rec.gpuL.Add($l0)
    [void]$rec.gpuT.Add($t0)
    [void]$rec.gpuClk.Add([double]$gpuClk)
    [void]$rec.rx.Add([double]$rxKB)
    [void]$rec.tx.Add([double]$txKB)
    [void]$rec.mem.Add([double]$memPct)
    [void]$rec.pow.Add([double]$powW)
    [void]$rec.fps.Add([double]$fps)
    try { if ($u.gameFps -gt 0) { $rec.fpsSrc = 'game' } elseif ($rec.fpsSrc -eq 'none') { $rec.fpsSrc = 'window' } } catch {}
    if ([double]$cpuPowW -lt 0) { $cpuPowW = 0 }
    if ([double]$gpuPowW -lt 0) { $gpuPowW = 0 }
    [void]$rec.low1.Add([double]$low1)
    [void]$rec.cpuPow.Add([double]$cpuPowW)
    [void]$rec.gpuPow.Add([double]$gpuPowW)
    [void]$rec.diskR.Add([double]$diskRMB)
    [void]$rec.diskW.Add([double]$diskWMB)
    try {
      if ([double]$cpuTemp -gt 0) { $lv.cpuT = [double]$cpuTemp }
      if ([double]$cpuClk -gt 0) { $lv.cpuClk = [double]$cpuClk }
      if ([double]$gpuClk -gt 0) { $lv.gpuClk = [double]$gpuClk }
      if ($t0 -gt 0) { $lv.gpuT = $t0 }
      if ([double]$powW -gt 0) { $lv.pow = [double]$powW }
      if ([double]$fps -gt 0) { $lv.fps = [double]$fps }
    } catch {}
    if ($rec.cpuName -eq '' -and $u.cpuName -and $u.cpuName.Text) { $rec.cpuName = [string]$u.cpuName.Text }
    if ($rec.memTotal -le 0) { $rec.memTotal = [double]$u.memTotalMB }
    if ($rec.memFreq -eq '') { $rec.memFreq = [string]$u.memFreq }
    if ($rec.disp -eq '' -and $u.dispText) { $rec.disp = [string]$u.dispText.Text }
    if ($rec.gpuInfo.Count -eq 0 -and $u.gpuCards) {
      foreach ($gc in $u.gpuCards) { try { $rec.gpuInfo += [string]$gc.name.Text } catch {} }
    }
    if ($el -ge [int]$rec.limit) {
      Perf-Log ('record: 到达上限 ' + $rec.limit + 's，自动结束')
      Perf-Record-Stop $u
    }
  } catch { Perf-Log ('record sample: ' + $_.Exception.Message) }
}

# ── 报告工具 ───────────────────────────────────────────────────────────────
function Perf-Num($v, [int]$d = 1) {
  try { return ([math]::Round([double]$v, $d)).ToString([System.Globalization.CultureInfo]::InvariantCulture) } catch { return '0' }
}

function Perf-Stat($vals) {
  $r = @{ n = 0; min = 0.0; max = 0.0; avg = 0.0 }
  try {
    if ($vals.Count -lt 1) { return $r }
    $mn = [double]::MaxValue; $mx = [double]::MinValue; $sum = 0.0; $c = 0
    foreach ($v in $vals) {
      $x = [double]$v
      if ($x -lt $mn) { $mn = $x }
      if ($x -gt $mx) { $mx = $x }
      $sum += $x; $c++
    }
    if ($c -gt 0) { $r = @{ n = $c; min = $mn; max = $mx; avg = ($sum / $c) } }
  } catch {}
  return $r
}

function Perf-Svg($vals, [double]$minV, [double]$maxV, [string]$color) {
  try {
    $n = $vals.Count
    if ($n -lt 2) { return '<div class="empty">采样点不足，画不出曲线</div>' }
    $w = 620.0; $h = 120.0
    $step = 1
    if ($n -gt 1000) { $step = [int][math]::Ceiling($n / 1000.0) }
    $sb = New-Object System.Text.StringBuilder
    $first = $true
    for ($i = 0; $i -lt $n; $i += $step) {
      $v = [double]$vals[$i]
      if ($v -lt $minV) { $v = $minV }
      if ($v -gt $maxV) { $v = $maxV }
      $x = 4 + ($w - 8) * $i / [math]::Max(1, ($n - 1))
      $y = ($h - 6) - ($h - 14) * (($v - $minV) / [math]::Max(0.001, ($maxV - $minV))) + 4
      if ($first) { [void]$sb.Append((Perf-Num $x) + ',' + (Perf-Num $y)); $first = $false }
      else { [void]$sb.Append(' ' + (Perf-Num $x) + ',' + (Perf-Num $y)) }
    }
    return '<svg viewBox="0 0 620 120" preserveAspectRatio="none"><polyline points="' + $sb.ToString() + '" fill="none" stroke="' + $color + '" stroke-width="1.6" stroke-linejoin="round" stroke-linecap="round"/></svg>'
  } catch { return '<div class="empty">曲线生成失败</div>' }
}

function Perf-Esc([string]$s) {
  try { return ([string]$s).Replace('&', '&amp;').Replace('<', '&lt;').Replace('>', '&gt;') } catch { return '' }
}

function Perf-JsonArr($vals, [int]$d = 1) {
  try {
    $sb = New-Object System.Text.StringBuilder
    [void]$sb.Append('[')
    for ($i = 0; $i -lt $vals.Count; $i++) {
      if ($i -gt 0) { [void]$sb.Append(',') }
      [void]$sb.Append((Perf-Num ([double]$vals[$i]) $d))
    }
    [void]$sb.Append(']')
    return $sb.ToString()
  } catch { return '[]' }
}

function Perf-Write-Report($rec, $u) {
  try {
    # 报告目录：设置里指定的优先，否则放在数据目录的 reports 下
    $dir = ''
    try { if ($u -and $u.st -and $u.st.Cfg) { $dir = [string]$u.st.Cfg.reportDir } } catch {}
    if (-not $dir) {
      try { $dir = Split-Path -Parent $ConfigFile } catch {}
      if ($dir) { $dir = Join-Path $dir 'reports' }
    }
    if (-not $dir) { $dir = Join-Path $env:LOCALAPPDATA 'AI娘集中营\reports' }
    if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }

    $stamp = (Get-Date).ToString('yyyyMMdd-HHmmss')
    $path = Join-Path $dir ('性能记录-' + $stamp + '.html')
    $dur = 0
    try { if ($rec.t.Count -gt 0) { $dur = [int]$rec.t[$rec.t.Count - 1] } } catch {}
    $mm = [int][math]::Floor($dur / 60); $ss = $dur % 60

    $cCpu = Perf-Stat $rec.cpu
    $cCpuT = Perf-Stat $rec.cpuT
    $cCpuC = Perf-Stat $rec.cpuClk
    $cGpuL = Perf-Stat $rec.gpuL
    $cGpuT = Perf-Stat $rec.gpuT
    $cGpuC = Perf-Stat $rec.gpuClk
    $cRx = Perf-Stat $rec.rx
    $cTx = Perf-Stat $rec.tx
    $cMem = Perf-Stat $rec.mem
    $cPow = Perf-Stat $rec.pow
    $cFps = Perf-Stat $rec.fps

    $sb = New-Object System.Text.StringBuilder
    [void]$sb.Append('<!doctype html><html lang="zh-CN"><head><meta charset="utf-8">')
    [void]$sb.Append('<title>性能记录 · ' + $stamp + '</title><style>')
    [void]$sb.Append('body{margin:0;background:#0a1220;color:#e8f1ff;font:14px/1.6 "Segoe UI","Microsoft YaHei",sans-serif}')
    [void]$sb.Append('.wrap{max-width:1000px;margin:0 auto;padding:28px 20px 60px}')
    [void]$sb.Append('h1{font-size:24px;margin:0 0 6px;color:#7fe3ff}')
    [void]$sb.Append('.meta{color:#9fb2c9;font-size:12.5px;margin-bottom:18px;white-space:pre-wrap}')
    [void]$sb.Append('.tipbar{color:#8fa8c2;font-size:12px;margin:0 0 18px;padding:8px 12px;border:1px dashed rgba(127,227,255,.28);border-radius:10px}')
    [void]$sb.Append('.card{background:linear-gradient(180deg,rgba(255,255,255,.075),rgba(255,255,255,.03));border:1px solid rgba(127,227,255,.22);border-radius:16px;padding:14px 16px;margin:0 0 14px}')
    [void]$sb.Append('.card h2{font-size:15px;margin:0 0 4px;color:#cfe6ff;font-weight:600}')
    [void]$sb.Append('.stat{color:#93a9c4;font-size:12.5px;margin:0 0 8px}')
    [void]$sb.Append('.stat b{color:#7fe3ff;font-weight:600}')
    [void]$sb.Append('.plot{position:relative;background:rgba(7,16,38,.55);border-radius:10px;overflow:hidden;cursor:crosshair}')
    [void]$sb.Append('.plot svg{width:100%;height:130px;display:block}')
    [void]$sb.Append('.cur{position:absolute;top:0;bottom:0;width:1px;background:rgba(127,227,255,.85);box-shadow:0 0 6px rgba(127,227,255,.8);display:none;pointer-events:none}')
    [void]$sb.Append('#tip{position:fixed;z-index:9;display:none;min-width:210px;background:rgba(10,20,34,.96);border:1px solid rgba(127,227,255,.45);border-radius:10px;padding:8px 10px;font-size:12px;color:#dbe9fb;box-shadow:0 8px 24px rgba(0,0,0,.5);pointer-events:none}')
    [void]$sb.Append('#tip h4{margin:0 0 6px;font-size:12px;color:#7fe3ff;font-weight:600}')
    [void]$sb.Append('#tip table{border-collapse:collapse;width:100%}')
    [void]$sb.Append('#tip td{padding:1px 0;white-space:nowrap}')
    [void]$sb.Append('#tip td:last-child{text-align:right;color:#eaf4ff;font-variant-numeric:tabular-nums}')
    [void]$sb.Append('#tip i{display:inline-block;width:8px;height:8px;border-radius:2px;margin-right:6px}')
    [void]$sb.Append('.empty{color:#7d8ea3;font-size:12px}')
    [void]$sb.Append('.kv{display:grid;grid-template-columns:120px 1fr;gap:4px 10px;font-size:12.5px;color:#a9bcd2}')
    [void]$sb.Append('footer{color:#69809a;font-size:11.5px;margin-top:24px}')
    [void]$sb.Append('</style></head><body><div class="wrap">')

    [void]$sb.Append('<h1>性能记录报告</h1>')
    $startStr = $rec.start.ToString('yyyy-MM-dd HH:mm:ss')
    $meta = '记录时段：' + $startStr + ' → ' + (Get-Date).ToString('HH:mm:ss')
    $meta += '　·　时长 ' + [string]$mm + ' 分 ' + [string]$ss + ' 秒　·　采样 ' + [string]$rec.t.Count + ' 点（1 秒 1 点）'
    [void]$sb.Append('<div class="meta">' + (Perf-Esc $meta) + '</div>')
    [void]$sb.Append('<div class="tipbar">鼠标移到任意曲线上 → 竖线会跟着走，右上角浮窗显示这一秒的全部数据（CPU/GPU 占用·温度·频率、网速、内存、功耗、帧率）。</div>')

    function Card([string]$title, $stat, $svgHtml, [string]$unit, [int]$dec = 1, [string]$key = '') {
      $line = '平均 <b>' + (Perf-Num $stat.avg $dec) + $unit + '</b>　·　最低 ' + (Perf-Num $stat.min $dec) + $unit + '　·　最高 ' + (Perf-Num $stat.max $dec) + $unit
      $cls = 'card'
      return '<section class="' + $cls + '"><h2>' + (Perf-Esc $title) + '</h2><div class="stat">' + $line + '</div><div class="plot" data-key="' + $key + '">' + $svgHtml + '<div class="cur"></div></div></section>'
    }

    [void]$sb.Append((Card 'CPU 占用' $cCpu (Perf-Svg $rec.cpu 0 100 '#61f7ff') ' %' 0 'cpu'))
    if ($cCpuT.max -le 0) { [void]$sb.Append('<section class="card"><h2>CPU 温度</h2><div class="empty">这次没读到温度读数（LibreHardwareMonitor 没就绪 / 传感器不支持）</div></section>') }
    else { [void]$sb.Append((Card 'CPU 温度' $cCpuT (Perf-Svg $rec.cpuT ([math]::Max(0, $cCpuT.min - 6)) ([math]::Max(60, $cCpuT.max + 6)) '#ffd166') '°C' 1 'cpuT')) }
    if ($cCpuC.max -le 0) { [void]$sb.Append('<section class="card"><h2>CPU 频率</h2><div class="empty">这次没读到频率读数（CPU 时钟传感器不可用）</div></section>') }
    else { [void]$sb.Append((Card 'CPU 频率' $cCpuC (Perf-Svg $rec.cpuClk ([math]::Max(0, $cCpuC.min - 200)) ($cCpuC.max + 200) '#9dff6d') ' MHz' 0 'cpuClk')) }
    [void]$sb.Append((Card 'GPU 占用' $cGpuL (Perf-Svg $rec.gpuL 0 100 '#7fe3ff') ' %' 0 'gpuL'))
    if ($cGpuT.max -le 0) { [void]$sb.Append('<section class="card"><h2>GPU 温度</h2><div class="empty">这次没读到 GPU 温度读数</div></section>') }
    else { [void]$sb.Append((Card 'GPU 温度' $cGpuT (Perf-Svg $rec.gpuT ([math]::Max(0, $cGpuT.min - 6)) ([math]::Max(60, $cGpuT.max + 6)) '#ff9f43') '°C' 1 'gpuT')) }
    if ($cGpuC.max -le 0) { [void]$sb.Append('<section class="card"><h2>GPU 频率</h2><div class="empty">这次没读到 GPU 频率读数（NVIDIA/AMD 驱动偶尔不给）</div></section>') }
    else { [void]$sb.Append((Card 'GPU 频率' $cGpuC (Perf-Svg $rec.gpuClk ([math]::Max(0, $cGpuC.min - 200)) ($cGpuC.max + 200) '#c78fff') ' MHz' 0 'gpuClk')) }
    [void]$sb.Append((Card '下载速度' $cRx (Perf-Svg $rec.rx 0 ([math]::Max(64, $cRx.max * 1.1)) '#6dffb0') ' KB/s' 1 'rx'))
    [void]$sb.Append((Card '上传速度' $cTx (Perf-Svg $rec.tx 0 ([math]::Max(16, $cTx.max * 1.1)) '#a0b8ff') ' KB/s' 1 'tx'))
    [void]$sb.Append((Card '内存使用率' $cMem (Perf-Svg $rec.mem 0 100 '#c78fff') ' %' 1 'mem'))
    [void]$sb.Append((Card '功耗' $cPow (Perf-Svg $rec.pow 0 ([math]::Max(60, $cPow.max * 1.15)) '#5ce1e6') ' W' 0 'pow'))
    $cCpuPow = Perf-Stat $rec.cpuPow
    $cGpuPow = Perf-Stat $rec.gpuPow
    if ($cCpuPow.max -le 0) { [void]$sb.Append('<section class="card"><h2>CPU 功耗</h2><div class="empty">这次没读到 CPU 功耗（主板的 CPU Package 传感器不可用）</div></section>') }
    else { [void]$sb.Append((Card 'CPU 功耗' $cCpuPow (Perf-Svg $rec.cpuPow 0 ([math]::Max(20, $cCpuPow.max * 1.2)) '#ff8f6b') ' W' 1 'cpuPow')) }
    if ($cGpuPow.max -le 0) { [void]$sb.Append('<section class="card"><h2>GPU 功耗</h2><div class="empty">这次没读到 GPU 功耗</div></section>') }
    else { [void]$sb.Append((Card 'GPU 功耗' $cGpuPow (Perf-Svg $rec.gpuPow 0 ([math]::Max(50, $cGpuPow.max * 1.2)) '#ffd166') ' W' 1 'gpuPow')) }
    $cDiskR = Perf-Stat $rec.diskR
    $cDiskW = Perf-Stat $rec.diskW
    [void]$sb.Append((Card ('磁盘读取 · ' + [string]$rec.diskName) $cDiskR (Perf-Svg $rec.diskR 0 ([math]::Max(8, $cDiskR.max * 1.15)) '#8fd3ff') ' MB/s' 2 'diskR'))
    [void]$sb.Append((Card ('磁盘写入 · ' + [string]$rec.diskName) $cDiskW (Perf-Svg $rec.diskW 0 ([math]::Max(8, $cDiskW.max * 1.15)) '#ffb28f') ' MB/s' 2 'diskW'))
    $cLow = Perf-Stat $rec.low1
    $fpsTitle = '帧率'
    try { if ($rec.targetName -and [string]$rec.fpsSrc -ne 'game') { $fpsTitle = '帧率 · 本窗口（没读到 ' + [string]$rec.targetName + ' 的帧率）' } } catch {}
    [void]$sb.Append((Card $fpsTitle $cFps (Perf-Svg $rec.fps 0 ([math]::Max(70, $cFps.max * 1.1)) '#9dff6d') ' 帧' 0 'fps'))
    [void]$sb.Append((Card '1% Low 帧率' $cLow (Perf-Svg $rec.low1 0 ([math]::Max(70, $cLow.max * 1.1)) '#ffd166') ' 帧' 0 'low1'))

    # 文字部分
    [void]$sb.Append('<section class="card"><h2>其他数据</h2><div class="kv">')
    $rows = @()
    $rows += @('CPU', (Perf-Esc ([string]$rec.cpuName)))
    if ($rec.memTotal -gt 0) { $rows += @('内存', ((Perf-Num ($rec.memTotal / 1024) 1) + ' GB' + $(if ($rec.memFreq) { ' · ' + $rec.memFreq } else { '' }))) }
    $gi = 0
    foreach ($g in $rec.gpuInfo) { $rows += @('GPU' + [string]$gi, (Perf-Esc ([string]$g))); $gi++ }
    $rows += @('显示器', (Perf-Esc ([string]$rec.disp)))
    $rows += @('峰值功耗', ((Perf-Num $cPow.max 0) + ' W'))
    $rows += @('帧率', ('平均 ' + (Perf-Num $cFps.avg 0) + ' 帧 · 最低 ' + (Perf-Num $cFps.min 0) + ' 帧'))
    $rows += @('监控硬盘', $(if ($rec.diskName) { (Perf-Esc ([string]$rec.diskName)) } else { 'C:' }))
    $rows += @('监控软件', $(if ($rec.targetName) { (Perf-Esc ([string]$rec.targetName + '（pid ' + [string]$rec.target + '）')) } else { '无（所有帧率）' }))
    $rows += @('采样间隔', '1 秒')
    $rows += @('记录上限', '1 小时（到点自动结束并出报告）')
    for ($i = 0; $i -lt $rows.Count; $i += 2) {
      if ($i + 1 -lt $rows.Count) { [void]$sb.Append('<div>' + [string]$rows[$i] + '</div><div>' + [string]$rows[$i + 1] + '</div>') }
    }
    [void]$sb.Append('</div></section>')

    # 交互数据（hover 用）
    $n = 0
    try { $n = $rec.t.Count } catch {}
    $t0Js = $rec.start.ToString('HH:mm:ss')
    [void]$sb.Append('<div id="tip"></div>')
    [void]$sb.Append('<script>var T0=' + (Perf-JsonStr $t0Js) + ';var DATA={n:' + [string]$n)
    [void]$sb.Append(',t:' + (Perf-JsonArr $rec.t 0))
    [void]$sb.Append(',cpu:' + (Perf-JsonArr $rec.cpu 1))
    [void]$sb.Append(',cpuT:' + (Perf-JsonArr $rec.cpuT 1))
    [void]$sb.Append(',cpuClk:' + (Perf-JsonArr $rec.cpuClk 0))
    [void]$sb.Append(',gpuL:' + (Perf-JsonArr $rec.gpuL 1))
    [void]$sb.Append(',gpuT:' + (Perf-JsonArr $rec.gpuT 1))
    [void]$sb.Append(',gpuClk:' + (Perf-JsonArr $rec.gpuClk 0))
    [void]$sb.Append(',rx:' + (Perf-JsonArr $rec.rx 1))
    [void]$sb.Append(',tx:' + (Perf-JsonArr $rec.tx 1))
    [void]$sb.Append(',mem:' + (Perf-JsonArr $rec.mem 1))
    [void]$sb.Append(',pow:' + (Perf-JsonArr $rec.pow 0))
    [void]$sb.Append(',fps:' + (Perf-JsonArr $rec.fps 0))
    [void]$sb.Append(',cpuPow:' + (Perf-JsonArr $rec.cpuPow 1))
    [void]$sb.Append(',gpuPow:' + (Perf-JsonArr $rec.gpuPow 1))
    [void]$sb.Append(',low1:' + (Perf-JsonArr $rec.low1 0))
    [void]$sb.Append(',diskR:' + (Perf-JsonArr $rec.diskR 2))
    [void]$sb.Append(',diskW:' + (Perf-JsonArr $rec.diskW 2))
    [void]$sb.Append('};')
    [void]$sb.Append('var META=[{k:"cpu",n:"CPU 占用",u:" %",d:0,c:"#61f7ff"},{k:"cpuT",n:"CPU 温度",u:"°C",d:1,c:"#ffd166"},{k:"cpuClk",n:"CPU 频率",u:" MHz",d:0,c:"#9dff6d"},{k:"gpuL",n:"GPU 占用",u:" %",d:0,c:"#7fe3ff"},{k:"gpuT",n:"GPU 温度",u:"°C",d:1,c:"#ff9f43"},{k:"gpuClk",n:"GPU 频率",u:" MHz",d:0,c:"#c78fff"},{k:"rx",n:"下载",u:" KB/s",d:1,c:"#6dffb0"},{k:"tx",n:"上传",u:" KB/s",d:1,c:"#a0b8ff"},{k:"mem",n:"内存",u:" %",d:1,c:"#c78fff"},{k:"pow",n:"功耗",u:" W",d:0,c:"#5ce1e6"},{k:"fps",n:"帧率",u:" 帧",d:0,c:"#9dff6d"},{k:"low1",n:"1% Low",u:" 帧",d:0,c:"#ffd166"},{k:"cpuPow",n:"CPU 功耗",u:" W",d:1,c:"#ff8f6b"},{k:"gpuPow",n:"GPU 功耗",u:" W",d:1,c:"#ffd166"},{k:"diskR",n:"磁盘读取",u:" MB/s",d:2,c:"#8fd3ff"},{k:"diskW",n:"磁盘写入",u:" MB/s",d:2,c:"#ffb28f"}];')
    $js = @'
(function () {
  var plots = [].slice.call(document.querySelectorAll(".plot"));
  var tip = document.getElementById("tip");
  var N = DATA.n || 0;
  if (!N) { return; }
  function fx(v, d) { return Number(v || 0).toFixed(d); }
  function pad(x) { return (x < 10 ? "0" : "") + x; }
  function show(ev) {
    var r = this.getBoundingClientRect();
    var f = (ev.clientX - r.left) / r.width;
    if (f < 0) { f = 0; }
    if (f > 1) { f = 1; }
    var i = Math.round(f * (N - 1));
    var pct = (N > 1 ? (i / (N - 1)) * 100 : 0) + "%";
    plots.forEach(function (p) {
      var c = p.querySelector(".cur");
      if (c) { c.style.display = "block"; c.style.left = pct; }
    });
    var t = DATA.t[i] || i;
    var mm = Math.floor(t / 60), ss = t % 60;
    var h = "<h4>第 " + (i + 1) + " 秒 · " + pad(mm) + ":" + pad(ss) + "　(" + T0 + " 起)</h4><table>";
    META.forEach(function (m) {
      var arr = DATA[m.k];
      var v = arr ? arr[i] : 0;
      h += '<tr><td><i style="background:' + m.c + '"></i>' + m.n + "</td><td>" + fx(v, m.d) + m.u + "</td></tr>";
    });
    h += "</table>";
    tip.innerHTML = h;
    tip.style.display = "block";
    var x = ev.clientX + 18, y = ev.clientY + 14;
    if (x + 250 > window.innerWidth) { x = ev.clientX - 260; }
    if (y + 320 > window.innerHeight) { y = window.innerHeight - 330; }
    if (y < 8) { y = 8; }
    tip.style.left = x + "px";
    tip.style.top = y + "px";
  }
  plots.forEach(function (p) {
    p.addEventListener("mousemove", show);
    p.addEventListener("mouseleave", function () {
      tip.style.display = "none";
      plots.forEach(function (q) {
        var c = q.querySelector(".cur");
        if (c) { c.style.display = "none"; }
      });
    });
  });
})();
'@
    [void]$sb.Append($js + '</script>')

    [void]$sb.Append('<footer>由 AI娘集中营 · 性能监控生成 · ' + (Get-Date).ToString('yyyy-MM-dd HH:mm:ss') + '　·　曲线可鼠标悬停查看逐秒数据</footer>')
    [void]$sb.Append('</div></body></html>')

    # CSV 导出：和 HTML 放在一起，方便丢进 Excel 或自己的分析脚本
    try {
      $csvPath = [System.IO.Path]::ChangeExtension($path, ".csv")
      $n = 0
      try { $n = $rec.t.Count } catch {}
      $rows = New-Object System.Collections.Generic.List[string]
      [void]$rows.Add("t_s,cpu_pct,cpu_temp_c,cpu_power_w,cpu_clk_mhz,gpu0_load_pct,gpu0_temp_c,gpu0_power_w,gpu0_clk_mhz,mem_pct,rx_kb_s,tx_kb_s,power_w,fps,1pct_low,disk_read_mb_s,disk_write_mb_s")
      for ($ci = 0; $ci -lt $n; $ci++) {
        $v = New-Object System.Collections.Generic.List[string]
        [void]$v.Add([string]$rec.t[$ci])
        [void]$v.Add(([string][math]::Round([double]($rec.cpu[$ci]), 1)))
        [void]$v.Add(([string][math]::Round([double]($rec.cpuT[$ci]), 1)))
        [void]$v.Add(([string][math]::Round([double]($rec.cpuPow[$ci]), 1)))
        [void]$v.Add(([string][math]::Round([double]($rec.cpuClk[$ci]), 0)))
        [void]$v.Add(([string][math]::Round([double]($rec.gpuL[$ci]), 1)))
        [void]$v.Add(([string][math]::Round([double]($rec.gpuT[$ci]), 1)))
        [void]$v.Add(([string][math]::Round([double]($rec.gpuPow[$ci]), 1)))
        [void]$v.Add(([string][math]::Round([double]($rec.gpuClk[$ci]), 0)))
        [void]$v.Add(([string][math]::Round([double]($rec.mem[$ci]), 1)))
        [void]$v.Add(([string][math]::Round([double]($rec.rx[$ci]), 1)))
        [void]$v.Add(([string][math]::Round([double]($rec.tx[$ci]), 1)))
        [void]$v.Add(([string][math]::Round([double]($rec.pow[$ci]), 1)))
        [void]$v.Add(([string][math]::Round([double]($rec.fps[$ci]), 0)))
        [void]$v.Add(([string]$rec.low1[$ci]))
        [void]$v.Add(([string][math]::Round([double]($rec.diskR[$ci]), 2)))
        [void]$v.Add(([string][math]::Round([double]($rec.diskW[$ci]), 2)))
        [void]$rows.Add(($v -join ","))
      }
      [System.IO.File]::WriteAllLines($csvPath, $rows, (New-Object System.Text.UTF8Encoding($false)))
      Perf-Log ("report: csv " + $csvPath + " (" + [string]$n + " 行)")
    } catch { Perf-Log ("report csv: " + $_.Exception.Message) }
    [System.IO.File]::WriteAllText($path, $sb.ToString(), (New-Object System.Text.UTF8Encoding($true)))
    return $path
  } catch {
    Perf-Log ('report: ' + $_.Exception.Message + ' @ ' + $_.ScriptStackTrace)
    return ''
  }
}

function Perf-JsonStr([string]$s) {
  try { return '"' + $s.Replace('\', '\\').Replace('"', '\"') + '"' } catch { return '""' }
}

# ── 9. 兼容旧接口：全量刷新（首帧 / 调试用）────────────────────────────────
function Update-PerfCards($ui, $st) {
  try {
    if (-not $ui) { return }
    Perf-Tick $ui
  } catch {}
}
