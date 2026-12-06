# DSH AI娘集中营 - 桌面挂件助手（单文件，随插件分发，不需要额外安装）
# v0.4.0: 统一透明桌面显示 + 常驻信息框（名字/余额/峰谷/今日消耗）+ 桌面菜单（大小/文本框/形态/记账/音效）
# 预留: 语音(Invoke-PetVoice) 与 碎碎念(Show-PetMutter) 入口。
param(
  [Parameter(Mandatory = $true)][string]$ConfigFile,
  [Parameter(Mandatory = $true)][string]$PosFile
)

Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase, System.Xaml, System.Windows.Forms, System.Drawing

$script:Pos = @{}
$script:Pets = @{}
$script:Players = New-Object System.Collections.ArrayList
$script:Session = New-Object Microsoft.PowerShell.Commands.WebRequestSession
$script:ConfigMtime = [datetime]::MinValue
$script:LastRecenterAt = 0
$script:PrefsFile = $PosFile + '.prefs.json'
$script:Prefs = @{}
$script:Wmp = $null
$script:App = New-Object System.Windows.Application
$script:App.ShutdownMode = [System.Windows.ShutdownMode]::OnExplicitShutdown

function Read-JsonFile([string]$path) {
  try {
    if (Test-Path -LiteralPath $path) {
      $raw = Get-Content -LiteralPath $path -Raw -Encoding UTF8
      if ($raw) { return ($raw | ConvertFrom-Json) }
    }
  } catch {}
  return $null
}

function Write-JsonFile([string]$path, $value) {
  try {
    $dir = Split-Path -Parent $path
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    ($value | ConvertTo-Json -Depth 8) | Set-Content -LiteralPath $path -Encoding UTF8
  } catch {}
}

function Load-Prefs() {
  $raw = Read-JsonFile $script:PrefsFile
  $script:Prefs = @{}
  if ($raw) {
    try {
      foreach ($p in $raw.PSObject.Properties) {
        $v = $p.Value
        $size = 340
        $ts = 1.0
        $form2 = $false
        $esports = $false
        $particles = $true
        $soundOn = $true
        $vol = 0.8
        if ($null -ne $v.size) { $size = [double]$v.size }
        if ($null -ne $v.textScale) { $ts = [double]$v.textScale }
        $form2 = ($v.form2 -eq $true)
        $esports = ($v.esports -eq $true)
        if ($null -ne $v.particles) { $particles = ($v.particles -ne $false) }
        if ($null -ne $v.soundOn) { $soundOn = ($v.soundOn -ne $false) }
        if ($null -ne $v.volume) { $vol = [double]$v.volume }
        $turns = @()
        if ($v.turns) {
          try {
            foreach ($t in @($v.turns)) {
              $turns += @{ at = [double]$t.at; amount = [double]$t.amount; currency = [string]$t.currency }
            }
          } catch {}
        }
        $mutterOn = $true
        $mutterDefault = $true
        $mutterOwn = $true
        $mutterWait = 60
        if ($null -ne $v.mutterOn) { $mutterOn = ($v.mutterOn -ne $false) }
        if ($null -ne $v.mutterDefault) { $mutterDefault = ($v.mutterDefault -ne $false) }
        if ($null -ne $v.mutterOwn) { $mutterOwn = ($v.mutterOwn -ne $false) }
        $alertOn = $true
        if ($null -ne $v.alertOn) { $alertOn = ($v.alertOn -ne $false) }
        if ($null -ne $v.mutterWait) { $mutterWait = [double]$v.mutterWait }
        if ($mutterWait -lt 10) { $mutterWait = 60 }
        if ($mutterWait -gt 600) { $mutterWait = 600 }
        $mutterFont = ''
        if ($null -ne $v.mutterFont) { $mutterFont = [string]$v.mutterFont }
        $mutterOffDefault = @()
        $mutterOffOwn = @()
        try { if ($v.mutterOffDefault) { $mutterOffDefault = @($v.mutterOffDefault) } } catch {}
        try { if ($v.mutterOffOwn) { $mutterOffOwn = @($v.mutterOffOwn) } } catch {}
        $script:Prefs[$p.Name] = @{ size = $size; textScale = $ts; form2 = $form2; soundOn = $soundOn; volume = $vol; turns = $turns; mutterOn = $mutterOn; mutterDefault = $mutterDefault; mutterOwn = $mutterOwn; mutterWait = $mutterWait; mutterFont = $mutterFont; esports = $esports; particles = $particles; mutterOffDefault = $mutterOffDefault; mutterOffOwn = $mutterOffOwn; alertOn = $alertOn }
      }
    } catch {}
  }
}

function Get-Prefs([string]$id) {
  if (-not $script:Prefs.ContainsKey($id)) {
    $script:Prefs[$id] = @{ size = 340; textScale = 1.0; form2 = $false; soundOn = $true; volume = 0.8; turns = @(); mutterOn = $true; mutterDefault = $true; mutterOwn = $true; mutterWait = 60; mutterFont = ''; esports = $false; particles = $true; mutterOffDefault = @(); mutterOffOwn = @(); alertOn = $true }
  }
  return $script:Prefs[$id]
}

function Save-Prefs() { Write-JsonFile $script:PrefsFile $script:Prefs }

function Save-Positions() {
  try {
    $out = @{}
    foreach ($k in $script:Pos.Keys) { $out[$k] = $script:Pos[$k] }
    Write-JsonFile $PosFile $out
  } catch {}
}

if (Test-Path -LiteralPath $PosFile) {
  $saved = Read-JsonFile $PosFile
  if ($saved) { foreach ($p in $saved.PSObject.Properties) { $script:Pos[$p.Name] = $p.Value } }
}
Load-Prefs

function New-Brush([string]$color, [double]$alpha = 1) {
  try {
    $c = [System.Windows.Media.ColorConverter]::ConvertFromString($color)
    $b = New-Object System.Windows.Media.SolidColorBrush($c)
    $b.Opacity = $alpha
    return $b
  } catch { return [System.Windows.Media.Brushes]::White }
}

function Format-Money($value, [string]$currency) {
  try {
    if ($null -eq $value) { return '—' }
    $v = [double]$value
    $cur = [string]$currency
    if ($cur -eq 'USD') { return ('$' + [math]::Round($v, 2)) }
    if ($cur -eq 'CNY' -or $cur -eq '') { return ('¥' + [math]::Round($v, 2)) }
    return ($cur + ' ' + [math]::Round($v, 2))
  } catch { return '—' }
}

function Play-Sound($st, [string]$path, [double]$volOverride = -1) {
  try {
    if (-not $st.Prefs.soundOn) {
      try { Add-Content -LiteralPath ($PosFile + '.snd.log') -Value ((Get-Date -Format 'HH:mm:ss') + ' skip soundOn=false ' + (Split-Path -Leaf $path)) -Encoding UTF8 } catch {}
      return
    }
    if ([string]::IsNullOrWhiteSpace($path)) { return }
    if (-not (Test-Path -LiteralPath $path)) { return }
    $rawVol = [double]$st.Prefs.volume
    if ($volOverride -ge 0) { $rawVol = $volOverride }
    $rawVol = [math]::Max(0, [math]::Min(1, $rawVol))
    $effVol = 0.5 + 0.5 * $rawVol
    $player = New-Object System.Windows.Media.MediaPlayer
    $state = @{ vol = $effVol }
    $player.add_MediaOpened({ param($sender, $e) try { $sender.IsMuted = $false; $sender.Volume = $state.vol } catch {} }.GetNewClosure())
    $player.Open((New-Object System.Uri($path)))
    $player.Volume = $effVol
    $player.Play()
    $player.Volume = $effVol
    [void]$script:Players.Add($player)
    if ($script:Players.Count -gt 12) { $script:Players.RemoveAt(0) }
    try { Add-Content -LiteralPath ($PosFile + '.snd.log') -Value ((Get-Date -Format 'HH:mm:ss') + ' play raw=' + $rawVol + ' eff=' + $effVol + ' override=' + $volOverride + ' ' + (Split-Path -Leaf $path)) -Encoding UTF8 } catch {}
  } catch {
    try { Add-Content -LiteralPath ($PosFile + '.snd.log') -Value ((Get-Date -Format 'HH:mm:ss') + ' error ' + $_.Exception.Message) -Encoding UTF8 } catch {}
  }
}

function Bounce($st) {
  try {
    $a1 = New-Object System.Windows.Media.Animation.DoubleAnimation(1.0, 0.86, [System.Windows.Duration]::new([TimeSpan]::FromMilliseconds(90)))
    $a1.AutoReverse = $true
    $st.Scale.BeginAnimation([System.Windows.Media.ScaleTransform]::ScaleYProperty, $a1)
    $a2 = New-Object System.Windows.Media.Animation.DoubleAnimation(1.0, 0.95, [System.Windows.Duration]::new([TimeSpan]::FromMilliseconds(90)))
    $a2.AutoReverse = $true
    $st.Scale.BeginAnimation([System.Windows.Media.ScaleTransform]::ScaleXProperty, $a2)
  } catch {}
}

function Set-PetImage($st, [string]$path) {
  try {
    if ([string]::IsNullOrWhiteSpace($path)) { return }
    $bmp = New-Object System.Windows.Media.Imaging.BitmapImage
    $bmp.BeginInit()
    $bmp.CacheOption = [System.Windows.Media.Imaging.BitmapCacheOption]::OnLoad
    $bmp.UriSource = New-Object System.Uri($path)
    $bmp.EndInit()
    $bmp.Freeze()
    $st.Img.Source = $bmp
  } catch {}
}

function Ensure-Session([string]$authUrl) {
  try {
    if ([string]::IsNullOrWhiteSpace($authUrl)) { return }
    Invoke-WebRequest -Uri $authUrl -WebSession $script:Session -UseBasicParsing -MaximumRedirection 6 -TimeoutSec 5 | Out-Null
  } catch {}
}

function Fetch-PetData($st) {
  $result = @{ ok = $false; balance = $null; currency = ''; isPeak = $false; peakAt = 0; today = $null; todayCurrency = ''; usageLabel = ''; at = 0 }
  try {
    $d = $st.Cfg.data
    if ($null -eq $d) { return $result }
    if ($d.ok -eq $true) { $result.ok = $true }
    if ($null -ne $d.balance) { $result.balance = [double]$d.balance }
    $result.currency = [string]$d.currency
    $result.isPeak = ($d.isPeak -eq $true)
    if ($null -ne $d.peakNextChangeAt) { $result.peakAt = [double]$d.peakNextChangeAt }
    if ($null -ne $d.todayUsage) { $result.today = [double]$d.todayUsage }
    $result.todayCurrency = [string]$d.todayUsageCurrency
    $result.usageLabel = [string]$d.usageLabel
    $result.at = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
  } catch {}
  return $result
}

function Peak-Text($st) {
  try {
    $isPeak = ($st.Data.isPeak -eq $true)
    $txt = '谷时'
    if ($isPeak) { $txt = '峰时' }
    $at = [double]$st.Data.peakAt
    if ($at -le 0) { return $txt + ' · 剩余 —' }
    $remain = [long]($at - [DateTimeOffset]::UtcNow.ToUnixTimeSeconds())
    if ($remain -lt 0) { $remain = 0 }
    $h = [int][math]::Floor($remain / 3600)
    $m = [int][math]::Floor(($remain % 3600) / 60)
    if ($h -gt 0) { return $txt + ' · 剩余 ' + $h + ' 小时 ' + $m + ' 分' }
    if ($m -gt 0) { return $txt + ' · 剩余 ' + $m + ' 分' }
    return $txt + ' · 剩余 ' + $remain + ' 秒'
  } catch { return '—' }
}
function Update-PetInfo($st) {
  try {
    if ($null -eq $st.TxtBalance) { return }
    $data = Fetch-PetData $st
    $st.Data = $data
    $st.TxtName.Text = [string]$st.Cfg.name
    if ($null -ne $data.balance) {
      $st.TxtBalance.Text = '余额 ' + (Format-Money $data.balance $data.currency)
    } else {
      $st.TxtBalance.Text = '余额 —'
    }
    $st.TxtPeak.Text = '峰谷 ' + (Peak-Text $st)
    if ($st.Data.isPeak -eq $true) {
      $st.TxtPeak.Foreground = New-Brush '#e04545' 1
    } else {
      $st.TxtPeak.Foreground = New-Brush '#2fa36b' 1
    }
    $turnText = '本次消耗 —'
    if ($null -ne $st.LastTurn -and $null -ne $st.LastTurn.amount) {
      $tcur = [string]$st.LastTurn.currency
      if ([string]::IsNullOrWhiteSpace($tcur)) { $tcur = [string]$data.currency }
      $turnText = '本次消耗 ' + (Format-Money $st.LastTurn.amount $tcur)
    } elseif ($null -ne $st.Prefs.turns -and @($st.Prefs.turns).Count -gt 0) {
      $lastT = @($st.Prefs.turns)[-1]
      $tcur = [string]$lastT.currency
      if ([string]::IsNullOrWhiteSpace($tcur)) { $tcur = [string]$data.currency }
      $turnText = '本次消耗 ' + (Format-Money $lastT.amount $tcur)
    }
    $st.TxtTurn.Text = $turnText
    if ($null -ne $data.today) {
      $cur = [string]$data.todayCurrency
      if ([string]::IsNullOrWhiteSpace($cur)) { $cur = [string]$data.currency }
      $st.TxtToday.Text = '今日消耗 ' + (Format-Money $data.today $cur)
    } else {
      $st.TxtToday.Text = '今日消耗 —'
    }
  } catch {}
}

function Apply-PetLayout($st) {
  try {
    $size = [double]$st.Prefs.size
    if ($size -lt 120) { $size = 120 }
    if ($size -gt 760) { $size = 760 }
    $ts = [double]$st.Prefs.textScale
    if ($ts -lt 0.7) { $ts = 0.7 }
    if ($ts -gt 2.0) { $ts = 2.0 }
    $font = [math]::Round(15.0 * $ts, 1)
    $lineH = [math]::Round($font * 1.5, 1)
    $infoH = [math]::Round(6 * $lineH + 42, 1)
    $infoW = [math]::Round([math]::Max($size * 0.72, 175 * $ts), 1)
    $w = [math]::Round([math]::Max($infoW + 16, $size * 1.12), 1)
    $h = [math]::Round($size + $infoH + 14, 1)

    $st.Img.Width = $size
    $st.Img.Height = $size
    $st.Win.Width = $w
    $st.Win.Height = $h
    $st.InfoBorder.Width = $infoW
    $st.InfoBorder.Padding = New-Object System.Windows.Thickness(10, 10, 10, 10)
    try {
      $waL = [System.Windows.SystemParameters]::WorkArea
      $l2 = [double]$st.Win.Left
      $t2 = [double]$st.Win.Top
      if ($l2 -lt $waL.Left) { $l2 = $waL.Left }
      if ($t2 -lt $waL.Top) { $t2 = $waL.Top }
      if ($l2 -gt ($waL.Right - $w)) { $l2 = $waL.Right - $w }
      if ($t2 -gt ($waL.Bottom - $h)) { $t2 = $waL.Bottom - $h }
      $st.Win.Left = $l2
      $st.Win.Top = $t2
    } catch {}
    $st.TxtName.FontSize = $font
    $st.TxtBalance.FontSize = $font
    $st.TxtPeak.FontSize = [math]::Max(9, $font - 1.5)
    $st.TxtToday.FontSize = [math]::Max(9, $font - 1.5)
    if ($st.TxtTurn) { $st.TxtTurn.FontSize = [math]::Max(9, $font - 1.5) }
    $st.Size = $size
  } catch {}
}

function Size-Level([double]$size) {
  $l = [int][math]::Round((($size - 140) / 31))
  if ($l -lt 1) { $l = 1 }
  if ($l -gt 20) { $l = 20 }
  return $l
}
function Level-Size([int]$level) {
  if ($level -lt 1) { $level = 1 }
  if ($level -gt 20) { $level = 20 }
  return [double](140 + $level * 31)
}
function Text-Level([double]$ts) {
  $l = [int][math]::Round((($ts - 0.7) / 0.0684)) + 1
  if ($l -lt 1) { $l = 1 }
  if ($l -gt 20) { $l = 20 }
  return $l
}
function Level-Text([int]$level) {
  if ($level -lt 1) { $level = 1 }
  if ($level -gt 20) { $level = 20 }
  return [double](0.7 + ($level - 1) * 0.0684)
}
function New-StepButton([string]$text) {
  $b = New-Object System.Windows.Controls.Border
  $b.CornerRadius = New-Object System.Windows.CornerRadius(8)
  $b.Background = New-Brush '#eef0f7' 1
  $b.Width = 28
  $b.Height = 24
  $b.Cursor = [System.Windows.Input.Cursors]::Hand
  $b.Margin = New-Object System.Windows.Thickness(5, 0, 0, 0)
  $tb = New-Object System.Windows.Controls.TextBlock
  $tb.Text = $text
  $tb.FontSize = 14
  $tb.HorizontalAlignment = [System.Windows.HorizontalAlignment]::Center
  $tb.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
  $tb.Foreground = New-Brush '#2a2140' 1
  $b.Child = $tb
  return $b
}

function New-RoundButton([string]$text, [string]$bg, [string]$fg, [double]$height, [double]$radius) {
  $b = New-Object System.Windows.Controls.Border
  $b.CornerRadius = New-Object System.Windows.CornerRadius($radius)
  $b.Background = New-Brush $bg 1
  $b.Height = $height
  $b.HorizontalAlignment = [System.Windows.HorizontalAlignment]::Stretch
  $b.Margin = New-Object System.Windows.Thickness(0, 8, 0, 0)
  $b.Cursor = [System.Windows.Input.Cursors]::Hand
  $tb = New-Object System.Windows.Controls.TextBlock
  $tb.Text = $text
  $tb.FontSize = 12
  $tb.HorizontalAlignment = [System.Windows.HorizontalAlignment]::Center
  $tb.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
  $tb.Foreground = New-Brush $fg 1
  $b.Child = $tb
  return $b
}

function Position-Menu($st) {
  try {
    if (-not $st.MenuWin) { return }
    $wa = [System.Windows.SystemParameters]::WorkArea
    $w = [double]$st.MenuWin.Width
    $h = [double]$st.MenuWin.Height
    $left = [double]($st.Win.Left - $w - 4)
    if ($left -lt $wa.Left) { $left = [double]($st.Win.Left + $st.Win.Width + 10) }
    if (($left + $w) -gt $wa.Right) { $left = [double]($wa.Right - $w) }
    $top = [double]($st.Win.Top + $st.Win.Height - $h - 6)
    if ($top -lt $wa.Top) { $top = [double]$wa.Top }
    if (($top + $h) -gt $wa.Bottom) { $top = [double]($wa.Bottom - $h) }
    $st.MenuWin.Left = $left
    $st.MenuWin.Top = $top
  } catch {}
}

function Layout-StateRow($st) {
  try {
    if (-not $st.StateRow -or -not $st.FormBtn) { return }
    if ($st.Prefs.esports -eq $true) {
      $st.FormBtn.Visibility = [System.Windows.Visibility]::Collapsed
      if ($st.EsportsBtn) { $st.EsportsBtn.Width = 150; $st.EsportsBtn.Margin = New-Object System.Windows.Thickness(0, 0, 6, 0) }
      if ($st.ParticlesBtn) { $st.ParticlesBtn.Width = 150; $st.ParticlesBtn.Margin = New-Object System.Windows.Thickness(0) }
    } else {
      $st.FormBtn.Visibility = [System.Windows.Visibility]::Visible
      if ($st.FormBtn) { $st.FormBtn.Width = 98; $st.FormBtn.Margin = New-Object System.Windows.Thickness(0, 0, 6, 0) }
      if ($st.EsportsBtn) { $st.EsportsBtn.Width = 98; $st.EsportsBtn.Margin = New-Object System.Windows.Thickness(0, 0, 6, 0) }
      if ($st.ParticlesBtn) { $st.ParticlesBtn.Width = 98; $st.ParticlesBtn.Margin = New-Object System.Windows.Thickness(0) }
    }
  } catch {}
}

function Load-HardwareInfo($st) {
  try {
    if ($st.HwInfo) { return $st.HwInfo }
    $cpu = Get-CimInstance Win32_Processor -ErrorAction Stop | Select-Object -First 1
    $gpu = Get-CimInstance Win32_VideoController -ErrorAction SilentlyContinue | Where-Object { $_.Name -and $_.Name -notlike '*Microsoft Basic*' } | Select-Object -First 1
    $ram = 0
    try { $ram = [math]::Round([double]$gpu.AdapterRAM / 1GB, 1) } catch {}
    $st.HwInfo = @{
      cpuName = ([string]$cpu.Name).Trim()
      cpuCores = [string]$cpu.NumberOfCores
      cpuThreads = [string]$cpu.NumberOfLogicalProcessors
      cpuClock = [string]$cpu.MaxClockSpeed
      gpuName = if ($gpu) { ([string]$gpu.Name).Trim() } else { '未检测到独显' }
      gpuRam = $ram
    }
    return $st.HwInfo
  } catch { return $null }
}

function Update-HardwareInfo($st) {
  try {
    if (-not $st.CpuText -or -not $st.GpuText) { return }
    $info = Load-HardwareInfo $st
    $cpuLoad = '—'
    try {
      $cpu = Get-CimInstance Win32_Processor -ErrorAction SilentlyContinue | Select-Object -First 1
      if ($cpu -and $null -ne $cpu.LoadPercentage) { $cpuLoad = [string]$cpu.LoadPercentage + '%' }
    } catch {}
    $gpuUsed = ''
    try {
      $nvsmi = Get-Command nvidia-smi.exe -ErrorAction SilentlyContinue
      if ($nvsmi) {
        $line = & $nvsmi.Source --query-gpu=utilization.gpu,memory.used,memory.total --format=csv,noheader,nounits 2>$null | Select-Object -First 1
        if ($line) { $gpuUsed = ' · GPU ' + ($line -replace ',', ' / ') }
      }
    } catch {}
    if ($info) {
      $cpuClockGHz = if ([double]$info.cpuClock -gt 0) { [math]::Round([double]$info.cpuClock / 1000, 2) } else { 0 }
      $st.CpuText.Text = 'CPU  ' + $info.cpuName + '  ·  ' + $info.cpuCores + 'C/' + $info.cpuThreads + 'T  ·  ' + $cpuClockGHz + 'GHz  ·  使用 ' + $cpuLoad
      $gpuRamText = if ($info.gpuRam -gt 0) { '  ·  ' + [string]$info.gpuRam + 'GB' } else { '' }
      $st.GpuText.Text = 'GPU  ' + $info.gpuName + $gpuRamText + $gpuUsed
    }
  } catch {}
}

function Start-HardwareTimer($st) {
  try {
    if ($st.HwTimer) { $st.HwTimer.Stop(); $st.HwTimer = $null }
    Update-HardwareInfo $st
    $t = New-Object System.Windows.Threading.DispatcherTimer
    $t.Interval = [TimeSpan]::FromSeconds(3)
    $t.Tag = $st
    $t.add_Tick({ param($sender, $e) try { Update-HardwareInfo $sender.Tag } catch {} })
    $t.Start()
    $st.HwTimer = $t
  } catch {}
}

function Update-PerfTexts($cpuText, $gpuText) {
  try {
    $cpu = Get-CimInstance Win32_Processor -ErrorAction SilentlyContinue | Select-Object -First 1
    $gpu = Get-CimInstance Win32_VideoController -ErrorAction SilentlyContinue | Where-Object { $_.Name -and $_.Name -notlike '*Microsoft Basic*' } | Select-Object -First 1
    if ($cpu) {
      $clock = if ([double]$cpu.MaxClockSpeed -gt 0) { [math]::Round([double]$cpu.MaxClockSpeed / 1000, 2) } else { 0 }
      $cpuText.Text = 'CPU  ' + ([string]$cpu.Name).Trim() + [char]10 + '核心/线程  ' + [string]$cpu.NumberOfCores + 'C / ' + [string]$cpu.NumberOfLogicalProcessors + 'T   最大频率  ' + [string]$clock + 'GHz' + [char]10 + '当前使用率  ' + [string]$cpu.LoadPercentage + '%   插槽  ' + [string]$cpu.SocketDesignation
    }
    if ($gpu) {
      $vram = try { [math]::Round([double]$gpu.AdapterRAM / 1GB, 1) } catch { 0 }
      $gpuText.Text = 'GPU  ' + ([string]$gpu.Name).Trim() + [char]10 + '显存  ' + [string]$vram + 'GB   驱动  ' + [string]$gpu.DriverVersion + [char]10 + '分辨率  ' + [string]$gpu.CurrentHorizontalResolution + ' × ' + [string]$gpu.CurrentVerticalResolution
    }
  } catch {}
}

function Draw-PerfChartRange($canvas, $poly, $vals, [double]$minVal, [double]$maxVal) {
  try {
    $w = [double]$canvas.Width; $h = [double]$canvas.Height
    if ($w -le 0) { $w = 420 }; if ($h -le 0) { $h = 80 }
    $pts = New-Object System.Windows.Media.PointCollection
    $n = $vals.Count
    for ($i = 0; $i -lt $n; $i++) {
      $x = 4 + ($w - 8) * $i / [math]::Max(1, ($n - 1))
      $v = [math]::Max($minVal, [math]::Min($maxVal, [double]$vals[$i]))
      $y = ($h - 6) - ($h - 12) * (($v - $minVal) / [math]::Max(0.5, ($maxVal - $minVal)))
      $pts.Add((New-Object System.Windows.Point($x, $y)))
    }
    $poly.Points = $pts
  } catch {}
}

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

function Draw-PerfChart($canvas, $poly, $vals, [double]$maxVal) {
  try {
    $w = [double]$canvas.Width
    $h = [double]$canvas.Height
    if ($w -le 0) { $w = 420 }
    if ($h -le 0) { $h = 80 }
    $pts = New-Object System.Windows.Media.PointCollection
    $n = $vals.Count
    for ($i = 0; $i -lt $n; $i++) {
      $x = 4 + ($w - 8) * $i / [math]::Max(1, ($n - 1))
      $v = [math]::Max(0, [math]::Min($maxVal, [double]$vals[$i]))
      $y = ($h - 6) - ($h - 12) * ($v / [math]::Max(1, $maxVal))
      $pts.Add((New-Object System.Windows.Point($x, $y)))
    }
    $poly.Points = $pts
  } catch {}
}

function New-PerfChartFor($parent) {
  $c = New-Object System.Windows.Controls.Canvas
  $c.Width = 500
  $c.Height = 55
  $c.Background = New-Brush '#071026' 0.55
  $p = New-Object System.Windows.Shapes.Polyline
  $p.Stroke = New-Brush '#6ff7ff' 1
  $p.StrokeThickness = 2
  [void]$c.Children.Add($p)
  [void]$parent.Children.Add($c)
  return @{ canvas = $c; poly = $p; history = New-Object System.Collections.ArrayList }
      dispPolys = $dispPolys; dispHistories = $dispHistories; dispAvgList = $dispAvgList; dispCanvas = $dispCanvas
      fpsCanvas = $fpsCanvas; fpsPoly = $fpsPoly; fpsHist = New-Object System.Collections.ArrayList; fpsText = $fpsText; fpsSpark = $fpsSpark
      gpuLoadCurrent = @(); gpuVolt = @(); gpuPower = @(); netText = $netText; netRx = $netRxChart; netTx = $netTxChart; netLastRx = -1; netLastTx = -1; netLastTick = [DateTime]::Now; powText = $powText; powChart = $powChart; powPeak = 0; memChart = $memChart; gameFps = 0; memTotalMB = 0; memFreq = ''
}

function Open-Performance($st) {
  try {
    $win = New-Object System.Windows.Window
    $win.WindowStyle = [System.Windows.WindowStyle]::None
    $win.AllowsTransparency = $true
    $win.Background = [System.Windows.Media.Brushes]::Transparent
    $win.ShowInTaskbar = $true
    $win.Title = [string]$st.Cfg.name + ' 性能监控'
    $win.Topmost = $true
    $win.Width = 560
    $win.Height = 760
    $border = New-Object System.Windows.Controls.Border
    $border.CornerRadius = New-Object System.Windows.CornerRadius(14)
    $border.Background = New-Brush '#0d1530' 0.98
    $border.BorderThickness = New-Object System.Windows.Thickness(1.5)
    $border.BorderBrush = New-Brush '#6ff7ff' 0.9
    $border.Padding = New-Object System.Windows.Thickness(12)
    $win.Content = $border

    $root = New-Object System.Windows.Controls.Grid
    $border.Child = $root
    $rows = New-Object System.Windows.Controls.RowDefinition
    $rows.Height = [System.Windows.GridLength]::Auto
    $row2 = New-Object System.Windows.Controls.RowDefinition
    $row2.Height = New-Object System.Windows.GridLength(1, [System.Windows.GridUnitType]::Star)
    $row3 = New-Object System.Windows.Controls.RowDefinition
    $row3.Height = [System.Windows.GridLength]::Auto
    [void]$root.RowDefinitions.Add($rows)
    [void]$root.RowDefinitions.Add($row2)
    [void]$root.RowDefinitions.Add($row3)

    $titleBar = New-Object System.Windows.Controls.Border
    $titleBar.Background = [System.Windows.Media.Brushes]::Transparent
    $titleBar.Margin = New-Object System.Windows.Thickness(0, 0, 0, 8)
    $titleGrid = New-Object System.Windows.Controls.Grid
    $titleText = New-Object System.Windows.Controls.TextBlock
    $titleText.Text = '⚡ 性能监控 · ' + [string]$st.Cfg.name
    $titleText.FontSize = 18
    $titleText.FontWeight = [System.Windows.FontWeights]::SemiBold
    $titleText.Foreground = New-Brush '#6ff7ff' 1
    $titleText.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
    [void]$titleGrid.Children.Add($titleText)
    $btnStack = New-Object System.Windows.Controls.StackPanel
    $btnStack.Orientation = [System.Windows.Controls.Orientation]::Horizontal
    $btnStack.HorizontalAlignment = [System.Windows.HorizontalAlignment]::Right
    $btnStack.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
    $closeBtn = New-RoundButton '✕' '#1b2456' '#e6f7ff' 28 12
    $closeBtn.Width = 34
    $closeBtn.Height = 28
    $closeBtn.Margin = New-Object System.Windows.Thickness(6, 0, 0, 0)
    $closeBtn.HorizontalAlignment = [System.Windows.HorizontalAlignment]::Right
    $closeBtn.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
    $closeBtn.Tag = $win
    try { $closeBtn.Child.VerticalAlignment = [System.Windows.VerticalAlignment]::Center; $closeBtn.Child.TextAlignment = [System.Windows.TextAlignment]::Center; $closeBtn.Child.FontSize = 14; $closeBtn.Child.FontFamily = New-Object System.Windows.Media.FontFamily('Segoe UI Symbol'); $closeBtn.Child.LineHeight = 28; $closeBtn.Child.LineStackingStrategy = [System.Windows.LineStackingStrategy]::BlockLineHeight } catch {}
    $closeBtn.add_MouseLeftButtonDown({ param($sender, $e) try { $e.Handled = $true } catch {} })
    $closeBtn.add_MouseLeftButtonUp({ param($sender, $e) try { $sender.Tag.Close(); $e.Handled = $true } catch {} })
    # close added after min

    $minBtn = New-RoundButton '−' '#1b2456' '#e6f7ff' 28 12
    $minBtn.Width = 34
    $minBtn.Height = 28
    $minBtn.Margin = New-Object System.Windows.Thickness(0)
    try { $minBtn.Child.VerticalAlignment = [System.Windows.VerticalAlignment]::Center; $minBtn.Child.TextAlignment = [System.Windows.TextAlignment]::Center; $minBtn.Child.FontSize = 14; $minBtn.Child.FontFamily = New-Object System.Windows.Media.FontFamily('Segoe UI Symbol'); $minBtn.Child.LineHeight = 28; $minBtn.Child.LineStackingStrategy = [System.Windows.LineStackingStrategy]::BlockLineHeight } catch {}
    $minBtn.add_MouseLeftButtonDown({ param($sender, $e) try { $e.Handled = $true } catch {} })
    $minBtn.add_MouseLeftButtonUp({
      param($sender, $e)
      try { $sender.Tag.win.WindowState = [System.Windows.WindowState]::Minimized; $e.Handled = $true } catch {}
    })
    [void]$btnStack.Children.Add($minBtn)
    [void]$btnStack.Children.Add($closeBtn)
    [void]$titleGrid.Children.Add($btnStack)
    $titleBar.Child = $titleGrid
    [System.Windows.Controls.Grid]::SetRow($titleBar, 0)
    [void]$root.Children.Add($titleBar)

    $scroll = New-Object System.Windows.Controls.ScrollViewer
    $scroll.VerticalScrollBarVisibility = [System.Windows.Controls.ScrollBarVisibility]::Hidden
    [System.Windows.Controls.Grid]::SetRow($scroll, 1)
    [void]$root.Children.Add($scroll)
    $cards = New-Object System.Windows.Controls.StackPanel
    $scroll.Content = $cards

    $memCard = New-PerfCard '内存'
    $memText = Add-PerfLine $memCard '正在读取...' 18
    $memChart = New-PerfChartFor $memCard.stack
    [void]$cards.Children.Add($memCard.border)

    $cpuCard = New-PerfCard 'CPU'
    $cpuName = Add-PerfLine $cpuCard '正在读取...' 17
    $cpuDetail = Add-PerfLine $cpuCard '' 14
    [void]$cards.Children.Add($cpuCard.border)

    $gpuCards = @()
    $gpuList = @(Get-CimInstance Win32_VideoController -ErrorAction SilentlyContinue | Where-Object { $_.Name -and $_.Name -notlike '*Microsoft Basic*' })
    for ($i = 0; $i -lt $gpuList.Count; $i++) {
      $gc = New-PerfCard ('GPU' + $i)
      $gName = Add-PerfLine $gc (([string]$gpuList[$i].Name).Trim()) 16
      $gDetail = Add-PerfLine $gc '' 14
      $gTitle = Add-PerfLine $gc '实时曲线 · GPU 占用' 12
      $gChart = New-PerfChartFor $gc.stack
      $gChart = New-PerfChartFor $gc.stack
      [void]$cards.Children.Add($gc.border)
      $gpuCards += @{ card = $gc; name = $gName; detail = $gDetail; chart = $gChart }
    }

    $dispCard = New-PerfCard '显示器'
    $dispText = Add-PerfLine $dispCard '正在读取...' 15
    $dispCanvas = New-Object System.Windows.Controls.Canvas
    $dispCanvas.Width = 500
    $dispCanvas.Height = 70
    $dispCanvas.Background = New-Brush '#071026' 0.55
    $dispPolys = @()
    $dispHistories = @()
    try { $screenCount = @([System.Windows.Forms.Screen]::AllScreens).Count } catch { $screenCount = 2 }
    $chartColors = @('#6ff7ff', '#ffd166', '#ff5ea8', '#a0ffcf')
    $initRates = @()
    try { $initRates = @(Get-CimInstance Win32_VideoController -ErrorAction SilentlyContinue | ForEach-Object { [int]$_.CurrentRefreshRate }) } catch {}
    for ($di = 0; $di -lt $screenCount; $di++) {
      $pp = New-Object System.Windows.Shapes.Polyline
      $pp.Stroke = New-Brush $chartColors[$di % $chartColors.Count] 1
      $pp.StrokeThickness = 2
      $ir0 = if ($di -lt $initRates.Count -and $initRates[$di] -gt 0) { [int]$initRates[$di] } else { 60 }
      $pc = New-Object System.Windows.Media.PointCollection
      $y0 = 64 - 52 * ([math]::Min(144, $ir0) / 144.0)
      $pc.Add((New-Object System.Windows.Point(4, $y0)))
      $pc.Add((New-Object System.Windows.Point(496, $y0)))
      $pp.Points = $pc
      [void]$dispCanvas.Children.Add($pp)
      $dispPolys += $pp
      $dispHistories += (New-Object System.Collections.ArrayList)
      $dispAvgList = @()
    }
    $dispAvgList = @()
    for ($dj = 0; $dj -lt $screenCount; $dj++) {
      $ir = if ($dj -lt $initRates.Count -and $initRates[$dj] -gt 0) { [string]$initRates[$dj] } else { '60' }
      $da = Add-PerfLine $dispCard ('显示器' + [string]($dj + 1) + ' 平均 ' + $ir + ' FPS') 13
      $dispAvgList += $da
    }
    try {
      for ($di = 1; $di -lt $dispPolys.Count; $di++) { $dispPolys[$di].Visibility = [System.Windows.Visibility]::Collapsed }
      if ($dispPolys.Count -gt 0) { $dispPolys = @($dispPolys[0]); $dispHistories = @($dispHistories[0]) }
      if ($dispAvgList.Count -gt 0) { $dispAvgList[0].Text = '当前界面：— 帧'; for ($di = 1; $di -lt $dispAvgList.Count; $di++) { $dispAvgList[$di].Visibility = [System.Windows.Visibility]::Collapsed }; $dispAvgList = @($dispAvgList[0]) }
    } catch {}
    try { if ($dispAvgList.Count -gt 0) { $dispAvgList[0].Visibility = [System.Windows.Visibility]::Visible } } catch {}
    try { $dispCanvas.Visibility = [System.Windows.Visibility]::Collapsed } catch {}
    $fpsCanvas = New-Object System.Windows.Controls.Canvas
    $fpsCanvas.Width = 500
    $fpsCanvas.Height = 80
    $fpsCanvas.Background = New-Brush '#071026' 0.55
    $fpsPoly = New-Object System.Windows.Shapes.Polyline
    $fpsPoly.Stroke = New-Brush '#6ff7ff' 1
    $fpsPoly.StrokeThickness = 2
    [void]$fpsCanvas.Children.Add($fpsPoly)
    [void]$dispCard.stack.Children.Add($fpsCanvas)
    [void]$dispCard.stack.Children.Add($dispCanvas)
    [void]$cards.Children.Add($dispCard.border)

    try { if ($fpsCanvas) { $fpsCanvas.Visibility = [System.Windows.Visibility]::Collapsed } } catch {}
    $fpsCard = New-PerfCard '帧率'
    $fpsText = Add-PerfLine $fpsCard '当前界面：— 帧' 24
    try { $fpsText.FontFamily = New-Object System.Windows.Media.FontFamily('Segoe UI Symbol'); $fpsText.Foreground = New-Brush '#6ff7ff' 1; $fpsText.TextAlignment = [System.Windows.TextAlignment]::Left } catch {}
    try { $fpsText.TextWrapping = [System.Windows.TextWrapping]::NoWrap } catch {}
    try { $fpsText.Foreground = New-Brush '#dff6ff' 1 } catch {}
    try { $fpsText.FontFamily = New-Object System.Windows.Media.FontFamily('Segoe UI Symbol') } catch {}
    $fpsSpark = Add-PerfLine $fpsCard '' 28 '#6ff7ff'
    try { $fpsSpark.FontFamily = New-Object System.Windows.Media.FontFamily('Segoe UI Symbol'); $fpsSpark.FontWeight = [System.Windows.FontWeights]::Bold; $fpsSpark.Visibility = [System.Windows.Visibility]::Visible } catch {}
    try { $fpsSpark.Visibility = [System.Windows.Visibility]::Collapsed } catch {}
    try { $fpsSpark.FontFamily = New-Object System.Windows.Media.FontFamily('Segoe UI Symbol'); $fpsSpark.FontWeight = [System.Windows.FontWeights]::Bold } catch {}
    $fpsCanvas = New-Object System.Windows.Controls.Canvas
    $fpsCanvas.Width = 500
    $fpsCanvas.Height = 90
    $fpsCanvas.Background = New-Brush '#071026' 0.55
    $fpsPoly = New-Object System.Windows.Shapes.Polyline
    $fpsPoly.Stroke = New-Brush '#6ff7ff' 1
    $fpsPoly.StrokeThickness = 2
    [void]$fpsCanvas.Children.Add($fpsPoly)
    $fpc = New-Object System.Windows.Media.PointCollection
    $fpc.Add((New-Object System.Windows.Point(4, 45)))
    $fpc.Add((New-Object System.Windows.Point(496, 45)))
    $fpsPoly.Points = $fpc
    try { $fpsCanvas.Visibility = [System.Windows.Visibility]::Collapsed } catch {}
    [void]$fpsCard.stack.Children.Add($fpsCanvas)
    try { $fpsCanvas.Visibility = [System.Windows.Visibility]::Collapsed } catch {}

    $st.PerfFpsCanvas = $fpsCanvas
    $st.PerfFpsHist = New-Object System.Collections.ArrayList
    [void]$cards.Children.Add($fpsCard.border)

    $netCard = New-PerfCard '网络'
    $netText = Add-PerfLine $netCard '↑ 0 KB/s    ↓ 0 KB/s' 15
    $netRxChart = New-PerfChartFor $netCard.stack
    $netTxChart = New-PerfChartFor $netCard.stack
    try { $netTxChart.poly.Stroke = New-Brush '#ff9f43' 1 } catch {}
    [void]$cards.Children.Add($netCard.border)

    $powCard = New-PerfCard '功耗'
    $powText = Add-PerfLine $powCard '当前 — / 峰值 —' 15
    $powChart = New-PerfChartFor $powCard.stack
    [void]$cards.Children.Add($powCard.border)

    $chartCard = New-PerfCard '实时曲线 · CPU 使用率'
    $canvas = New-Object System.Windows.Controls.Canvas
    $canvas.Width = 500
    $canvas.Height = 90
    $canvas.Background = New-Brush '#071026' 0.55
    $poly = New-Object System.Windows.Shapes.Polyline
    $poly.Stroke = New-Brush '#6ff7ff' 1
    $poly.StrokeThickness = 2
    [void]$canvas.Children.Add($poly)
    [void]$chartCard.stack.Children.Add($canvas)
    [void]$cpuCard.stack.Children.Add($chartCard.border)

    $footer = New-Object System.Windows.Controls.StackPanel
    [System.Windows.Controls.Grid]::SetRow($footer, 2)
    [void]$root.Children.Add($footer)
    $refresh = New-RoundButton '刷新参数' '#1b2456' '#e6f7ff' 34 13
    $refresh.Margin = New-Object System.Windows.Thickness(0, 6, 0, 4)
    [void]$footer.Children.Add($refresh)
    $close2 = New-RoundButton '关闭窗口' '#eef0f7' '#2a2140' 34 13
    $close2.Tag = $win
    $close2.add_MouseLeftButtonDown({ param($sender, $e) try { $e.Handled = $true } catch {} })
    $close2.add_MouseLeftButtonUp({ param($sender, $e) try { $sender.Tag.Close(); $e.Handled = $true } catch {} })
    [void]$footer.Children.Add($close2)
    try { $minBtn.Tag = @{ win = $win; scroll = $scroll; footer = $footer; min = $false; h = $win.Height } } catch {}

    $ui = @{
      mem = $memText; cpuName = $cpuName; cpuDetail = $cpuDetail
      memChart = $memChart; memTotalMB = 0; memFreq = ''; gameFps = 0
      fpsCanvas = $fpsCanvas; fpsPoly = $fpsPoly; fpsHist = New-Object System.Collections.ArrayList; fpsText = $fpsText
      netText = $netText; netRx = $netRxChart; netTx = $netTxChart; netLastRx = -1; netLastTx = -1; netLastTick = [DateTime]::Now
      powText = $powText; powChart = $powChart; powPeak = 0
      gpus = $gpuCards; disp = $dispText
      history = New-Object System.Collections.ArrayList
      dispPolys = $dispPolys; dispHistories = $dispHistories; dispAvgList = $dispAvgList; dispCanvas = $dispCanvas
      gpuLoadCurrent = @(); gpuVolt = @(); gpuPower = @()
    }
    $ui.fpsCanvas = $fpsCanvas; $ui.fpsPoly = $fpsPoly
    if (-not $ui.fpsHist) { $ui.fpsHist = New-Object System.Collections.ArrayList }
    $script:PerfFrames = 0
    $renderHandler = [System.EventHandler]{ param($s, $e) try { $script:PerfFrames += 1 } catch {} }
    try { [System.Windows.Media.CompositionTarget]::add_Rendering($renderHandler) } catch {}
    $script:PerfCpuCounter = New-Object System.Diagnostics.PerformanceCounter('Processor', '% Processor Time', '_Total')
    try { $script:PerfMemCounter = New-Object System.Diagnostics.PerformanceCounter('Memory', '% Committed Bytes In Use') } catch {}
    try { [void]$script:PerfCpuCounter.NextValue() } catch {}

    $refresh.Tag = @{ ui = $ui; st = $st; poly = $poly; canvas = $canvas }
    $refresh.add_MouseLeftButtonUp({
      param($sender, $e)
      try {
        $tag = $sender.Tag
        Update-PerfCards $tag.ui $tag.st
        $e.Handled = $true
      } catch {}
    })

    $timer = New-Object System.Windows.Threading.DispatcherTimer
    $timer.Interval = [TimeSpan]::FromSeconds(1)
    $timer.Tag = @{ ui = $ui; title = $titleText; base = $titleText.Text; poly = $poly; canvas = $canvas; st = $st; ticks = 0 }
    $timer.add_Tick({
      param($sender, $e)
      try {
        $tag = $sender.Tag
        $load = 0
        try { $load = [math]::Round([double]$script:PerfCpuCounter.NextValue(), 0) } catch {}
        $ui = $tag.ui
        try {
          if ($tag.fpsFile -and (Test-Path $tag.fpsFile)) {
            $line = [string](Get-Content -LiteralPath $tag.fpsFile -Raw -ErrorAction SilentlyContinue)
            $parts = $line.Trim().Split('|')
            if ($parts.Count -ge 1) { $ui.gameFps = [int]$parts[0] }
          }
        } catch {}
        try {
          $tlive = Update-LhmTemps $tag.st
          if ($tlive.cpu -gt 0 -and $ui.cpuTemp) { $ui.cpuTemp = [string]$tlive.cpu + '°C' }
          for ($gi = 0; $gi -lt $ui.gpus.Count; $gi++) {
            try {
              $ct = if ($gi -lt $tlive.gpus.Count) { [string]$tlive.gpus[$gi] + '°C' } else { '—' }
              $cl = if ($gi -lt $tlive.loads.Count) { [string][math]::Round([double]$tlive.loads[$gi]) + '%' } else { '—' }
              $cv = if ($gi -lt $tlive.volts.Count) { [string][math]::Round([double]$tlive.volts[$gi], 2) + 'V' } else { '—' }
              $cp = if ($gi -lt $tlive.powers.Count) { [string][math]::Round([double]$tlive.powers[$gi]) + 'W' } else { '—' }
              if ($ui.gpus[$gi].info) { $ui.gpus[$gi].detail.Text = [string]$ui.gpus[$gi].info + ' · 温度 ' + $ct + ' 占用 ' + $cl + ' 电压 ' + $cv + ' 功耗 ' + $cp }
              if ($gi -lt $tlive.loads.Count) { $ui.gpuLoadCurrent = $tlive.loads }
              if ($ui.powText -and $tlive.powers.Count -gt 0) {
                $pw = 0.0; foreach ($pv in $tlive.powers) { $pw += [double]$pv }
                if ($pw -gt $ui.powPeak) { $ui.powPeak = $pw }
                $ui.powText.Text = '当前 ' + [string][math]::Round($pw) + 'W / 峰值 ' + [string][math]::Round($ui.powPeak) + 'W'
                if ($ui.powChart) { [void]$ui.powChart.history.Add($pw); while ($ui.powChart.history.Count -gt 40) { $ui.powChart.history.RemoveAt(0) }; Draw-PerfChart $ui.powChart.canvas $ui.powChart.poly $ui.powChart.history 500 }
              }
            } catch {}
          }
        } catch {}
        $ui.gameFps = 0
        $fpsNow = [int]$script:PerfFrames
        $script:PerfFrames = 0
        $plotFps = if ($ui.gameFps -gt 0) { [int]$ui.gameFps } else { [math]::Min($fpsNow, 60) }
        try {
          if ($tag.st.PerfFpsHist) {
            [void]$tag.st.PerfFpsHist.Add($plotFps)
            while ($tag.st.PerfFpsHist.Count -gt 40) { $tag.st.PerfFpsHist.RemoveAt(0) }
            $fmn = 1000.0; $fmx = 0.0
            foreach ($vv in $tag.st.PerfFpsHist) { if ([double]$vv -lt $fmn) { $fmn = [double]$vv }; if ([double]$vv -gt $fmx) { $fmx = [double]$vv } }
            if ($fmn -gt $fmx) { $fmn = 0; $fmx = 1 }
            $lo = $fmn - 1; $hi = $fmx + 1
            if (($hi - $lo) -lt 2) { $hi = $lo + 2 }
            $tag.st.PerfFpsCanvas.Children.Clear()
            $n = $tag.st.PerfFpsHist.Count
            for ($fi = 0; $fi -lt $n; $fi++) {
              $fx = 4 + 492 * $fi / [math]::Max(1, ($n - 1))
              $fv = [double]$tag.st.PerfFpsHist[$fi]
              $fy = 80 - (($fv - $lo) / ($hi - $lo)) * 68
              $ln = New-Object System.Windows.Shapes.Line
              $ln.X1 = $fx; $ln.X2 = $fx; $ln.Y1 = 80; $ln.Y2 = $fy
              $ln.Stroke = New-Brush '#6ff7ff' 1
              $ln.StrokeThickness = 2
              [void]$tag.st.PerfFpsCanvas.Children.Add($ln)
            }
          }
        } catch {}
        try {
          if (-not $tag.st.PerfFpsHist) { $tag.st.PerfFpsHist = New-Object System.Collections.ArrayList }
          $sparkChars = '▁▂▃▄▅▆▇█'
          $svals = @($tag.st.PerfFpsHist)
          if ($svals.Count -gt 0) {
            $smin = ($svals | Measure-Object -Minimum).Minimum
            $smax = ($svals | Measure-Object -Maximum).Maximum
            if ($smax -le $smin) { $smax = $smin + 1 }
            $spark = ''
            foreach ($sv in $svals) {
              $idx = [int][math]::Floor((([double]$sv - $smin) / ($smax - $smin)) * 7)
              if ($idx -lt 0) { $idx = 0 }; if ($idx -gt 7) { $idx = 7 }
              $spark += $sparkChars[$idx]
            }
            $ui.spark = $spark
          }
        } catch {}
        try {
          if ($tag.st.PerfSparkText -and $tag.st.PerfFpsHist -and $tag.st.PerfFpsHist.Count -gt 0) {
            $vals = @($tag.st.PerfFpsHist)
            if ($vals.Count -gt 30) { $vals = $vals[($vals.Count - 30)..($vals.Count - 1)] }
            $mnv = ($vals | Measure-Object -Minimum).Minimum
            $chars = '▁▂▃▄▅▆▇█'
            $sp = ''
            foreach ($vv in $vals) {
              $ix = [int][math]::Round(([double]$vv - $mnv))
              if ($ix -lt 0) { $ix = 0 }; if ($ix -gt 7) { $ix = 7 }
              $sp += $chars[$ix]
            }
            $tag.st.PerfSparkText.Text = $sp
          }
        } catch {}
        $glNote = (@(Get-Process -Name java,javaw -ErrorAction SilentlyContinue).Count -gt 0)
        try {
          if ($ui.fpsText) {
            $sparkChars = '▁▂▃▄▅▆▇█'
            $si = [int][math]::Floor((([double]$plotFps - 45.0) / 20.0) * 7)
            if ($si -lt 0) { $si = 0 }; if ($si -gt 7) { $si = 7 }
            $ui.spark = [string]$ui.spark + [string]$sparkChars[$si]
            if ($ui.spark.Length -gt 22) { $ui.spark = $ui.spark.Substring($ui.spark.Length - 22) }
            $sidx = [int][math]::Floor(([double]$plotFps / 70.0) * 7)
            if ($sidx -lt 0) { $sidx = 0 }; if ($sidx -gt 7) { $sidx = 7 }
            $svals = @($ui.fpsHist)
          if ($svals.Count -gt 0) {
            $smin = ($svals | Measure-Object -Minimum).Minimum
            $smax = ($svals | Measure-Object -Maximum).Maximum
            if (($smax - $smin) -lt 2) { $smin = $smin - 0.5; $smax = $smax + 1.5 }
            $spark2 = ''
            foreach ($sv in $svals) {
              $sidx2 = [int][math]::Floor((([double]$sv - $smin) / ($smax - $smin)) * 7)
              if ($sidx2 -lt 0) { $sidx2 = 0 }; if ($sidx2 -gt 7) { $sidx2 = 7 }
              $spark2 += $sparkChars[$sidx2]
            }
            $ui.spark = $spark2
          }
            if ($ui.spark.Length -gt 40) { $ui.spark = $ui.spark.Substring($ui.spark.Length - 40) }
            try { $ui.fpsSpark.Text = [string]$ui.spark } catch {}
            $ui.fpsText.Text = if ($glNote) { 'OpenGL 软件帧率无法读取' } else { '当前界面：' + [string]$plotFps + ' 帧' + [char]10 + [string]$ui.spark }
          }
        } catch {}
        if ($ui.gameFps -le 0 -and $ui.dispAvgList) {
          for ($dj = 0; $dj -lt $ui.dispAvgList.Count; $dj++) { try { $ui.dispAvgList[0].Text = if ($glNote) { 'OpenGL 软件帧率无法读取' } else { '当前界面：' + [string]$plotFps + ' 帧' } } catch {} }
        }
        if ($ui.gameFps -gt 0 -and $ui.dispAvgList) { for ($dj = 0; $dj -lt $ui.dispAvgList.Count; $dj++) { try { $ui.dispAvgList[0].Text = if ($glNote) { 'OpenGL 软件帧率无法读取' } else { '当前界面：' + [string]$plotFps + ' 帧' } } catch {} } }
        $script:PerfFrames = 0
        for ($gi = 0; $gi -lt $ui.gpus.Count; $gi++) {
          try {
            $gv = if ($gi -lt $ui.gpuLoadCurrent.Count) { [double]$ui.gpuLoadCurrent[$gi] } else { 0 }
            $gch = $ui.gpus[$gi].chart
            [void]$gch.history.Add($gv)
            while ($gch.history.Count -gt 40) { $gch.history.RemoveAt(0) }
            Draw-PerfChart $gch.canvas $gch.poly $gch.history 100
          } catch {}
        }
        $sumAll = 0; $cntAll = 0
        for ($di = 0; $di -lt $ui.dispHistories.Count; $di++) {
          try {
            $h = $ui.dispHistories[$di]
            [void]$h.Add($plotFps)
            while ($h.Count -gt 40) { $h.RemoveAt(0) }
            $mn = 1000.0; $mx = 0.0
            foreach ($vv in $h) { if ([double]$vv -lt $mn) { $mn = [double]$vv }; if ([double]$vv -gt $mx) { $mx = [double]$vv } }
            if ($mn -gt $mx) { $mn = 0; $mx = 1 }
            $pad = 0.5; if (($mx - $mn) -lt 2) { $pad = 1.0 } elseif (($mx - $mn) -gt 20) { $pad = 3.0 }
            Draw-PerfChartRange $ui.dispCanvas $ui.dispPolys[$di] $h ($mn - $pad) ($mx + $pad)
            foreach ($vv in $h) { $sumAll += [double]$vv; $cntAll++ }
          } catch {}
        }
        for ($di = 0; $di -lt $ui.dispHistories.Count; $di++) {
          try {
            $hh = $ui.dispHistories[$di]
            if ($hh.Count -gt 0 -and $ui.dispAvgList.Count -gt $di) {
              $ss = 0; foreach ($vv in $hh) { $ss += [double]$vv }
              $ui.dispAvgList[0].Text = '当前界面：' + [string]$fpsNow + ' 帧'
            }
          } catch {}
        }
        try {
          $rx = 0.0; $tx = 0.0
          foreach ($ni in [System.Net.NetworkInformation.NetworkInterface]::GetAllNetworkInterfaces()) {
            try { $st = $ni.GetIPStatistics(); $rx += [double]$st.BytesReceived; $tx += [double]$st.BytesSent } catch {}
          }
          $now = [DateTime]::Now
          if ($ui.netLastRx -ge 0) {
            $sec = [math]::Max(0.2, ($now - $ui.netLastTick).TotalSeconds)
            $rxRate = [math]::Max(0, ($rx - $ui.netLastRx) / $sec)
            $txRate = [math]::Max(0, ($tx - $ui.netLastTx) / $sec)
            $ui.netText.Text = '↑ ' + [string]([math]::Round($txRate / 1KB, 1)) + ' KB/s    ↓ ' + [string]([math]::Round($rxRate / 1KB, 1)) + ' KB/s'
            [void]$ui.netRx.history.Add($rxRate); while ($ui.netRx.history.Count -gt 40) { $ui.netRx.history.RemoveAt(0) }
            [void]$ui.netTx.history.Add($txRate); while ($ui.netTx.history.Count -gt 40) { $ui.netTx.history.RemoveAt(0) }
            Draw-PerfChart $ui.netRx.canvas $ui.netRx.poly $ui.netRx.history 10485760
            Draw-PerfChart $ui.netTx.canvas $ui.netTx.poly $ui.netTx.history 10485760
          }
          $ui.netLastRx = $rx; $ui.netLastTx = $tx; $ui.netLastTick = $now
        } catch { try { $ui.netText.Text = '↑ 0 KB/s    ↓ 0 KB/s' } catch {} }
        $hist = $ui.history
        [void]$hist.Add($load)
        while ($hist.Count -gt 40) { $hist.RemoveAt(0) }
        Draw-PerfChart $tag.canvas $tag.poly $hist 100
        if ($ui.cpuDetail) { $ui.cpuDetail.Text = '使用率 ' + [string]$load + '%   ·   温度 ' + [string]$ui.cpuTemp }
        try { if ($script:PerfMemCounter -and $ui.mem) { $mp = [math]::Round([double]$script:PerfMemCounter.NextValue(), 1); $used = [math]::Round(($mp / 100.0) * [double]$ui.memTotalMB, 0); $ui.mem.Text = '内存使用率 ' + [string]$mp + '%   ' + [string]$used + 'MB / ' + [string]$ui.memTotalMB + 'MB   ' + [string]$ui.memFreq
          if ($ui.memChart) {
            [void]$ui.memChart.history.Add($mp)
            while ($ui.memChart.history.Count -gt 40) { $ui.memChart.history.RemoveAt(0) }
            $mh = $ui.memChart.history
            $mn = 100.0; $mx = 0.0
            foreach ($vv in $mh) { if ([double]$vv -lt $mn) { $mn = [double]$vv }; if ([double]$vv -gt $mx) { $mx = [double]$vv } }
            if (($mx - $mn) -lt 1.0) { $mn = $mn - 0.5; $mx = $mx + 0.5 }
            else { $mn = $mn - 0.5; $mx = $mx + 0.5 }
            Draw-PerfChartRange $ui.memChart.canvas $ui.memChart.poly $mh $mn $mx
          }
        } } catch {}
        $tag.title.Text = $tag.base
        $script:PerfFrames = 0
      } catch {}
    })
    $timer.Start()
    $win.Tag = @{ render = $renderHandler; timer = $timer }
    $win.Add_Closed({
      param($sender, $e)
      try { [System.Windows.Media.CompositionTarget]::remove_Rendering($sender.Tag.render) } catch {}
      try { $sender.Tag.timer.Stop() } catch {}
      try { Set-Content -LiteralPath $sender.Tag.fpsStop -Value 'stop' -Encoding ASCII } catch {}
      try { Stop-Process -Id $sender.Tag.monitor.Id -Force -ErrorAction SilentlyContinue } catch {}
      try { $script:PerfCpuCounter.Dispose() } catch {}
      try { $script:PerfMemCounter.Dispose() } catch {}
    })

    Update-PerfCards $ui $st

    # 拖动
    $drag = @{ on = $false; sx = 0; sy = 0; wx = 0; wy = 0 }
    $titleBar.Tag = @{ win = $win; drag = $drag }
    $titleBar.Add_MouseLeftButtonDown({
      param($sender, $e)
      try {
        $tg = $sender.Tag; $win = $tg.win; $drag = $tg.drag
        $p = $sender.PointToScreen($e.GetPosition($sender))
        $drag.on = $true; $drag.sx = $p.X; $drag.sy = $p.Y; $drag.wx = $win.Left; $drag.wy = $win.Top
        [void]$sender.CaptureMouse(); $e.Handled = $true
      } catch {}
    })
    $titleBar.Add_MouseMove({
      param($sender, $e)
      try {
        $tg = $sender.Tag; $win = $tg.win; $drag = $tg.drag
        if (-not $drag.on) { return }
        $p = $sender.PointToScreen($e.GetPosition($sender))
        $dxPx = $p.X - $drag.sx; $dyPx = $p.Y - $drag.sy
        $dpi = [System.Windows.Media.VisualTreeHelper]::GetDpi($win)
        $dx = $dxPx / $dpi.DpiScaleX; $dy = $dyPx / $dpi.DpiScaleY
        $wa = [System.Windows.SystemParameters]::WorkArea
        $nl = $drag.wx + $dx; $nt = $drag.wy + $dy
        if ($nl -lt $wa.Left) { $nl = $wa.Left }
        if ($nt -lt $wa.Top) { $nt = $wa.Top }
        if ($nl -gt ($wa.Right - $win.Width)) { $nl = $wa.Right - $win.Width }
        if ($nt -gt ($wa.Bottom - $win.Height)) { $nt = $wa.Bottom - $win.Height }
        $win.Left = $nl; $win.Top = $nt
      } catch {}
    })
    $titleBar.Add_MouseLeftButtonUp({
      param($sender, $e)
      try { [void]$sender.ReleaseMouseCapture(); $sender.Tag.drag.on = $false; $e.Handled = $true } catch {}
    })

    $wa = [System.Windows.SystemParameters]::WorkArea
    $left = [double]($st.Win.Left - 580)
    if ($left -lt $wa.Left) { $left = [double]($st.Win.Left + $st.Win.Width + 8) }
    if (($left + $win.Width) -gt $wa.Right) { $left = [double]($wa.Right - $win.Width) }
    $top = [double]($st.Win.Top + $st.Win.Height - $win.Height)
    if ($top -lt $wa.Top) { $top = [double]$wa.Top }
    if (($top + $win.Height) -gt $wa.Bottom) { $top = [double]($wa.Bottom - $win.Height) }
    $win.Left = $left; $win.Top = $top
    $win.Show()
    try {
      $fpsFile = Join-Path $env:TEMP 'dsh-ai-hub-fps.txt'
      $fpsStop = Join-Path $env:TEMP 'dsh-ai-hub-fps.stop'
      $needStart = $true
      if (Test-Path $fpsFile) { try { if (((Get-Date) - (Get-Item $fpsFile).LastWriteTime).TotalSeconds -lt 15) { $needStart = $false } } catch {} }
      if ($needStart) { Start-Process powershell.exe -Verb RunAs -ArgumentList @('-NoProfile','-ExecutionPolicy','Bypass','-File',(Join-Path $PSScriptRoot 'fps-monitor.ps1'),'-OutFile',$fpsFile,'-StopFile',$fpsStop,'-InitialPid',0,'-ParentPid',$PID) }
      $timer.Tag.fpsFile = $fpsFile
    } catch {}
    try { $win.Activate() } catch {}
  } catch {}
}

function Initialize-Lhm($st) {
  try {
    if ($st.LhmTried) { return }
    $st.LhmTried = $true
    $dir = Join-Path $env:LOCALAPPDATA 'DSH-AI-Widget-Hub\lhm'
    if (-not (Test-Path (Join-Path $dir 'LibreHardwareMonitorLib.dll'))) {
      New-Item -ItemType Directory -Force -Path $dir | Out-Null
      $src = Join-Path $PSScriptRoot 'lhm'
      if (Test-Path $src) { Copy-Item (Join-Path $src '*') $dir -Recurse -Force -ErrorAction SilentlyContinue }
    }
    $dll = Join-Path $dir 'LibreHardwareMonitorLib.dll'
    if (-not (Test-Path $dll)) { return }
    try { Get-ChildItem $dir -Filter *.dll | Unblock-File -ErrorAction SilentlyContinue; Unblock-File $dll -ErrorAction SilentlyContinue } catch {}
    $script:LhmDir = $dir
    [System.AppDomain]::CurrentDomain.add_AssemblyResolve({
      param($s, $e)
      try {
        $name = (New-Object System.Reflection.AssemblyName($e.Name)).Name
        $p = Join-Path $script:LhmDir ($name + '.dll')
        if (Test-Path $p) { return [System.Reflection.Assembly]::LoadFrom($p) }
      } catch {}
      return $null
    })
    Add-Type -Path $dll
    $c = New-Object LibreHardwareMonitor.Hardware.Computer
    $c.IsCpuEnabled = $true
    $c.IsGpuEnabled = $true
    $c.IsMotherboardEnabled = $false
    $c.Open()
    $st.Lhm = $c
  } catch {}
}

function Update-LhmTemps($st) {
  $res = @{ cpu = -1; gpus = @(); loads = @(); volts = @(); powers = @(); mems = @() }
  try {
    Initialize-Lhm $st
    if (-not $st.Lhm) { return $res }
    $cpuVals = @()
    $gpuT = @()
    $gpuL = @()
    $gpuV = @()
    $gpuP = @()
    $gpuM = @()
    foreach ($hw in $st.Lhm.Hardware) {
      try { $hw.Update() } catch {}
      $ht = [string]$hw.HardwareType
      if ($ht -like '*Cpu*') {
        foreach ($sen in $hw.Sensors) {
          try {
            if ([string]$sen.SensorType -eq 'Temperature' -and $null -ne $sen.Value) { $cpuVals += [double]$sen.Value }
          } catch {}
        }
      } elseif ($ht -like '*Gpu*') {
        $tv = 0; $lv = -1; $vv = -1; $pv = -1; $mv = 0
        foreach ($sen in $hw.Sensors) {
          try {
            $stype = [string]$sen.SensorType
            $nm = [string]$sen.Name
            if ($null -eq $sen.Value) { continue }
            $val = [double]$sen.Value
            if ($stype -eq 'Temperature' -and $nm -eq 'GPU Core') { $tv = $val }
            elseif ($stype -eq 'Load' -and $nm -eq 'GPU Core') { $lv = $val }
            elseif ($stype -eq 'Voltage' -and $nm -eq 'GPU Core') { $vv = $val }
            elseif ($stype -eq 'Power' -and $nm -like 'GPU Package*') { $pv = $val }
            elseif ($stype -eq 'SmallData' -and $nm -eq 'GPU Memory Total') { $mv = $val }
          } catch {}
        }
        $gpuT += $tv
        $gpuL += $lv
        $gpuV += $vv
        $gpuP += $pv
        $gpuM += $mv
      }
    }
    if ($cpuVals.Count -gt 0) {
      $best = ($cpuVals | Where-Object { $_ -gt 0 } | Measure-Object -Maximum).Maximum
      if ($null -ne $best) { $res.cpu = [math]::Round([double]$best, 1) }
    }
    $res.gpus = @($gpuT | Where-Object { $_ -gt 0 })
    $res.loads = @($gpuL | Where-Object { $_ -ge 0 })
    $res.volts = @($gpuV | Where-Object { $_ -gt 0 })
    $res.powers = @($gpuP | Where-Object { $_ -ge 0 })
    $res.mems = @($gpuM | Where-Object { $_ -gt 0 })
  } catch {}
  return $res
}

function Get-GameFps() {
  try {
    $proc = Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowTitle -match 'Minecraft' } | Select-Object -First 1
    if (-not $proc) { return 0 }
    $exe = Join-Path $PSScriptRoot 'presentmon\PresentMon.exe'
    if (-not (Test-Path $exe)) { return 0 }
    $lines = @(& $exe --process_id $proc.Id --timed 1 --output_stdout --v1_metrics --no_console_stats 2>$null)
    if ($lines.Count -lt 2) { return 0 }
    $hdr = [string]$lines[0]
    $cols = $hdr.Split(',')
    $idx = -1
    for ($i = 0; $i -lt $cols.Count; $i++) { if ($cols[$i].Trim() -eq 'msBetweenPresents') { $idx = $i; break } }
    if ($idx -lt 0) { return 0 }
    $sum = 0.0; $n = 0
    for ($i = 1; $i -lt $lines.Count; $i++) {
      $p = ([string]$lines[$i]).Split(',')
      if ($p.Count -gt $idx) {
        $v = 0.0
        if ([double]::TryParse($p[$idx], [ref]$v) -and $v -gt 0) { $sum += $v; $n++ }
      }
    }
    if ($n -gt 0) { return [math]::Round(1000 / ($sum / $n), 0) }
  } catch {}
  return 0
}

function Update-PerfCards($ui, $st) {
  $temps = Update-LhmTemps $st
  $ui.gameFps = Get-GameFps
  $cpuTempText = if ($temps.cpu -gt 0) { [string]$temps.cpu + '°C' } else { '—' }
  $ui.cpuTemp = $cpuTempText
  try {
    $os = Get-CimInstance Win32_OperatingSystem -ErrorAction Stop
    if ($os) {
      $tot = [math]::Round([double]$os.TotalVisibleMemorySize / 1MB, 1)
      $free = [math]::Round([double]$os.FreePhysicalMemory / 1MB, 1)
      $used = [math]::Round($tot - $free, 1)
      $pct = if ($tot -gt 0) { [math]::Round($used / $tot * 100, 1) } else { 0 }
      $totMB = [math]::Round([double]$os.TotalVisibleMemorySize / 1KB, 0)
      $usedMB = [math]::Round($totMB - [double]$os.FreePhysicalMemory / 1KB, 0)
      $ui.memTotalMB = $totMB
      $freq = ''
      try {
        $rams = @(Get-CimInstance Win32_PhysicalMemory -ErrorAction SilentlyContinue)
        if ($rams.Count -gt 0) { $sp = ($rams | ForEach-Object { [int]$_.Speed } | Measure-Object -Maximum).Maximum; if ($sp -gt 0) { $freq = [string]$sp + 'MHz' } }
      } catch {}
      if ($freq) { $ui.memFreq = $freq }
      if ($ui.mem) { $ui.mem.Text = '内存使用率 ' + [string]$pct + '%   ' + [string]$usedMB + 'MB / ' + [string]$totMB + 'MB   ' + [string]$ui.memFreq + '   CAS/时序 N/A' }
    }
  } catch {}
  try {
    $cpu = Get-CimInstance Win32_Processor -ErrorAction Stop | Select-Object -First 1
    if ($cpu -and $ui.cpuName) {
      $clock = if ([double]$cpu.MaxClockSpeed -gt 0) { [math]::Round([double]$cpu.MaxClockSpeed / 1000, 2) } else { 0 }
      $ui.cpuName.Text = ([string]$cpu.Name).Trim()
      $ui.cpuDetail.Text = [string]$cpu.NumberOfCores + 'C / ' + [string]$cpu.NumberOfLogicalProcessors + 'T   ' + [string]$clock + 'GHz   使用率 ' + [string]$cpu.LoadPercentage + '%   ·   温度 —'
    }
  } catch {}
  try {
    $gpuUtil = '—'
    try {
      $eng = Get-CimInstance Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine -ErrorAction Stop
      $sum = ($eng | Measure-Object -Property UtilizationPercentage -Sum).Sum
      if ($null -ne $sum) { $gpuUtil = [string]([math]::Round([math]::Min(100, $sum), 1)) + '%' }
    } catch {}
    $gpus = @(Get-CimInstance Win32_VideoController -ErrorAction Stop | Where-Object { $_.Name -and $_.Name -notlike '*Microsoft Basic*' })
    for ($i = 0; $i -lt $ui.gpus.Count; $i++) {
      if ($i -ge $gpus.Count) { continue }
      $g = $gpus[$i]
      $vram = 0
      try {
        if ($i -lt $temps.mems.Count -and $temps.mems[$i] -gt 0) { $vram = [math]::Round([double]$temps.mems[$i] / 1024, 1) }
        else { $vram = [math]::Round([double]$g.AdapterRAM / 1GB, 1) }
      } catch { $vram = 0 }
      $ui.gpus[$i].name.Text = ([string]$g.Name).Trim()
      $ui.gpus[$i].info = '显存 ' + [string]$vram + 'GB   驱动 ' + [string]$g.DriverVersion + '   ' + [string]$g.CurrentHorizontalResolution + '×' + [string]$g.CurrentVerticalResolution
      $ui.gpus[$i].detail.Text = [string]$ui.gpus[$i].info + ' · 温度 ' + $(if ($i -lt $temps.gpus.Count) { [string]$temps.gpus[$i] + '°C' } else { '—' }) + '   占用 ' + $(if ($i -lt $temps.loads.Count) { [string][math]::Round([double]$temps.loads[$i]) + '%' } else { $gpuUtil }) + '   电压 ' + $(if ($i -lt $temps.volts.Count) { [string][math]::Round([double]$temps.volts[$i], 2) + 'V' } else { '—' }) + '   功耗 ' + $(if ($i -lt $temps.powers.Count) { [string][math]::Round([double]$temps.powers[$i]) + 'W' } else { '—' })
    try { $ui.gpuUtilValue = [double]([string]$gpuUtil -replace '%','') } catch { $ui.gpuUtilValue = 0 }
    }
  } catch {}
  try {
    $mons = @(Get-CimInstance Win32_DesktopMonitor -ErrorAction SilentlyContinue | Sort-Object PNPDeviceID)
    $adapters = @(Get-CimInstance Win32_VideoController -ErrorAction SilentlyContinue | Where-Object { $_.Name -and $_.Name -notlike '*Microsoft Basic*' })
    $lines = @()
    for ($si = 0; $si -lt $mons.Count; $si++) {
      $w = [int]$mons[$si].ScreenWidth
      $h = [int]$mons[$si].ScreenHeight
      $rate = 60
      $isPrimary = $false
      for ($ai = 0; $ai -lt $adapters.Count; $ai++) {
        if ([int]$adapters[$ai].CurrentHorizontalResolution -eq $w -and [int]$adapters[$ai].CurrentVerticalResolution -eq $h) {
          if ([int]$adapters[$ai].CurrentRefreshRate -gt 0) { $rate = [int]$adapters[$ai].CurrentRefreshRate }
          if ($ai -eq 0) { $isPrimary = $true }
          break
        }
      }
      $primary = if ($isPrimary) { ' [主]' } else { '' }
      $lines += ([string]($si + 1) + ': ' + [string]$w + '×' + [string]$h + $primary + '   ' + [string]$rate + 'Hz')
      if ($ui.dispAvgList -and $ui.dispAvgList.Count -gt $si) { try { $ui.dispAvgList[$si].Text = '显示器' + [string]($si + 1) + ' 刷新率 ' + [string]$rate + 'Hz' } catch {} }
    }
    if ($ui.disp) { $ui.disp.Text = '共 ' + [string]$mons.Count + ' 台' + [char]10 + ($lines -join [char]10) }
      if ($ui.gameFps -gt 0 -and $ui.dispAvgList) { for ($dj = 0; $dj -lt $ui.dispAvgList.Count; $dj++) { try { $ui.dispAvgList[$dj].Text = '显示器' + [string]($dj + 1) + ' 游戏 ' + [string]$ui.gameFps + ' FPS' } catch {} } }
  } catch {}
}

function Open-Menu($st) {
  try {
    if ($st.MenuWin) { try { $st.MenuWin.Close() } catch {}; $st.MenuWin = $null; return }
    $accent = [string]$st.Cfg.accent
    $win = New-Object System.Windows.Window
    $win.WindowStyle = [System.Windows.WindowStyle]::None
    $win.AllowsTransparency = $true
    $win.Background = [System.Windows.Media.Brushes]::Transparent
    $win.ShowInTaskbar = $false
    $win.Topmost = $true
    $win.ResizeMode = [System.Windows.ResizeMode]::NoResize
    $win.Width = 370
    $win.Height = 740

    $border = New-Object System.Windows.Controls.Border
    $border.CornerRadius = New-Object System.Windows.CornerRadius(14)
    $border.Background = New-Brush '#fbfaff' 0.98
    $border.BorderThickness = New-Object System.Windows.Thickness(1.5)
    $border.BorderBrush = New-Brush $accent 0.9
    $border.Padding = New-Object System.Windows.Thickness(12)
    $decoLayer = New-Object System.Windows.Controls.Grid
    $decoLayer.IsHitTestVisible = $false
    $stack = New-Object System.Windows.Controls.StackPanel
    $contentGrid = New-Object System.Windows.Controls.Grid
    [void]$contentGrid.Children.Add($decoLayer)
    [void]$contentGrid.Children.Add($stack)
    $border.Child = $contentGrid
    $st.MenuDecoLayer = $decoLayer
    $st.MenuStack = $stack
    $menuPanel = New-Object System.Windows.Controls.Grid
    [void]$menuPanel.Children.Add($border)
    $st.MenuPanel = $menuPanel
    $menuGrid = New-Object System.Windows.Controls.Grid
    [void]$menuGrid.Children.Add($menuPanel)
    $sweepCanvas = New-Object System.Windows.Controls.Canvas
    $sweepCanvas.IsHitTestVisible = $false
    [void]$menuGrid.Children.Add($sweepCanvas)
    $win.Content = $menuGrid
    $st.MenuBorder = $border
    $st.MenuStack = $stack
    $st.MenuSweep = $sweepCanvas

    $gameHeader = New-Object System.Windows.Controls.TextBlock
    $gameHeader.Text = ''
    $gameHeader.FontSize = 10
    $gameHeader.HorizontalAlignment = [System.Windows.HorizontalAlignment]::Right
    $gameHeader.Foreground = New-Brush '#6ff7ff' 1
    $gameHeader.Margin = New-Object System.Windows.Thickness(0, 0, 2, 2)
    [void]$stack.Children.Add($gameHeader)
    $st.MenuGameHeader = $gameHeader

    $title = New-Object System.Windows.Controls.TextBlock
    $title.Text = [string]$st.Cfg.name + ' · 菜单'
    $st.MenuTitle = $title
    $title.FontSize = 15
    $title.FontWeight = [System.Windows.FontWeights]::SemiBold
    $title.Foreground = New-Brush $accent 1
    $title.Margin = New-Object System.Windows.Thickness(2, 0, 0, 8)
    [void]$stack.Children.Add($title)
    $accentLine = New-Object System.Windows.Controls.Border
    $accentLine.Height = 2
    $accentLine.Margin = New-Object System.Windows.Thickness(0, 2, 0, 2)
    $accentLine.Visibility = [System.Windows.Visibility]::Collapsed
    [void]$stack.Children.Add($accentLine)
    $st.MenuAccentLine = $accentLine

    $menuDecor = New-Object System.Windows.Controls.TextBlock
    $menuDecor.Text = '🎮  AI娘电竞  ·  GAME MODE  ·  🐾'
    $menuDecor.FontSize = 10
    $menuDecor.HorizontalAlignment = [System.Windows.HorizontalAlignment]::Center
    $menuDecor.Foreground = New-Brush '#6ff7ff' 1
    $menuDecor.Visibility = [System.Windows.Visibility]::Collapsed
    $menuDecor.Margin = New-Object System.Windows.Thickness(0, 6, 0, 0)
    [void]$stack.Children.Add($menuDecor)
    $st.MenuDecor = $menuDecor

    $lbl1 = New-Object System.Windows.Controls.TextBlock
    $lbl1.Text = 'AI最大大小'
    $lbl1.FontSize = 12
    $lbl1.Foreground = New-Brush '#4b4660' 1
    $lbl1.Margin = New-Object System.Windows.Thickness(0, 6, 0, 2)
    [void]$stack.Children.Add($lbl1)

    $sizeVal = New-Object System.Windows.Controls.TextBlock
    $sizeVal.Text = [string](Size-Level ([double]$st.Prefs.size))
    $sizeVal.FontSize = 11
    $sizeVal.Margin = New-Object System.Windows.Thickness(8, 4, 0, 0)
    $sizeVal.MinWidth = 20
    $sizeRow = New-Object System.Windows.Controls.StackPanel
    $sizeRow.Orientation = [System.Windows.Controls.Orientation]::Horizontal
    $sizeSlider = New-Object System.Windows.Controls.Slider
    $sizeSlider.Minimum = 1
    $sizeSlider.Maximum = 20
    $sizeSlider.TickFrequency = 1
    $sizeSlider.IsSnapToTickEnabled = $true
    $sizeSlider.Width = 220
    $sizeSlider.Value = [double](Size-Level ([double]$st.Prefs.size))
    $sizeSlider.Tag = $st
    $sizeSlider.add_ValueChanged({
      param($sender, $e)
      try {
        $s2 = $sender.Tag
        if ($null -eq $s2) { return }
        $lvl = [int][math]::Round([double]$sender.Value)
        $s2.Prefs.size = Level-Size $lvl
        if ($s2.SizeVal) { $s2.SizeVal.Text = [string]$lvl }
        Apply-PetLayout $s2
        Save-Prefs
      } catch {}
    })
    $sizeMinus = New-StepButton '−'
    $sizeMinus.Tag = $sizeSlider
    $sizeMinus.add_MouseLeftButtonUp({ param($sender, $e) try { $sl = $sender.Tag; if ($sl.Value -gt $sl.Minimum) { $sl.Value = $sl.Value - 1 }; $e.Handled = $true } catch {} })
    $sizePlus = New-StepButton '+'
    $sizePlus.Tag = $sizeSlider
    $sizePlus.add_MouseLeftButtonUp({ param($sender, $e) try { $sl = $sender.Tag; if ($sl.Value -lt $sl.Maximum) { $sl.Value = $sl.Value + 1 }; $e.Handled = $true } catch {} })
    [void]$sizeRow.Children.Add($sizeSlider)
    [void]$sizeRow.Children.Add($sizeVal)
    [void]$sizeRow.Children.Add($sizeMinus)
    [void]$sizeRow.Children.Add($sizePlus)
    [void]$stack.Children.Add($sizeRow)
    $st.SizeVal = $sizeVal


    $lbl2 = New-Object System.Windows.Controls.TextBlock
    $lbl2.Text = '文本框大小'
    $lbl2.FontSize = 12
    $lbl2.Foreground = New-Brush '#4b4660' 1
    $lbl2.Margin = New-Object System.Windows.Thickness(0, 8, 0, 2)
    [void]$stack.Children.Add($lbl2)

    $tsVal = New-Object System.Windows.Controls.TextBlock
    $tsVal.Text = [string](Text-Level ([double]$st.Prefs.textScale))
    $tsVal.FontSize = 11
    $tsVal.Margin = New-Object System.Windows.Thickness(8, 4, 0, 0)
    $tsVal.MinWidth = 20
    $tsRow = New-Object System.Windows.Controls.StackPanel
    $tsRow.Orientation = [System.Windows.Controls.Orientation]::Horizontal
    $tsSlider = New-Object System.Windows.Controls.Slider
    $tsSlider.Minimum = 1
    $tsSlider.Maximum = 20
    $tsSlider.TickFrequency = 1
    $tsSlider.IsSnapToTickEnabled = $true
    $tsSlider.Width = 220
    $tsSlider.Value = [double](Text-Level ([double]$st.Prefs.textScale))
    $tsSlider.Tag = $st
    $tsSlider.add_ValueChanged({
      param($sender, $e)
      try {
        $s2 = $sender.Tag
        if ($null -eq $s2) { return }
        $lvl = [int][math]::Round([double]$sender.Value)
        $s2.Prefs.textScale = Level-Text $lvl
        if ($s2.TsVal) { $s2.TsVal.Text = [string]$lvl }
        Apply-PetLayout $s2
        Save-Prefs
      } catch {}
    })
    $tsMinus = New-StepButton '−'
    $tsMinus.Tag = $tsSlider
    $tsMinus.add_MouseLeftButtonUp({ param($sender, $e) try { $sl = $sender.Tag; if ($sl.Value -gt $sl.Minimum) { $sl.Value = $sl.Value - 1 }; $e.Handled = $true } catch {} })
    $tsPlus = New-StepButton '+'
    $tsPlus.Tag = $tsSlider
    $tsPlus.add_MouseLeftButtonUp({ param($sender, $e) try { $sl = $sender.Tag; if ($sl.Value -lt $sl.Maximum) { $sl.Value = $sl.Value + 1 }; $e.Handled = $true } catch {} })
    [void]$tsRow.Children.Add($tsSlider)
    [void]$tsRow.Children.Add($tsVal)
    [void]$tsRow.Children.Add($tsMinus)
    [void]$tsRow.Children.Add($tsPlus)
    [void]$stack.Children.Add($tsRow)
    $st.TsVal = $tsVal


    $stateRow = New-Object System.Windows.Controls.StackPanel
    $stateRow.Orientation = [System.Windows.Controls.Orientation]::Horizontal
    $stateRow.Margin = New-Object System.Windows.Thickness(0, 12, 0, 0)

    $formText = '状态1'
    if ($st.Prefs.form2) { $formText = '状态2' }
    $btnForm = New-RoundButton $formText $accent '#ffffff' 28 10
    $btnForm.Width = 96
    $btnForm.HorizontalAlignment = [System.Windows.HorizontalAlignment]::Left
    $btnForm.Margin = New-Object System.Windows.Thickness(0, 0, 6, 0)
    $btnForm.Tag = $st
    $btnForm.add_MouseLeftButtonUp({
      param($sender, $e)
      try {
        $s2 = $sender.Tag
        if (-not (Can-Switch $s2)) { $e.Handled = $true; return }
        $s2.Prefs.form2 = (-not $s2.Prefs.form2)
        Set-PetImage $s2 (Pet-ImagePath $s2)
        Apply-PetLayout $s2
        Bounce $s2
        Play-Sound $s2 ([string]$s2.Cfg.sound1)
        Show-Particles $s2 'normal'
        Save-Prefs
        if ($s2.Prefs.form2) { $sender.Child.Text = '状态2' } else { $sender.Child.Text = '状态1' }
        $e.Handled = $true
      } catch {}
    })
    [void]$stateRow.Children.Add($btnForm)

    $esportsText = '电竞：关'
    if ($st.Prefs.esports) { $esportsText = '电竞：开' }
    $btnEsports = New-RoundButton $esportsText '#eef0f7' '#2a2140' 28 10
    $btnEsports.Width = 96
    $btnEsports.HorizontalAlignment = [System.Windows.HorizontalAlignment]::Left
    $btnEsports.Margin = New-Object System.Windows.Thickness(0, 0, 6, 0)
    $btnEsports.Tag = $st
    $btnEsports.add_MouseLeftButtonUp({
      param($sender, $e)
      try {
        $s2 = $sender.Tag
        if (-not (Can-EsportsSwitch $s2)) { $e.Handled = $true; return }
        $s2.Prefs.esports = (-not $s2.Prefs.esports)
        Set-PetImage $s2 (Pet-ImagePath $s2)
        Apply-PetLayout $s2
        Bounce $s2
        Play-Sound $s2 ([string]$s2.Cfg.sound1)
        if ($s2.Prefs.esports) { Show-Particles $s2 'esports-on' } else { Show-Particles $s2 'esports-off' }
        Save-Prefs
        if ($s2.Prefs.esports) { $sender.Child.Text = '电竞：开' } else { $sender.Child.Text = '电竞：关' }
        if ($s2.FormBtn) {
          if ($s2.Prefs.esports) { $s2.FormBtn.Visibility = [System.Windows.Visibility]::Collapsed } else { $s2.FormBtn.Visibility = [System.Windows.Visibility]::Visible }
        }
        Layout-StateRow $s2
        $e.Handled = $true
        # 直接重建菜单：主题/图标一次性按新状态重新生成，
        # 之前是原地改样式，切换两次就会出现"深底浅字"这种混搭 bug
        try {
          if ($s2.MenuWin) { $s2.MenuWin.Close() }
          $s2.MenuWin = $null
          Open-Menu $s2
        } catch {
          Start-MenuSweep $s2 ($s2.Prefs.esports -eq $true)
        }
      } catch {}
    })
    [void]$stateRow.Children.Add($btnEsports)

    $particlesText = '粒子：开'
    if ($st.Prefs.particles -eq $false) { $particlesText = '粒子：关' }
    $btnParticles = New-RoundButton $particlesText '#eef0f7' '#2a2140' 28 10
    $btnParticles.Width = 96
    $btnParticles.HorizontalAlignment = [System.Windows.HorizontalAlignment]::Left
    $btnParticles.Tag = $st
    $btnParticles.add_MouseLeftButtonUp({
      param($sender, $e)
      try {
        $s2 = $sender.Tag
        $s2.Prefs.particles = (-not $s2.Prefs.particles)
        Save-Prefs
        if ($s2.Prefs.particles) { $sender.Child.Text = '粒子：开' } else { $sender.Child.Text = '粒子：关' }
        $e.Handled = $true
      } catch {}
    })
    [void]$stateRow.Children.Add($btnParticles)
    [void]$stack.Children.Add($stateRow)
    $st.StateRow = $stateRow
    $st.FormBtn = $btnForm
    $st.EsportsBtn = $btnEsports
    $st.ParticlesBtn = $btnParticles
    Layout-StateRow $st

    $hwPanel = New-Object System.Windows.Controls.Border
    $hwPanel.CornerRadius = New-Object System.Windows.CornerRadius(8)
    $hwPanel.Background = New-Brush '#0d1530' 0.55
    $hwPanel.BorderThickness = New-Object System.Windows.Thickness(1)
    $hwPanel.BorderBrush = New-Brush '#6ff7ff' 0.55
    $hwPanel.Padding = New-Object System.Windows.Thickness(8, 6, 8, 6)
    $hwPanel.Margin = New-Object System.Windows.Thickness(0, 8, 0, 0)
    $hwPanel.Visibility = [System.Windows.Visibility]::Collapsed
    $hwStack = New-Object System.Windows.Controls.StackPanel
    $hwTitle = New-Object System.Windows.Controls.TextBlock
    $hwTitle.Text = '🖥  HARDWARE MONITOR'
    $hwTitle.FontSize = 10
    $hwTitle.Foreground = New-Brush '#6ff7ff' 1
    $hwTitle.Margin = New-Object System.Windows.Thickness(0, 0, 0, 2)
    [void]$hwStack.Children.Add($hwTitle)
    $cpuText = New-Object System.Windows.Controls.TextBlock
    $cpuText.FontSize = 10
    $cpuText.TextWrapping = [System.Windows.TextWrapping]::Wrap
    $cpuText.Foreground = New-Brush '#dff6ff' 1
    [void]$hwStack.Children.Add($cpuText)
    $gpuText = New-Object System.Windows.Controls.TextBlock
    $gpuText.FontSize = 10
    $gpuText.TextWrapping = [System.Windows.TextWrapping]::Wrap
    $gpuText.Foreground = New-Brush '#dff6ff' 1
    [void]$hwStack.Children.Add($gpuText)
    $hwPanel.Child = $hwStack
    [void]$stack.Children.Add($hwPanel)
    $btnPerf = New-RoundButton '📊  性能监控' '#1b2456' '#e6f7ff' 28 10
    $btnPerf.Tag = $st
    $btnPerf.Visibility = [System.Windows.Visibility]::Collapsed
    $btnPerf.add_MouseLeftButtonUp({ param($sender, $e) try { Open-Performance $sender.Tag; $e.Handled = $true } catch {} })
    [void]$stack.Children.Add($btnPerf)
    $st.PerfBtn = $btnPerf
    $st.HwPanel = $hwPanel
    $st.CpuText = $cpuText
    $st.GpuText = $gpuText
    $st.FormBtn = $btnForm
    if ($st.Prefs.esports) { $btnForm.Visibility = [System.Windows.Visibility]::Collapsed }

    $btnBook = New-RoundButton '记账（余额 / 今日消耗）' '#eef0f7' '#2a2140' 30 10
    $btnBook.Tag = $st
    $btnBook.add_MouseLeftButtonUp({ param($sender, $e) try { Open-Accounting $sender.Tag; $e.Handled = $true } catch {} })
    [void]$stack.Children.Add($btnBook)

    $btnSound = New-RoundButton '音效设置' '#eef0f7' '#2a2140' 30 10
    $btnSound.Tag = $st
    $btnSound.add_MouseLeftButtonUp({ param($sender, $e) try { Open-SoundMenu $sender.Tag; $e.Handled = $true } catch {} })
    [void]$stack.Children.Add($btnSound)

    $btnMutterSet = New-RoundButton '碎碎念设置' '#eef0f7' '#2a2140' 30 10
    $btnMutterSet.Tag = $st
    $btnMutterSet.add_MouseLeftButtonUp({ param($sender, $e) try { Open-MutterMenu $sender.Tag; $e.Handled = $true } catch {} })
    [void]$stack.Children.Add($btnMutterSet)

    $btnBg = New-RoundButton ('切换至「' + [string]$st.Cfg.name + '」专属背景') '#eef0f7' '#2a2140' 30 10
    $btnBg.Tag = @{ st = $st; file = ($PosFile + '.bg') }
    $btnBg.add_MouseLeftButtonUp({
      param($sender, $e)
      try {
        $tag = $sender.Tag
        Set-Content -LiteralPath $tag.file -Value ([string]$tag.st.Cfg.id) -Encoding ASCII
        if ($tag.st.MenuWin) { $tag.st.MenuWin.Close() }
        $tag.st.MenuWin = $null
        $e.Handled = $true
      } catch {}
    })
    [void]$stack.Children.Add($btnBg)

    $btnVoice = New-RoundButton '语音（即将推出）' '#f2f3f7' '#9a96a8' 28 10
    $btnVoice.Opacity = 0.75
    [void]$stack.Children.Add($btnVoice)

    $btnLang = New-RoundButton '语言（即将推出）' '#f2f3f7' '#9a96a8' 28 10
    $btnLang.Opacity = 0.75
    [void]$stack.Children.Add($btnLang)

    $btnMutter = New-RoundButton '表情包（即将推出）' '#f2f3f7' '#9a96a8' 28 10
    $btnMutter.Opacity = 0.75
    [void]$stack.Children.Add($btnMutter)

    $btnClose = New-RoundButton '关闭菜单' '#eef0f7' '#2a2140' 28 10
    $btnClose.Tag = $st
    $btnClose.add_MouseLeftButtonUp({ param($sender, $e) try { $s2 = $sender.Tag; if ($s2.HwTimer) { $s2.HwTimer.Stop(); $s2.HwTimer = $null }; if ($s2.MenuWin) { $s2.MenuWin.Close() }; $s2.MenuWin = $null; $e.Handled = $true } catch {} })
    [void]$stack.Children.Add($btnClose)
    # 四角线稿（从设计稿抠的 PNG）：按角色 id 取，缺图就跳过
    # 装饰层先关掉（用户 2026-12-04 要求退回霓虹版，不带四角装饰/斜纹）
    # try { Add-MenuDeco $st } catch {}

    $st.StateRow = $stateRow
    $st.FormBtn = $btnForm
    $st.EsportsBtn = $btnEsports
    $st.ParticlesBtn = $btnParticles
    Layout-StateRow $st
    $st.MenuButtons = @()
    foreach ($mb in @($btnForm, $btnEsports, $btnParticles, $btnBook, $btnSound, $btnMutterSet, $btnBg, $btnVoice, $btnLang, $btnMutter, $btnClose)) {
      try {
        if ($mb) { [void]$st.MenuButtons.Add(@{ c = $mb; bg = $mb.Background; fg = $mb.Child.Foreground; border = $mb.BorderBrush; thick = $mb.BorderThickness }) }
      } catch {}
    }
    Apply-Menu-Theme $st
    $st.MenuWin = $win
    Position-Menu $st
    $win.Show()
    try { $win.Activate() } catch {}

  } catch {
    try { Add-Content -LiteralPath (Join-Path $env:TEMP 'menu-err.log') -Value ('menu: ' + $_.Exception.Message + ' @ ' + $_.ScriptStackTrace) -Encoding UTF8 } catch {}
  }
}

function Open-Accounting($st) {
  try {
    Update-PetInfo $st
    $data = $st.Data
    $lines = New-Object System.Text.StringBuilder
    [void]$lines.AppendLine([string]$st.Cfg.name)
    [void]$lines.AppendLine('')
    [void]$lines.AppendLine('余额：' + (Format-Money $data.balance $data.currency))
    $cur = [string]$data.todayCurrency
    if ([string]::IsNullOrWhiteSpace($cur)) { $cur = [string]$data.currency }
    [void]$lines.AppendLine('今日消耗：' + (Format-Money $data.today $cur))
    [void]$lines.AppendLine('峰谷：' + (Peak-Text $st))
    if ($data.usageLabel) { [void]$lines.AppendLine('记账口径：' + [string]$data.usageLabel) }
    [void]$lines.AppendLine('')
    [void]$lines.AppendLine('')
    [void]$lines.AppendLine('—— 最近对话消耗 ——')
    try {
      if ($null -eq $st.Prefs.turns) { $st.Prefs.turns = @() }
      $turnsAll = @($st.Prefs.turns)
      if ($turnsAll.Count -eq 0) {
        [void]$lines.AppendLine('（暂无记录）')
      } else {
        $recent = @($turnsAll | Select-Object -Last 12)
        [array]::Reverse($recent)
        foreach ($t in $recent) {
          $tsT = [double]$t.at
          if ($tsT -gt 1000000000000) { $dtT = [DateTimeOffset]::FromUnixTimeMilliseconds([long]$tsT).ToLocalTime() }
          else { $dtT = [DateTimeOffset]::FromUnixTimeSeconds([long]$tsT).ToLocalTime() }
          $curT = [string]$t.currency
          if ([string]::IsNullOrWhiteSpace($curT)) { $curT = [string]$st.Data.currency }
          [void]$lines.AppendLine($dtT.ToString('MM-dd HH:mm') + '   ' + (Format-Money $t.amount $curT))
        }
      }
    } catch {}
    [void]$lines.AppendLine('（详细记账仍在 DSH 内的挂件设置中）')

    $win = New-Object System.Windows.Window
    $win.WindowStyle = [System.Windows.WindowStyle]::None
    $win.AllowsTransparency = $true
    $win.Background = [System.Windows.Media.Brushes]::Transparent
    $win.ShowInTaskbar = $false
    $win.Topmost = $true
    $win.Width = 350
    $win.Height = 430
    $border = New-Object System.Windows.Controls.Border
    $border.CornerRadius = New-Object System.Windows.CornerRadius(14)
    $border.Background = New-Brush '#fbfaff' 0.98
    $border.BorderThickness = New-Object System.Windows.Thickness(1.5)
    $border.BorderBrush = New-Brush ([string]$st.Cfg.accent) 0.9
    $border.Padding = New-Object System.Windows.Thickness(14)
    $tb = New-Object System.Windows.Controls.TextBlock
    $tb.Text = $lines.ToString()
    $tb.FontSize = 12.5
    $tb.Foreground = New-Brush '#2a2140' 1
    $tb.TextWrapping = [System.Windows.TextWrapping]::Wrap
    $stackA = New-Object System.Windows.Controls.StackPanel
    [void]$stackA.Children.Add($tb)
    $btnCloseA = New-RoundButton '关闭' '#eef0f7' '#2a2140' 28 10
    $btnCloseA.Tag = $win
    $btnCloseA.add_MouseLeftButtonUp({ param($sender, $e) try { $sender.Tag.Close(); $e.Handled = $true } catch {} })
    [void]$stackA.Children.Add($btnCloseA)
    $border.Child = $stackA
    $win.Content = $border
    try { if ($st.Prefs.esports) { Style-Esports-Window $st $win $border $stackA } } catch {}
    $win.Left = [double]($st.Win.Left - 340)
    if ($win.Left -lt 0) { $win.Left = [double]($st.Win.Left + $st.Win.Width + 8) }
    $win.Top = [double]$st.Win.Top
    $win.Show()
    try { $win.Activate() } catch {}
  } catch {}
}

function Open-SoundMenu($st) {
  try {
    $win = New-Object System.Windows.Window
    $win.WindowStyle = [System.Windows.WindowStyle]::None
    $win.AllowsTransparency = $true
    $win.Background = [System.Windows.Media.Brushes]::Transparent
    $win.ShowInTaskbar = $false
    $win.Topmost = $true
    $win.Width = 360
    $win.Height = 330
    # 内容随音效文件数量变长，固定高度会把底部「关闭窗口」压出窗口外
    $win.SizeToContent = [System.Windows.SizeToContent]::Height
    $win.MaxHeight = [math]::Max(420, ([double][System.Windows.SystemParameters]::WorkArea.Height - 120))
    $border = New-Object System.Windows.Controls.Border
    $border.CornerRadius = New-Object System.Windows.CornerRadius(14)
    $border.Background = New-Brush '#fbfaff' 0.98
    $border.BorderThickness = New-Object System.Windows.Thickness(1.5)
    $border.BorderBrush = New-Brush ([string]$st.Cfg.accent) 0.9
    $border.Padding = New-Object System.Windows.Thickness(14)
    $decoLayer = New-Object System.Windows.Controls.Grid
    $decoLayer.IsHitTestVisible = $false
    $stack = New-Object System.Windows.Controls.StackPanel
    $contentGrid = New-Object System.Windows.Controls.Grid
    [void]$contentGrid.Children.Add($decoLayer)
    [void]$contentGrid.Children.Add($stack)
    $border.Child = $contentGrid
    $st.MenuDecoLayer = $decoLayer
    $st.MenuStack = $stack
    $win.Content = $border

    $title = New-Object System.Windows.Controls.TextBlock
    $title.Text = '音效设置'
    $title.FontSize = 14
    $title.FontWeight = [System.Windows.FontWeights]::SemiBold
    $title.Foreground = New-Brush ([string]$st.Cfg.accent) 1
    [void]$stack.Children.Add($title)

    $chk = New-Object System.Windows.Controls.Border
    $chk.CornerRadius = New-Object System.Windows.CornerRadius(8)
    $chk.Background = New-Brush '#eef0f7' 1
    $chk.Padding = New-Object System.Windows.Thickness(10, 5, 10, 5)
    $chk.Margin = New-Object System.Windows.Thickness(0, 10, 0, 0)
    $chk.HorizontalAlignment = [System.Windows.HorizontalAlignment]::Left
    $chk.Cursor = [System.Windows.Input.Cursors]::Hand
    $chkText = New-Object System.Windows.Controls.TextBlock
    $chkText.FontSize = 12
    $chkText.Foreground = New-Brush '#2a2140' 1
    if ($st.Prefs.soundOn) { $chkText.Text = '✅ 开启点击音效' } else { $chkText.Text = '⬜ 开启点击音效' }
    $chk.Child = $chkText
    $chk.Tag = $st
    $chk.add_MouseLeftButtonUp({
      param($sender, $e)
      try {
        $s2 = $sender.Tag
        $s2.Prefs.soundOn = (-not $s2.Prefs.soundOn)
        if ($s2.Prefs.soundOn) { $sender.Child.Text = '✅ 开启点击音效' } else { $sender.Child.Text = '⬜ 开启点击音效' }
        Save-Prefs
        $e.Handled = $true
      } catch {}
    })
    [void]$stack.Children.Add($chk)


    $volLabel = New-Object System.Windows.Controls.TextBlock
    $volLabel.Text = '音量 ' + [string]([int]([double]$st.Prefs.volume * 100)) + '%'
    $volLabel.FontSize = 12
    $volLabel.Margin = New-Object System.Windows.Thickness(0, 10, 0, 2)
    [void]$stack.Children.Add($volLabel)

    $volRow = New-Object System.Windows.Controls.StackPanel
    $volRow.Orientation = [System.Windows.Controls.Orientation]::Horizontal

    $vol = New-Object System.Windows.Controls.Slider
    $vol.Minimum = 0
    $vol.Maximum = 100
    $vol.SmallChange = 5
    $vol.LargeChange = 10
    $vol.TickFrequency = 5
    $vol.IsSnapToTickEnabled = $true
    $vol.Width = 150
    $vol.Tag = $st
    $vol.Value = [math]::Max(0, [math]::Min(100, [double]$st.Prefs.volume * 100))
    $vol.add_ValueChanged({
      param($sender, $e)
      try {
        $st2 = $sender.Tag
        if ($null -eq $st2) { return }
        $st2.Prefs.volume = [double]$sender.Value / 100.0
        if ($st2.VolLabel2) { $st2.VolLabel2.Text = '音量 ' + [string]([int]$sender.Value) + '%' }
        if ($st2.VolNum) { $st2.VolNum.Text = [string]([int]$sender.Value) + '%' }
        Save-Prefs
      } catch {}
    })
    $st.VolLabel2 = $volLabel
    $st.VolSlider = $vol
    $windowVol = $vol

    $volVal = New-Object System.Windows.Controls.TextBlock
    $volVal.Text = [string]([int]([double]$st.Prefs.volume * 100)) + '%'
    $volVal.FontSize = 11
    $volVal.MinWidth = 38
    $volVal.Margin = New-Object System.Windows.Thickness(6, 6, 0, 0)
    $st.VolNum = $volVal

    $volMinus = New-StepButton '−'
    $volMinus.Tag = $vol
    $volMinus.add_MouseLeftButtonUp({ param($sender, $e) try { $sl = $sender.Tag; if ($sl.Value -ge 5) { $sl.Value = $sl.Value - 5 }; $e.Handled = $true } catch {} })
    $volPlus = New-StepButton '+'
    $volPlus.Tag = $vol
    $volPlus.add_MouseLeftButtonUp({ param($sender, $e) try { $sl = $sender.Tag; if ($sl.Value -le 95) { $sl.Value = $sl.Value + 5 }; $e.Handled = $true } catch {} })

    [void]$volRow.Children.Add($vol)
    [void]$volRow.Children.Add($volVal)
    [void]$volRow.Children.Add($volMinus)
    [void]$volRow.Children.Add($volPlus)
    [void]$stack.Children.Add($volRow)

    # VolumePresets: 快速档位，点一下立即生效并试听
    $presetRow = New-Object System.Windows.Controls.StackPanel
    $presetRow.Orientation = [System.Windows.Controls.Orientation]::Horizontal
    foreach ($pct in @(25, 50, 75, 100)) {
      $pb = New-RoundButton ([string]$pct + '%') '#eef0f7' '#2a2140' 24 8
      $pb.Width = 58
      $pb.HorizontalAlignment = [System.Windows.HorizontalAlignment]::Left
      $pb.Margin = New-Object System.Windows.Thickness(0, 8, 6, 0)
      $pb.Tag = @{ st = $st; pct = $pct; vol = $vol }
      $pb.add_MouseLeftButtonUp({
        param($sender, $e)
        try {
          $tag = $sender.Tag
          $tag.st.Prefs.volume = [double]$tag.pct / 100.0
          try { Add-Content -LiteralPath ($PosFile + '.snd.log') -Value ((Get-Date -Format 'HH:mm:ss') + ' preset pct=' + $tag.pct + ' vol=' + $tag.st.Prefs.volume) -Encoding UTF8 } catch {}
          $tag.vol.Value = [double]$tag.pct
          if ($tag.st.VolLabel2) { $tag.st.VolLabel2.Text = '音量 ' + [string]$tag.pct + '%' }
          if ($tag.st.VolNum) { $tag.st.VolNum.Text = [string]$tag.pct + '%' }
          Save-Prefs
          Play-Sound $tag.st ([string]$tag.st.Cfg.sound1) ([double]$tag.pct / 100.0)
          $e.Handled = $true
        } catch {}
      })
      [void]$presetRow.Children.Add($pb)
    }
    [void]$stack.Children.Add($presetRow)

    $btnTest = New-RoundButton '试听按压音效' '#eef0f7' '#2a2140' 28 10
    $btnTest.Tag = $st
    $btnTest.Tag = $st
    $btnTest.add_MouseLeftButtonUp({ param($sender, $e) try { $sl = $sender.Tag.VolSlider; Play-Sound $sender.Tag ([string]$sender.Tag.Cfg.sound1) ([double]$sl.Value / 100.0); $e.Handled = $true } catch {} })
    [void]$stack.Children.Add($btnTest)

    $btnClose = New-RoundButton '关闭' '#eef0f7' '#2a2140' 28 10
    $btnClose.Tag = $win
    $btnClose.add_MouseLeftButtonUp({ param($sender, $e) try { $sender.Tag.Close(); $e.Handled = $true } catch {} })
    [void]$stack.Children.Add($btnClose)
    # （装饰层已关闭）

    try { $win.Opacity = 0 } catch {}
    $win.Show()
    $win.UpdateLayout()
    $hS = [double]$win.ActualHeight
    if ($hS -le 0) { $hS = 330 }
    $wS = [double]$win.ActualWidth
    if ($wS -le 0) { $wS = 360 }
    $waS = [System.Windows.SystemParameters]::WorkArea
    $leftS = [double]($st.Win.Left - $wS - 8)
    if ($leftS -lt $waS.Left) { $leftS = [double]($st.Win.Left + $st.Win.Width + 8) }
    if (($leftS + $wS) -gt $waS.Right) { $leftS = [double]($waS.Right - $wS) }
    $topS = [double]($st.Win.Top + $st.Win.Height - $hS)
    if ($topS -lt $waS.Top) { $topS = [double]$waS.Top }
    if (($topS + $hS) -gt $waS.Bottom) { $topS = [double]($waS.Bottom - $hS) }
    $win.Left = $leftS
    $win.Top = $topS
    try { if ($st.Prefs.esports) { Style-Esports-Window $st $win $border $stack } } catch {}
    try { $win.Opacity = 1 } catch {}
    try { $win.Activate() } catch {}
  } catch { Add-Content -LiteralPath (Join-Path $env:TEMP 'menu-err.log') -Value ('sound: ' + $_.Exception.Message + ' @ ' + $_.ScriptStackTrace) -Encoding UTF8 }
}

# 预留：语音
function Invoke-PetVoice($st, [string]$text) {
  # TODO(voice): 接入 TTS 后在这里播放；当前入口保留，不发声。
  return
}

# 预留：碎碎念
function Show-PetMutter($st) {
  # TODO(mutter): 从台词库/LLM 生成一句后写入信息框或独立小气泡。
  return
}

# 告警气泡：性能监控发现温度/内存异常时，让桌宠冒一句（独立版专用，构建时也注入）
function Show-PetAlert($st, [string]$text, [int]$seconds = 10) {
  try {
    if (-not $st -or -not $st.InfoBorder) { return }
    if ($st.TxtName) { $st.TxtName.Visibility = [System.Windows.Visibility]::Visible }
    if ($st.TxtBalance) { $st.TxtBalance.Visibility = [System.Windows.Visibility]::Collapsed }
    if ($st.TxtPeak) { $st.TxtPeak.Visibility = [System.Windows.Visibility]::Collapsed }
    if ($st.TxtToday) { $st.TxtToday.Visibility = [System.Windows.Visibility]::Collapsed }
    if ($st.TxtTurn) { $st.TxtTurn.Visibility = [System.Windows.Visibility]::Collapsed }
    if ($st.TxtMutter) { $st.TxtMutter.Text = $text; $st.TxtMutter.Visibility = [System.Windows.Visibility]::Visible }
    $st.InfoBorder.Visibility = [System.Windows.Visibility]::Visible
    if ($st.InfoTimer) { $st.InfoTimer.Stop() }
    $st.InfoTimer = New-Object System.Windows.Threading.DispatcherTimer
    $st.InfoTimer.Interval = [TimeSpan]::FromSeconds([math]::Max(3, $seconds))
    $st.InfoTimer.add_Tick({ try { $st.InfoBorder.Visibility = [System.Windows.Visibility]::Collapsed; $st.InfoTimer.Stop(); $st.InfoTimer = $null } catch {} }.GetNewClosure())
    $st.InfoTimer.Start()
  } catch {}
}

function Show-Info($st, [int]$seconds = 8, [bool]$mutterOnly = $false) {
  try {
    Update-PetInfo $st
    if ($mutterOnly) {
      $st.TxtName.Visibility = [System.Windows.Visibility]::Collapsed
      $st.TxtBalance.Visibility = [System.Windows.Visibility]::Collapsed
      $st.TxtPeak.Visibility = [System.Windows.Visibility]::Collapsed
      $st.TxtToday.Visibility = [System.Windows.Visibility]::Collapsed
      if ($st.TxtTurn) { $st.TxtTurn.Visibility = [System.Windows.Visibility]::Collapsed }
      if ($st.TxtMutter) { $st.TxtMutter.Visibility = [System.Windows.Visibility]::Visible }
    } else {
      $st.TxtName.Visibility = [System.Windows.Visibility]::Visible
      $st.TxtBalance.Visibility = [System.Windows.Visibility]::Visible
      $st.TxtPeak.Visibility = [System.Windows.Visibility]::Visible
      $st.TxtToday.Visibility = [System.Windows.Visibility]::Visible
      if ($st.TxtTurn) { $st.TxtTurn.Visibility = [System.Windows.Visibility]::Visible }
      if ($st.TxtMutter) { $st.TxtMutter.Visibility = [System.Windows.Visibility]::Collapsed }
    }
    $st.InfoBorder.Visibility = [System.Windows.Visibility]::Visible
    if ($st.InfoTimer) { $st.InfoTimer.Stop() }
    $st.InfoTimer = New-Object System.Windows.Threading.DispatcherTimer
    $st.InfoTimer.Interval = [TimeSpan]::FromSeconds([math]::Max(2, $seconds))
    $st.InfoTimer.add_Tick({ try { $st.InfoBorder.Visibility = [System.Windows.Visibility]::Collapsed; $st.InfoTimer.Stop(); $st.InfoTimer = $null } catch {} }.GetNewClosure())
    $st.InfoTimer.Start()
  } catch {}
}

function Toggle-Info($st) {
  try {
    if ($st.InfoBorder.Visibility -eq [System.Windows.Visibility]::Visible) {
      $st.InfoBorder.Visibility = [System.Windows.Visibility]::Collapsed
      if ($st.InfoTimer) { $st.InfoTimer.Stop(); $st.InfoTimer = $null }
      return
    }
    Show-Info $st 8
  } catch {}
}

function Load-MutterLines() {
  $script:MutterDefault = @()
  $script:MutterByPet = @{}
  try {
    $paths = @()
    $desk = Join-Path $env:USERPROFILE 'Desktop\AI娘会说的话.txt'
    if (Test-Path -LiteralPath $desk) { $paths += $desk }
    try { $paths += (Join-Path $PSScriptRoot 'mutter-lines.txt') } catch {}
    $file = $null
    foreach ($p in $paths) { if ($p -and (Test-Path -LiteralPath $p)) { $file = $p; break } }
    if (-not $file) { return }
    $map = @{ 'DeepSeek' = 'whale'; 'GPT' = 'gptniang'; 'Gemini' = 'neko'; 'Claude' = 'xiaoke'; 'Grok' = 'grok'; '千问' = 'qwen'; 'Kimi' = 'kimi'; 'MIMO' = 'mimo'; 'GLM' = 'glm' }
    $current = 'default'
    foreach ($raw in (Get-Content -LiteralPath $file -Encoding UTF8)) {
      $line = ([string]$raw).Trim()
      if ([string]::IsNullOrWhiteSpace($line)) { continue }
      if ($line -match '^=+$') { continue }
      if ($line -match '默认') { $current = 'default'; continue }
      if ($line -match '^([^\d：:]{1,14})[：:]\s*$') {
        $label = $matches[1].Trim()
        if ($map.ContainsKey($label)) { $current = $map[$label] } else { $current = '__skip__' }
        continue
      }
      $line = $line -replace '^\d+[.、]\s*', ''
      if ([string]::IsNullOrWhiteSpace($line)) { continue }
      if ($current -eq 'default') {
        $script:MutterDefault += $line
      } elseif ($current -ne '__skip__') {
        if (-not $script:MutterByPet.ContainsKey($current)) { $script:MutterByPet[$current] = @() }
        $script:MutterByPet[$current] += $line
      }
    }
  } catch {}
}

function Test-InsideElement($src, $target) {
  try {
    $cur = $src
    while ($null -ne $cur) {
      if ($cur -eq $target) { return $true }
      try { $cur = $cur.Parent } catch { break }
    }
  } catch {}
  return $false
}

function Mutter-Pet($st) {
  try {
    if (-not $st.Prefs.mutterOn) { return }
    if ($null -eq $script:MutterDefault) { Load-MutterLines }
    $offDef = @($st.Prefs.mutterOffDefault)
    $offOwn = @($st.Prefs.mutterOffOwn)
    $pool = @()
    foreach ($ln in @($script:MutterDefault)) { if ($offDef -notcontains $ln) { $pool += $ln } }
    $ownLines = $script:MutterByPet[([string]$st.Cfg.id)]
    foreach ($ln in @($ownLines)) { if ($offOwn -notcontains $ln) { $pool += $ln } }
    if ($pool.Count -eq 0) { return }
    $line = [string]$pool[(Get-Random -Minimum 0 -Maximum $pool.Count)]
    if ($pool.Count -gt 1 -and $line -eq [string]$st.LastMutter) {
      $line = [string]$pool[(Get-Random -Minimum 0 -Maximum $pool.Count)]
    }
    $st.LastMutter = $line
    if ($st.TxtMutter) {
      $fontMap = @{ 'neko' = 'KaiTi'; 'kimi' = 'SimSun'; 'glm' = 'Microsoft YaHei'; 'qwen' = 'YouYuan'; 'grok' = 'DengXian'; 'whale' = 'FangSong'; 'xiaoke' = 'STKaiti'; 'gptniang' = 'Microsoft JhengHei'; 'mimo' = 'SimHei' }
      $fontName = [string]$st.Prefs.mutterFont
      if ([string]::IsNullOrWhiteSpace($fontName)) { $fontName = $fontMap[[string]$st.Cfg.id] }
      if ([string]::IsNullOrWhiteSpace($fontName)) { $fontName = 'Microsoft YaHei' }
      try { $st.TxtMutter.Foreground = New-Brush ([string]$st.Cfg.accent) 1 } catch {}
      try { $st.TxtMutter.FontFamily = New-Object System.Windows.Media.FontFamily($fontName) } catch {}
      $ts = [double]$st.Prefs.textScale
      $fs = 22 * $ts
      if ($fs -lt 18) { $fs = 18 }
      if ($fs -gt 42) { $fs = 42 }
      $st.TxtMutter.FontSize = $fs
      $st.TxtMutter.TextWrapping = [System.Windows.TextWrapping]::Wrap
      $st.TxtMutter.Text = $line
      $st.TxtMutter.Visibility = [System.Windows.Visibility]::Visible
    }
    Show-Info $st 10 $true
    Reset-MutterTimer $st
  } catch {}
}

function Reset-MutterTimer($st) {
  try {
    if ($st.MutterTimer) { $st.MutterTimer.Stop(); $st.MutterTimer = $null }
    if ($st.Prefs.mutterOn -eq $false) { return }
    $sec = [double]$st.Prefs.mutterWait
    if ($sec -lt 10) { $sec = 60 }
    if ($sec -gt 600) { $sec = 600 }
    $t = New-Object System.Windows.Threading.DispatcherTimer
    $t.Interval = [TimeSpan]::FromSeconds($sec)
    $t.Tag = $st
    $t.add_Tick({
      param($sender, $e)
      try {
        $st2 = $sender.Tag
        Mutter-Pet $st2
      } catch {}
    })
    $t.Start()
    $st.MutterTimer = $t
  } catch {}
}

# 性能提醒的台词模板（{t}=温度、{v}=百分比；真正发出去时替换成实时值）
$script:AlertTemplates = @(
  '主人，CPU 有点烫啦（{t}°C），要不要先歇一会儿？',
  '主人，显卡有点热啦（{t}°C），注意散热哦！',
  '内存快用满啦（{v}%），要不要关掉点东西？'
)
function Open-MutterMenu($st) {
  try {
    Load-MutterLines
    $win = New-Object System.Windows.Window
    $win.WindowStyle = [System.Windows.WindowStyle]::None
    $win.AllowsTransparency = $true
    $win.Background = [System.Windows.Media.Brushes]::Transparent
    $win.ShowInTaskbar = $false
    $win.Topmost = $true
    $win.Width = 380
    $win.Height = 600
    $border = New-Object System.Windows.Controls.Border
    $border.CornerRadius = New-Object System.Windows.CornerRadius(14)
    $border.Background = New-Brush '#fbfaff' 0.98
    $border.BorderThickness = New-Object System.Windows.Thickness(1.5)
    $border.BorderBrush = New-Brush ([string]$st.Cfg.accent) 0.9
    $border.Padding = New-Object System.Windows.Thickness(14)
    $decoLayer = New-Object System.Windows.Controls.Grid
    $decoLayer.IsHitTestVisible = $false
    $stack = New-Object System.Windows.Controls.StackPanel
    $contentGrid = New-Object System.Windows.Controls.Grid
    [void]$contentGrid.Children.Add($decoLayer)
    [void]$contentGrid.Children.Add($stack)
    $border.Child = $contentGrid
    $st.MenuDecoLayer = $decoLayer
    $st.MenuStack = $stack
    $win.Content = $border

    $title = New-Object System.Windows.Controls.TextBlock
    $title.Text = '碎碎念设置 · ' + [string]$st.Cfg.name
    $title.FontSize = 14
    $title.FontWeight = [System.Windows.FontWeights]::SemiBold
    $title.Foreground = New-Brush ([string]$st.Cfg.accent) 1
    [void]$stack.Children.Add($title)

    $toggle = New-Object System.Windows.Controls.Border
    $toggle.CornerRadius = New-Object System.Windows.CornerRadius(8)
    $toggle.Background = New-Brush '#eef0f7' 1
    $toggle.Padding = New-Object System.Windows.Thickness(10, 5, 10, 5)
    $toggle.Margin = New-Object System.Windows.Thickness(0, 10, 0, 0)
    $toggle.HorizontalAlignment = [System.Windows.HorizontalAlignment]::Left
    $toggle.Cursor = [System.Windows.Input.Cursors]::Hand
    $toggle.Tag = $st
    $toggleText = New-Object System.Windows.Controls.TextBlock
    $toggleText.FontSize = 12
    $toggleText.Foreground = New-Brush '#2a2140' 1
    if ($st.Prefs.mutterOn -eq $false) { $toggleText.Text = '⬜ 碎碎念：关闭' } else { $toggleText.Text = '✅ 碎碎念：开启' }
    $toggle.Child = $toggleText
    $toggle.add_MouseLeftButtonUp({
      param($sender, $e)
      try {
        $s2 = $sender.Tag
        $s2.Prefs.mutterOn = (-not $s2.Prefs.mutterOn)
        if ($s2.Prefs.mutterOn) { $sender.Child.Text = '✅ 碎碎念：开启' } else { $sender.Child.Text = '⬜ 碎碎念：关闭' }
        Save-Prefs
        Reset-MutterTimer $s2
        $e.Handled = $true
      } catch {}
    })
    [void]$stack.Children.Add($toggle)

    $waitLbl = New-Object System.Windows.Controls.TextBlock
    $waitLbl.Text = '等待时间 ' + [string]([int][double]$st.Prefs.mutterWait) + ' 秒'
    $waitLbl.FontSize = 12
    $waitLbl.Foreground = New-Brush '#4b4660' 1
    $waitLbl.Margin = New-Object System.Windows.Thickness(0, 10, 0, 2)
    [void]$stack.Children.Add($waitLbl)
    $waitRow = New-Object System.Windows.Controls.StackPanel
    $waitRow.Orientation = [System.Windows.Controls.Orientation]::Horizontal
    $wait = New-Object System.Windows.Controls.Slider
    $wait.Minimum = 10
    $wait.Maximum = 600
    $wait.TickFrequency = 5
    $wait.IsSnapToTickEnabled = $true
    $wait.Width = 190
    $wait.Value = [double]$st.Prefs.mutterWait
    $wait.Tag = $st
    $wait.add_ValueChanged({
      param($sender, $e)
      try {
        $s2 = $sender.Tag
        if ($null -eq $s2) { return }
        $s2.Prefs.mutterWait = [double]$sender.Value
        if ($s2.MutterWaitLbl) { $s2.MutterWaitLbl.Text = '等待时间 ' + [string]([int]$sender.Value) + ' 秒' }
        Save-Prefs
        Reset-MutterTimer $s2
      } catch {}
    })
    $st.MutterWaitLbl = $waitLbl
    $waitVal = New-Object System.Windows.Controls.TextBlock
    $waitVal.Text = [string]([int][double]$st.Prefs.mutterWait) + 's'
    $waitVal.FontSize = 11
    $waitVal.MinWidth = 36
    $waitVal.Margin = New-Object System.Windows.Thickness(6, 6, 0, 0)
    $minus = New-StepButton '−'
    $minus.Tag = $wait
    $minus.add_MouseLeftButtonUp({ param($sender, $e) try { $sl = $sender.Tag; if ($sl.Value -ge 15) { $sl.Value = $sl.Value - 5 }; $e.Handled = $true } catch {} })
    $plus = New-StepButton '+'
    $plus.Tag = $wait
    $plus.add_MouseLeftButtonUp({ param($sender, $e) try { $sl = $sender.Tag; if ($sl.Value -le 595) { $sl.Value = $sl.Value + 5 }; $e.Handled = $true } catch {} })
    [void]$waitRow.Children.Add($wait)
    [void]$waitRow.Children.Add($waitVal)
    [void]$waitRow.Children.Add($minus)
    [void]$waitRow.Children.Add($plus)
    [void]$stack.Children.Add($waitRow)

    $fontRow = New-Object System.Windows.Controls.StackPanel
    $fontRow.Orientation = [System.Windows.Controls.Orientation]::Horizontal
    $fontLbl = New-Object System.Windows.Controls.TextBlock
    $fontLbl.Text = '字体'
    $fontLbl.FontSize = 12
    $fontLbl.Foreground = New-Brush '#4b4660' 1
    $fontLbl.Margin = New-Object System.Windows.Thickness(0, 10, 8, 0)
    [void]$fontRow.Children.Add($fontLbl)

    $fontChoices = @(
      @{ label = '自动（按 AI娘）'; family = '' },
      @{ label = '微软雅黑'; family = 'Microsoft YaHei' },
      @{ label = '宋体'; family = 'SimSun' },
      @{ label = '楷体'; family = 'KaiTi' },
      @{ label = '仿宋'; family = 'FangSong' },
      @{ label = '黑体'; family = 'SimHei' },
      @{ label = '幼圆'; family = 'YouYuan' },
      @{ label = '等线'; family = 'DengXian' },
      @{ label = '微软正黑'; family = 'Microsoft JhengHei' },
      @{ label = '华文楷体'; family = 'STKaiti' }
    )
    $fontCombo = New-Object System.Windows.Controls.ComboBox
    $fontCombo.Width = 150
    $fontCombo.FontSize = 12
    $fontCombo.Margin = New-Object System.Windows.Thickness(0, 4, 0, 0)
    foreach ($fc in $fontChoices) { [void]$fontCombo.Items.Add([string]$fc.label) }
    $selectedIdx = 0
    for ($fi = 0; $fi -lt $fontChoices.Count; $fi++) {
      if ([string]$fontChoices[$fi].family -eq [string]$st.Prefs.mutterFont) { $selectedIdx = $fi; break }
    }
    $fontCombo.Tag = @{ st = $st; choices = $fontChoices }
    $fontCombo.add_SelectionChanged({
      param($sender, $e)
      try {
        $tag = $sender.Tag
        if ($null -eq $tag) { return }
        $idx2 = [int]$sender.SelectedIndex
        if ($idx2 -lt 0 -or $idx2 -ge $tag.choices.Count) { return }
        $tag.st.Prefs.mutterFont = [string]$tag.choices[$idx2].family
        Save-Prefs
      } catch {}
    })
    $fontCombo.SelectedIndex = $selectedIdx
    [void]$fontRow.Children.Add($fontCombo)
    [void]$stack.Children.Add($fontRow)

    $hint = New-Object System.Windows.Controls.TextBlock
    $hint.Text = '点击下面的句子可勾选 / 取消（只影响这只 AI娘）'
    $hint.FontSize = 11
    $hint.Foreground = New-Brush '#8a84a0' 1
    $hint.Margin = New-Object System.Windows.Thickness(0, 10, 0, 4)
    [void]$stack.Children.Add($hint)

    $scroll = New-Object System.Windows.Controls.ScrollViewer
    $scroll.Height = 250
    $scroll.VerticalScrollBarVisibility = [System.Windows.Controls.ScrollBarVisibility]::Auto
    $list = New-Object System.Windows.Controls.StackPanel
    $scroll.Content = $list
    [void]$stack.Children.Add($scroll)

    $mkHeader = {
      param([string]$text)
      $h = New-Object System.Windows.Controls.TextBlock
      $h.Text = $text
      $h.FontSize = 12
      $h.FontWeight = [System.Windows.FontWeights]::SemiBold
      $h.Foreground = New-Brush ([string]$st.Cfg.accent) 1
      $h.Margin = New-Object System.Windows.Thickness(0, 8, 0, 4)
      return $h
    }
    $mkRow = {
      param([string]$line, [string]$scope, [object]$offArr)
      $b = New-Object System.Windows.Controls.Border
      $b.CornerRadius = New-Object System.Windows.CornerRadius(8)
      $b.Background = New-Brush '#f2f3f8' 1
      $b.Padding = New-Object System.Windows.Thickness(8, 5, 8, 5)
      $b.Margin = New-Object System.Windows.Thickness(0, 3, 0, 0)
      $b.Cursor = [System.Windows.Input.Cursors]::Hand
      $tb = New-Object System.Windows.Controls.TextBlock
      $tb.TextWrapping = [System.Windows.TextWrapping]::Wrap
      $tb.FontSize = 11
      $tb.Foreground = New-Brush '#2a2140' 1
      $enabled = -not (@($offArr) -contains $line)
      if ($enabled) { $tb.Text = '✅ ' + $line } else { $tb.Text = '⬜ ' + $line }
      $b.Child = $tb
      $b.Tag = @{ st = $st; scope = $scope; line = $line }
      $b.add_MouseLeftButtonUp({
        param($sender, $e)
        try {
          $tag = $sender.Tag
          $key = 'mutterOffDefault'
          if ($tag.scope -eq 'own') { $key = 'mutterOffOwn' }
          $arr = @($tag.st.Prefs[$key])
          if ($arr -contains $tag.line) {
            $arr = @($arr | Where-Object { $_ -ne $tag.line })
          } else {
            $arr += $tag.line
          }
          $tag.st.Prefs[$key] = $arr
          Save-Prefs
          if ($arr -contains $tag.line) { $sender.Child.Text = '⬜ ' + $tag.line } else { $sender.Child.Text = '✅ ' + $tag.line }
          $e.Handled = $true
        } catch {}
      })
      return $b
    }

    [void]$list.Children.Add((& $mkHeader '性能提醒'))
    $alertBox = New-Object System.Windows.Controls.Border
    $alertBox.CornerRadius = New-Object System.Windows.CornerRadius(8)
    $alertBox.Background = New-Brush '#eef7ee' 1
    $alertBox.Padding = New-Object System.Windows.Thickness(8, 5, 8, 5)
    $alertBox.Margin = New-Object System.Windows.Thickness(0, 3, 0, 0)
    $alertBox.Cursor = [System.Windows.Input.Cursors]::Hand
    $alertTb = New-Object System.Windows.Controls.TextBlock
    $alertTb.FontSize = 11
    $alertTb.Foreground = New-Brush '#2a2140' 1
    if ($st.Prefs.alertOn -eq $false) { $alertTb.Text = '⬜ 温度提醒：关闭' } else { $alertTb.Text = '✅ 温度提醒：开启' }
    $alertBox.Child = $alertTb
    $alertBox.Tag = @{ st = $st; tb = $alertTb }
    $alertBox.add_MouseLeftButtonUp({
      param($sender, $e)
      try {
        $tagA = $sender.Tag
        $tagA.st.Prefs.alertOn = (-not $tagA.st.Prefs.alertOn)
        if ($tagA.st.Prefs.alertOn) { $tagA.tb.Text = '✅ 温度提醒：开启' } else { $tagA.tb.Text = '⬜ 温度提醒：关闭' }
        Save-Prefs
        $e.Handled = $true
      } catch {}
    })
    [void]$list.Children.Add($alertBox)
    foreach ($tpl in @($script:AlertTemplates)) {
      $pv = New-Object System.Windows.Controls.TextBlock
      $disp = ([string]$tpl).Replace('{t}', '…').Replace('{v}', '…')
      $pv.Text = '· ' + $disp
      $pv.FontSize = 10.5
      $pv.Foreground = New-Brush '#8a84a0' 1
      $pv.TextWrapping = [System.Windows.TextWrapping]::Wrap
      $pv.Margin = New-Object System.Windows.Thickness(6, 2, 0, 0)
      [void]$list.Children.Add($pv)
    }

    [void]$list.Children.Add((& $mkHeader '默认台词'))
    $offDef = @($st.Prefs.mutterOffDefault)
    foreach ($ln in @($script:MutterDefault)) { [void]$list.Children.Add((& $mkRow ([string]$ln) 'default' $offDef)) }



    $ownLines = @($script:MutterByPet[([string]$st.Cfg.id)])
    [void]$list.Children.Add((& $mkHeader ([string]$st.Cfg.name + ' 专属台词')))
    $offOwn = @($st.Prefs.mutterOffOwn)
    foreach ($ln in $ownLines) { [void]$list.Children.Add((& $mkRow ([string]$ln) 'own' $offOwn)) }

    $btnClose = New-RoundButton '关闭' '#eef0f7' '#2a2140' 28 10
    $btnClose.Tag = $win
    $btnClose.add_MouseLeftButtonUp({ param($sender, $e) try { $sender.Tag.Close(); $e.Handled = $true } catch {} })
    [void]$stack.Children.Add($btnClose)
    # （装饰层已关闭）

    $wa = [System.Windows.SystemParameters]::WorkArea
    $left = [double]($st.Win.Left - 390)
    if ($left -lt $wa.Left) { $left = [double]($st.Win.Left + $st.Win.Width + 8) }
    if (($left + $win.Width) -gt $wa.Right) { $left = [double]($wa.Right - $win.Width) }
    $top = [double]($st.Win.Top + $st.Win.Height - $win.Height)
    if ($top -lt $wa.Top) { $top = [double]$wa.Top }
    if (($top + $win.Height) -gt $wa.Bottom) { $top = [double]($wa.Bottom - $win.Height) }
    $win.Left = $left
    $win.Top = $top
    try { if ($st.Prefs.esports) { Style-Esports-Window $st $win $border $stack } } catch {}
    $win.Show()
    try { $win.Activate() } catch {}
  } catch {}
}

function Can-EsportsSwitch($st) {
  try {
    $now = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
    $last = [double]$st.LastEsportsSwitchMs
    if (($now - $last) -lt 5000) { return $false }
    $st.LastEsportsSwitchMs = $now
    return $true
  } catch { return $true }
}

function Set-MenuTextColor($element, [string]$color) {
  try {
    if ($element -is [System.Windows.Controls.TextBlock]) {
      $element.Foreground = New-Brush $color 1
      return
    }
    if ($element -is [System.Windows.Controls.Panel]) {
      foreach ($ch in $element.Children) { Set-MenuTextColor $ch $color }
      return
    }
    if ($element -is [System.Windows.Controls.Border]) {
      if ($element.Child) { Set-MenuTextColor $element.Child $color }
      return
    }
  } catch {}
}

# 切角霓虹面板（照着设计稿的形状：四角切掉、渐变底、亮边、外发光）
function New-NeonPanelPath([double]$w, [double]$h, [double]$cut, [string]$accent) {
  try {
    $fig = New-Object System.Windows.Media.PathFigure
    $fig.StartPoint = New-Object System.Windows.Point($cut, 0)
    $pts = @(
      @(($w - $cut), 0), @($w, $cut), @($w, ($h - $cut)), @(($w - $cut), $h),
      @($cut, $h), @(0, ($h - $cut)), @(0, $cut)
    )
    foreach ($p in $pts) {
      $fig.Segments.Add((New-Object System.Windows.Media.LineSegment((New-Object System.Windows.Point($p[0], $p[1])), $true)))
    }
    $fig.IsClosed = $true
    $geo = New-Object System.Windows.Media.PathGeometry
    $geo.Figures.Add($fig)
    $path = New-Object System.Windows.Shapes.Path
    $path.Data = $geo
    $lg = New-Object System.Windows.Media.LinearGradientBrush
    $lg.StartPoint = New-Object System.Windows.Point(0, 0)
    $lg.EndPoint = New-Object System.Windows.Point(1, 1)
    foreach ($spec in @(@('#05091c', 0.0), @('#101a45', 0.55), @('#231046', 1.0))) {
      $sg = New-Object System.Windows.Media.GradientStop
      $sg.Color = [System.Windows.Media.ColorConverter]::ConvertFromString([string]$spec[0])
      $sg.Offset = [double]$spec[1]
      $lg.GradientStops.Add($sg)
    }
    $path.Fill = $lg
    $path.Stroke = New-Brush $accent 0.95
    $path.StrokeThickness = 2
    try {
      $glow = New-Object System.Windows.Media.Effects.DropShadowEffect
      $glow.Color = [System.Windows.Media.ColorConverter]::ConvertFromString([string]$accent)
      $glow.BlurRadius = 22
      $glow.ShadowDepth = 0
      $glow.Opacity = 0.9
      $path.Effect = $glow
    } catch {}
    return $path
  } catch { return $null }
}

# 给每一行菜单加左侧图标（设计稿里每行都有个图标）
function Get-MenuRowIcon([string]$text) {
  if ($text -match '性能监控') { return '🖥' }
  if ($text -match '记账') { return '📒' }
  if ($text -match '音效') { return '🔊' }
  if ($text -match '碎碎念') { return '💬' }
  if ($text -match '语言') { return '🌐' }
  if ($text -match '语音') { return '🎤' }
  if ($text -match '表情') { return '☺' }
  if ($text -match '状态') { return '🔁' }
  if ($text -match '最小化') { return '🗕' }
  if ($text -match '关闭菜单') { return '⏻' }
  if ($text -match '背景') { return '🖼' }
  return ''
}

# 菜单四角装饰：从设计稿里抠出来的线稿 PNG（menu-deco/<id>-tl|tr|bl|br.png）
function Add-MenuDeco($st) {
  try {
    if (-not $st -or -not $st.MenuDecoLayer) { return }
    $st.MenuDecoLayer.Children.Clear()
    $id = [string]$st.Cfg.id
    $root = $PSScriptRoot
    $spots = @(
      @('tl', 'Left', 'Top', 0, 0),
      @('tr', 'Right', 'Top', 0, 0),
      @('bl', 'Left', 'Bottom', 0, 0),
      @('br', 'Right', 'Bottom', 0, 0)
    )
    foreach ($sp in $spots) {
      $corner = [string]$sp[0]
      $file = Join-Path (Join-Path $root 'menu-deco') ($id + '-' + $corner + '.png')
      if (-not (Test-Path -LiteralPath $file)) { continue }
      $bmp = New-Object System.Windows.Media.Imaging.BitmapImage
      $bmp.BeginInit()
      $bmp.CacheOption = [System.Windows.Media.Imaging.BitmapCacheOption]::OnLoad
      $bmp.UriSource = (New-Object System.Uri($file))
      $bmp.EndInit()
      $img = New-Object System.Windows.Controls.Image
      $img.Source = $bmp
      $img.Opacity = 0.92
      $img.Stretch = [System.Windows.Media.Stretch]::Uniform
      $wmax = 150.0
      if ($corner -eq 'bl' -or $corner -eq 'br') { $wmax = 190.0 }
      $ratio = [double]$bmp.PixelHeight / [double][math]::Max(1, $bmp.PixelWidth)
      $img.Width = $wmax
      $img.Height = [math]::Round($wmax * $ratio, 0)
      $img.HorizontalAlignment = [System.Windows.HorizontalAlignment]::$($sp[1])
      $img.VerticalAlignment = [System.Windows.VerticalAlignment]::$($sp[2])
      $img.Margin = New-Object System.Windows.Thickness([double]$sp[3], [double]$sp[4], [double]$sp[3], [double]$sp[4])
      [void]$st.MenuDecoLayer.Children.Add($img)
    }
    # 斜纹底纹（设计稿那种细斜线）：用 DrawingBrush 平铺，很轻不会拖慢
    try {
      $g = New-Object System.Windows.Media.DrawingGroup
      $pen = New-Object System.Windows.Media.Pen
      $pen.Brush = New-Brush '#6ff7ff' 0.10
      $pen.Thickness = 1
      $dg = New-Object System.Windows.Media.GeometryDrawing
      $dg.Brush = $null
      $dg.Pen = $pen
      $dg.Geometry = [System.Windows.Media.Geometry]::Parse('M 0,8 L 8,0')
      $g.Children.Add($dg)
      $db = New-Object System.Windows.Media.DrawingBrush
      $db.Drawing = $g
      $db.TileMode = [System.Windows.Media.TileMode]::Tile
      $db.Viewport = New-Object System.Windows.Rect(0, 0, 8, 8)
      $db.ViewportUnits = [System.Windows.Media.BrushMappingMode]::Absolute
      $db.Opacity = 0.35
      $hatch = New-Object System.Windows.Controls.Border
      $hatch.Background = $db
      $hatch.CornerRadius = New-Object System.Windows.CornerRadius(18)
      $hatch.IsHitTestVisible = $false
      [void]$st.MenuDecoLayer.Children.Insert(0, $hatch)
    } catch {}
  } catch {}
}

function Style-Menu-Neon($st) {
  try {
    if (-not $st -or -not $st.MenuStack) { return }
    $accent = [string]$st.Cfg.accent
    # 面板换成切角霓虹
    try {
      $w = [double]$st.MenuWin.Width
      $h = [double]$st.MenuWin.Height
      $path = New-NeonPanelPath $w $h 16 $accent
      if ($path -and $st.MenuPanel) {
        $st.MenuPanel.Children.Clear()
        [void]$st.MenuPanel.Children.Add($path)
        [void]$st.MenuPanel.Children.Add($st.MenuBorder)
      }
    } catch {}
    # 每行加图标 + 微发光
    foreach ($ch in $st.MenuStack.Children) {
      $targets = @()
      if ($ch -is [System.Windows.Controls.Border]) { $targets += $ch }
      elseif ($ch -is [System.Windows.Controls.Panel]) {
        foreach ($c2 in $ch.Children) { if ($c2 -is [System.Windows.Controls.Border]) { $targets += $c2 } }
      }
      foreach ($b in $targets) {
        if ($b -eq $st.MenuBorder) { continue }
        try {
          $tb = $b.Child
          if ($tb -is [System.Windows.Controls.TextBlock]) {
            $t = [string]$tb.Text
            if ($t -and $t -notmatch '^[←-⯿U0001F000-U0001FAFF]') {
              $ic = Get-MenuRowIcon $t
              if ($ic) { $tb.Text = $ic + '  ' + $t }
            }
          }
        } catch {}
        try {
          $g = New-Object System.Windows.Media.Effects.DropShadowEffect
          $g.Color = [System.Windows.Media.ColorConverter]::ConvertFromString('#6ff7ff')
          $g.BlurRadius = 10
          $g.ShadowDepth = 0
          $g.Opacity = 0.35
          $b.Effect = $g
        } catch {}
      }
    }
  } catch {}
}

# 把小窗口（音效/碎碎念/记账）刷成电竞风：深色渐变面板 + 主色霓虹描边 + 外发光 + 白字
function Style-Esports-Window($st, $win, $border, $stack) {
  try {
    if (-not $border) { return }
    $accent = '#6ff7ff'
    try { if ($st -and $st.Cfg.accent) { $accent = [string]$st.Cfg.accent } } catch {}
    $border.CornerRadius = New-Object System.Windows.CornerRadius(18)
    $border.Background = New-Menu-EsportsBrush
    $border.BorderBrush = New-Brush $accent 0.95
    $border.BorderThickness = New-Object System.Windows.Thickness(2)
    try {
      $glow = New-Object System.Windows.Media.Effects.DropShadowEffect
      $glow.Color = [System.Windows.Media.ColorConverter]::ConvertFromString('#6ff7ff')
      $glow.BlurRadius = 18
      $glow.ShadowDepth = 0
      $glow.Opacity = 0.75
      $border.Effect = $glow
    } catch {}
    # 所有文字转浅色
    try { Set-MenuTextColor $border '#e6f7ff' } catch {}
    # 所有按钮 / 行：深色底 + 霓虹边 + 白字
    if ($stack) {
      foreach ($ch in $stack.Children) {
        $targets = @()
        if ($ch -is [System.Windows.Controls.Border]) { $targets += $ch }
        elseif ($ch -is [System.Windows.Controls.Panel]) {
          foreach ($c2 in $ch.Children) { if ($c2 -is [System.Windows.Controls.Border]) { $targets += $c2 } }
        }
        foreach ($b in $targets) {
          try {
            $b.Background = New-Brush '#1b2456' 0.92
            $b.BorderBrush = New-Brush '#6ff7ff' 0.85
            $b.BorderThickness = New-Object System.Windows.Thickness(1.2)
            if ($b.Child -is [System.Windows.Controls.TextBlock]) { $b.Child.Foreground = New-Brush '#e6f7ff' 1 }
          } catch {}
        }
      }
    }
  } catch {}
}

function New-Menu-EsportsBrush() {
  try {
    $lg = New-Object System.Windows.Media.LinearGradientBrush
    $lg.StartPoint = New-Object System.Windows.Point(0, 0)
    $lg.EndPoint = New-Object System.Windows.Point(1, 1)
    foreach ($spec in @(@('#070b22', 0.0), @('#141c4a', 0.55), @('#2a1450', 1.0))) {
      $sg = New-Object System.Windows.Media.GradientStop
      $sg.Color = [System.Windows.Media.ColorConverter]::ConvertFromString([string]$spec[0])
      $sg.Offset = [double]$spec[1]
      $lg.GradientStops.Add($sg)
    }
    $lg.Opacity = 0.98
    return $lg
  } catch { return (New-Brush '#111527' 0.98) }
}

function Style-Menu-Buttons($st) {
  try {
    if (-not $st.MenuStack) { return }
    $es = ($st.Prefs.esports -eq $true)
    foreach ($ch in $st.MenuStack.Children) {
      $targets = @()
      if ($ch -is [System.Windows.Controls.Border]) { $targets += $ch }
      elseif ($ch -is [System.Windows.Controls.Panel]) {
        foreach ($c2 in $ch.Children) { if ($c2 -is [System.Windows.Controls.Border]) { $targets += $c2 } }
      }
      foreach ($b in $targets) {
        if ($b -eq $st.MenuBorder) { continue }
        if ($es) {
          $b.Background = New-Brush '#1b2456' 0.92
          $b.BorderBrush = New-Brush '#6ff7ff' 0.85
          $b.BorderThickness = New-Object System.Windows.Thickness(1.2)
          if ($b.Child -is [System.Windows.Controls.TextBlock]) { $b.Child.Foreground = New-Brush '#e6f7ff' 1 }
        } else {
          $b.Background = New-Brush '#eef0f7' 1
          $b.BorderBrush = $null
          $b.BorderThickness = New-Object System.Windows.Thickness(0)
          if ($b.Child -is [System.Windows.Controls.TextBlock]) { $b.Child.Foreground = New-Brush '#2a2140' 1 }
        }
      }
    }
  } catch {}
}

function Apply-Menu-Theme($st) {
  try {
    if (-not $st.MenuBorder) { return }
    $es = ($st.Prefs.esports -eq $true)
    $accent = [string]$st.Cfg.accent
    if ($es) {
      $st.MenuBorder.Background = New-Menu-EsportsBrush
      $st.MenuBorder.BorderBrush = New-Brush '#6ff7ff' 0.95
      $st.MenuBorder.BorderThickness = New-Object System.Windows.Thickness(2)
      try {
        $glow = New-Object System.Windows.Media.Effects.DropShadowEffect
        $glow.Color = [System.Windows.Media.ColorConverter]::ConvertFromString('#6ff7ff')
        $glow.BlurRadius = 20
        $glow.ShadowDepth = 0
        $glow.Opacity = 0.85
        $st.MenuBorder.Effect = $glow
      } catch {}
      if ($st.MenuTitle) { $st.MenuTitle.Text = [string]$st.Cfg.name + ' · ⚡ 电竞菜单' }
      if ($st.MenuGameHeader) { $st.MenuGameHeader.Text = '🐾  GAME ON ▶▶' }
      if ($st.MenuAccentLine) { $st.MenuAccentLine.Visibility = [System.Windows.Visibility]::Visible; $st.MenuAccentLine.Background = New-Brush '#6ff7ff' 0.7 }
      if ($st.MenuDecor) { $st.MenuDecor.Visibility = [System.Windows.Visibility]::Visible }
      if ($st.HwPanel) { $st.HwPanel.Visibility = [System.Windows.Visibility]::Collapsed }
      if ($st.PerfBtn) { $st.PerfBtn.Visibility = [System.Windows.Visibility]::Visible }
      # 面板直接用 Border 画（渐变底 + 霓虹边 + 外发光），角做成圆角 18
      $st.MenuBorder.Background = New-Menu-EsportsBrush
      $st.MenuBorder.BorderBrush = New-Brush $accent 0.95
      $st.MenuBorder.BorderThickness = New-Object System.Windows.Thickness(2)
      $st.MenuBorder.CornerRadius = New-Object System.Windows.CornerRadius(18)
      Set-MenuTextColor $st.MenuBorder '#e6f7ff'
      if ($st.MenuTitle) { $st.MenuTitle.Foreground = New-Brush $accent 1 }
      Style-Menu-Neon $st
      if ($st.MenuGameHeader) { $st.MenuGameHeader.Foreground = New-Brush '#6ff7ff' 1 }
      Style-Menu-Buttons $st
      if ($st.MenuButtons) {
        foreach ($mb in $st.MenuButtons) {
          try {
            $mb.c.Background = New-Brush '#1b2456' 0.92
            $mb.c.BorderBrush = New-Brush '#6ff7ff' 0.85
            $mb.c.BorderThickness = New-Object System.Windows.Thickness(1.2)
            if ($mb.c.Child) { $mb.c.Child.Foreground = New-Brush '#e6f7ff' 1 }
          } catch {}
        }
      }
    } else {
      if ($st.MenuPanel) {
        $st.MenuPanel.Children.Clear()
        [void]$st.MenuPanel.Children.Add($st.MenuBorder)
      }
      $st.MenuBorder.Background = New-Brush '#fbfaff' 0.98
      $st.MenuBorder.BorderBrush = New-Brush $accent 0.9
      $st.MenuBorder.BorderThickness = New-Object System.Windows.Thickness(1.5)
      $st.MenuBorder.Effect = $null
      if ($st.MenuTitle) { $st.MenuTitle.Text = [string]$st.Cfg.name + ' · 菜单' }
      if ($st.MenuGameHeader) { $st.MenuGameHeader.Text = '' }
      if ($st.MenuAccentLine) { $st.MenuAccentLine.Visibility = [System.Windows.Visibility]::Collapsed }
      if ($st.MenuDecor) { $st.MenuDecor.Visibility = [System.Windows.Visibility]::Collapsed }
      if ($st.HwPanel) { $st.HwPanel.Visibility = [System.Windows.Visibility]::Collapsed }
      if ($st.PerfBtn) { $st.PerfBtn.Visibility = [System.Windows.Visibility]::Collapsed }
      if ($st.HwTimer) { $st.HwTimer.Stop(); $st.HwTimer = $null }
      Set-MenuTextColor $st.MenuBorder '#2a2140'
      if ($st.MenuTitle) { $st.MenuTitle.Foreground = New-Brush $accent 1 }
      Style-Menu-Buttons $st
      if ($st.MenuButtons) {
        foreach ($mb in $st.MenuButtons) {
          try {
            $mb.c.Background = $mb.bg
            $mb.c.BorderBrush = $mb.border
            $mb.c.BorderThickness = $mb.thick
            if ($mb.c.Child) { $mb.c.Child.Foreground = $mb.fg }
          } catch {}
        }
      }
    }
  } catch {}
}

function Start-MenuSweep($st, [bool]$toEsports) {
  try {
    Apply-Menu-Theme $st
    if (-not $st.MenuSweep -or -not $st.MenuWin) { return }
    $canvas = $st.MenuSweep
    $canvas.Children.Clear()
    $w = [double]$st.MenuWin.Width - 24
    $h = [double]$st.MenuWin.Height
    $line = New-Object System.Windows.Shapes.Rectangle
    $line.Width = $w
    $line.Height = 3
    try {
      $lg = New-Object System.Windows.Media.LinearGradientBrush
      $lg.StartPoint = New-Object System.Windows.Point(0, 0)
      $lg.EndPoint = New-Object System.Windows.Point(1, 0)
      $lg.GradientStops.Add((New-Object System.Windows.Media.GradientStop([System.Windows.Media.ColorConverter]::ConvertFromString('#00ffffff'), 0)))
      $lg.GradientStops.Add((New-Object System.Windows.Media.GradientStop([System.Windows.Media.ColorConverter]::ConvertFromString('#6ff7ff'), 0.35)))
      $lg.GradientStops.Add((New-Object System.Windows.Media.GradientStop([System.Windows.Media.ColorConverter]::ConvertFromString('#ff5ea8'), 0.65)))
      $lg.GradientStops.Add((New-Object System.Windows.Media.GradientStop([System.Windows.Media.ColorConverter]::ConvertFromString('#00ffffff'), 1)))
      $line.Fill = $lg
      $line.Height = 4
      $sglow = New-Object System.Windows.Media.Effects.DropShadowEffect
      $sglow.Color = [System.Windows.Media.ColorConverter]::ConvertFromString('#6ff7ff')
      $sglow.BlurRadius = 16
      $sglow.ShadowDepth = 0
      $sglow.Opacity = 0.95
      $line.Effect = $sglow
    } catch { $line.Fill = New-Brush '#6ff7ff' 0.95 }
    [System.Windows.Controls.Canvas]::SetLeft($line, 0)
    [System.Windows.Controls.Canvas]::SetTop($line, $h)
    $tt = New-Object System.Windows.Media.TranslateTransform(0, 0)
    $line.RenderTransform = $tt
    [void]$canvas.Children.Add($line)
    $ease = New-Object System.Windows.Media.Animation.QuadraticEase
    $ease.EasingMode = [System.Windows.Media.Animation.EasingMode]::EaseInOut
    $anim = New-Object System.Windows.Media.Animation.DoubleAnimation($h, 0, [System.Windows.Duration]::new([TimeSpan]::FromSeconds(3)))
    $anim.EasingFunction = $ease
    $tt.BeginAnimation([System.Windows.Media.TranslateTransform]::YProperty, $anim)
    $timer = New-Object System.Windows.Threading.DispatcherTimer
    $timer.Interval = [TimeSpan]::FromSeconds(3)
    $timer.Tag = $canvas
    $timer.add_Tick({
      param($sender, $e)
      try { $sender.Stop(); $sender.Tag.Children.Clear() } catch {}
    })
    $timer.Start()
  } catch {}
}

function Pet-ImagePath($st) {
  try {
    if ($st.Prefs.esports -eq $true -and -not [string]::IsNullOrWhiteSpace([string]$st.Cfg.img3)) {
      if (Test-Path -LiteralPath ([string]$st.Cfg.img3)) { return [string]$st.Cfg.img3 }
    }
    if ($st.Prefs.form2 -eq $true) { return [string]$st.Cfg.img2 }
    return [string]$st.Cfg.img1
  } catch { return '' }
}

function Can-Switch($st) {
  try {
    $now = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
    $last = [double]$st.LastSwitchMs
    if (($now - $last) -lt 1000) { return $false }
    $st.LastSwitchMs = $now
    return $true
  } catch { return $true }
}

function Show-Particles($st, [string]$mode = 'normal') {
  try {
    if (-not $st.Fx) { return }
    if ($st.Prefs.particles -eq $false) { return }
    $canvas = $st.Fx
    $canvas.Children.Clear()
    if ($st.FxTimer) { $st.FxTimer.Stop(); $st.FxTimer = $null }
    $accent = [string]$st.Cfg.accent
    $rand = New-Object System.Random
    $isEsports = ($mode -like 'esports*')
    $isOff = ($mode -eq 'esports-off')
    $palette = @($accent)
    if ($isEsports -and -not $isOff) {
      $palette = @($accent, '#ffd166', '#4cc9f0', '#ff5ea8', '#a0ffcf', '#c084fc', '#ffffff')
    } elseif ($isOff) {
      $palette = @('#9ad7ff', '#c9b8ff', '#ffffff', $accent)
    } else {
      $palette = @($accent, $accent, $accent, '#ffffff')
    }
    try {
      $glow = New-Object System.Windows.Media.Effects.DropShadowEffect
      $glow.BlurRadius = 18
      $glow.ShadowDepth = 0
      $glow.Opacity = $(if ($isEsports) { 1.0 } else { 0.85 })
      try { $glow.Color = [System.Windows.Media.ColorConverter]::ConvertFromString($accent) } catch {}
      $canvas.Effect = $glow
    } catch {}
    $cx = [double]$st.Win.Width - ([double]$st.Size / 2)
    $cy = [double]$st.Win.Height - ([double]$st.Size / 2)
    $count = $(if ($isEsports) { 64 } else { 42 })
    $durMs = 2600
    for ($i = 0; $i -lt $count; $i++) {
      $el = New-Object System.Windows.Shapes.Ellipse
      $sz = 3 + $rand.NextDouble() * $(if ($isEsports) { 7 } else { 5 })
      $el.Width = $sz
      $el.Height = $sz
      $hex = [string]$palette[$rand.Next(0, $palette.Count)]
      $el.Fill = New-Brush $hex (0.55 + $rand.NextDouble() * 0.4)
      $tt = New-Object System.Windows.Media.TranslateTransform(0, 0)
      $stt = New-Object System.Windows.Media.ScaleTransform(0.35, 0.35)
      $tg = New-Object System.Windows.Media.TransformGroup
      [void]$tg.Children.Add($stt)
      [void]$tg.Children.Add($tt)
      $el.RenderTransform = $tg
      $el.RenderTransformOrigin = New-Object System.Windows.Point(0.5, 0.5)
      $px = $cx + ($rand.NextDouble() - 0.5) * $st.Size * 0.38
      $py = $cy + ($rand.NextDouble() - 0.5) * $st.Size * 0.38
      [System.Windows.Controls.Canvas]::SetLeft($el, [double]$px)
      [System.Windows.Controls.Canvas]::SetTop($el, [double]$py)
      [void]$canvas.Children.Add($el)
      $ang = $rand.NextDouble() * [math]::PI * 2
      $spd = $(if ($isEsports) { 70 + $rand.NextDouble() * 170 } else { 50 + $rand.NextDouble() * 120 })
      $dx = [math]::Cos($ang) * $spd
      $dy = $(if ($isOff) { 40 + $rand.NextDouble() * 90 } else { [math]::Sin($ang) * $spd - $(if ($isEsports) { 60 } else { 20 }) })
      $begin = $rand.NextDouble() * 250
      $ease = New-Object System.Windows.Media.Animation.QuadraticEase
      $ease.EasingMode = [System.Windows.Media.Animation.EasingMode]::EaseOut
      $ax = New-Object System.Windows.Media.Animation.DoubleAnimation(0, $dx, [System.Windows.Duration]::new([TimeSpan]::FromMilliseconds($durMs)))
      $ax.BeginTime = [TimeSpan]::FromMilliseconds($begin)
      $ax.EasingFunction = $ease
      $tt.BeginAnimation([System.Windows.Media.TranslateTransform]::XProperty, $ax)
      $ay = New-Object System.Windows.Media.Animation.DoubleAnimation(0, $dy, [System.Windows.Duration]::new([TimeSpan]::FromMilliseconds($durMs)))
      $ay.BeginTime = [TimeSpan]::FromMilliseconds($begin)
      $ay.EasingFunction = $ease
      $tt.BeginAnimation([System.Windows.Media.TranslateTransform]::YProperty, $ay)
      $ao = New-Object System.Windows.Media.Animation.DoubleAnimation(1.0, 0.0, [System.Windows.Duration]::new([TimeSpan]::FromMilliseconds($durMs)))
      $ao.BeginTime = [TimeSpan]::FromMilliseconds($begin)
      $el.BeginAnimation([System.Windows.UIElement]::OpacityProperty, $ao)
      $as = New-Object System.Windows.Media.Animation.DoubleAnimation(0.35, 1.15, [System.Windows.Duration]::new([TimeSpan]::FromMilliseconds(900)))
      $as.BeginTime = [TimeSpan]::FromMilliseconds($begin)
      $stt.BeginAnimation([System.Windows.Media.ScaleTransform]::ScaleXProperty, $as)
      $as2 = New-Object System.Windows.Media.Animation.DoubleAnimation(0.35, 1.15, [System.Windows.Duration]::new([TimeSpan]::FromMilliseconds(900)))
      $as2.BeginTime = [TimeSpan]::FromMilliseconds($begin)
      $stt.BeginAnimation([System.Windows.Media.ScaleTransform]::ScaleYProperty, $as2)
    }
    $ringCount = $(if ($isEsports) { 3 } else { 1 })
    for ($r = 0; $r -lt $ringCount; $r++) {
      $ring = New-Object System.Windows.Shapes.Ellipse
      $rw = $st.Size * 0.25
      $ring.Width = $rw
      $ring.Height = $rw
      $ring.Stroke = New-Brush $accent 0.85
      $ring.StrokeThickness = 2
      $ring.Fill = $null
      [System.Windows.Controls.Canvas]::SetLeft($ring, [double]($cx - $rw / 2))
      [System.Windows.Controls.Canvas]::SetTop($ring, [double]($cy - $rw / 2))
      $ring.RenderTransformOrigin = New-Object System.Windows.Point(0.5, 0.5)
      $rs = New-Object System.Windows.Media.ScaleTransform(0.2, 0.2)
      $ring.RenderTransform = $rs
      [void]$canvas.Children.Add($ring)
      $from = $(if ($isOff) { 2.3 } else { 0.2 })
      $to = $(if ($isOff) { 0.15 } else { 2.6 })
      $ra = New-Object System.Windows.Media.Animation.DoubleAnimation($from, $to, [System.Windows.Duration]::new([TimeSpan]::FromMilliseconds(1100)))
      $ra.BeginTime = [TimeSpan]::FromMilliseconds($r * 120)
      $rs.BeginAnimation([System.Windows.Media.ScaleTransform]::ScaleXProperty, $ra)
      $ra2 = New-Object System.Windows.Media.Animation.DoubleAnimation($from, $to, [System.Windows.Duration]::new([TimeSpan]::FromMilliseconds(1100)))
      $ra2.BeginTime = [TimeSpan]::FromMilliseconds($r * 120)
      $rs.BeginAnimation([System.Windows.Media.ScaleTransform]::ScaleYProperty, $ra2)
      $ro = New-Object System.Windows.Media.Animation.DoubleAnimation(0.9, 0.0, [System.Windows.Duration]::new([TimeSpan]::FromMilliseconds(1100)))
      $ro.BeginTime = [TimeSpan]::FromMilliseconds($r * 120)
      $ring.BeginAnimation([System.Windows.UIElement]::OpacityProperty, $ro)
    }
    for ($k = 0; $k -lt 8; $k++) {
      $star = New-Object System.Windows.Shapes.Polygon
      $pts = New-Object System.Windows.Media.PointCollection
      $pts.Add((New-Object System.Windows.Point(0, -6)))
      $pts.Add((New-Object System.Windows.Point(1.8, -1.8)))
      $pts.Add((New-Object System.Windows.Point(6, 0)))
      $pts.Add((New-Object System.Windows.Point(1.8, 1.8)))
      $pts.Add((New-Object System.Windows.Point(0, 6)))
      $pts.Add((New-Object System.Windows.Point(-1.8, 1.8)))
      $pts.Add((New-Object System.Windows.Point(-6, 0)))
      $pts.Add((New-Object System.Windows.Point(-1.8, -1.8)))
      $star.Points = $pts
      $star.Fill = New-Brush ([string]$palette[$rand.Next(0, $palette.Count)]) 0.95
      $sx = $cx + ($rand.NextDouble() - 0.5) * $st.Size * 0.55
      $sy = $cy + ($rand.NextDouble() - 0.5) * $st.Size * 0.55
      [System.Windows.Controls.Canvas]::SetLeft($star, [double]$sx)
      [System.Windows.Controls.Canvas]::SetTop($star, [double]$sy)
      $star.RenderTransformOrigin = New-Object System.Windows.Point(0.5, 0.5)
      $rot = New-Object System.Windows.Media.RotateTransform(0)
      $star.RenderTransform = $rot
      [void]$canvas.Children.Add($star)
      $toDeg = $(if ($isOff) { -260 } else { 320 })
      $rr = New-Object System.Windows.Media.Animation.DoubleAnimation(0, $toDeg, [System.Windows.Duration]::new([TimeSpan]::FromMilliseconds(2600)))
      $rot.BeginAnimation([System.Windows.Media.RotateTransform]::AngleProperty, $rr)
      $so = New-Object System.Windows.Media.Animation.DoubleAnimation(1.0, 0.0, [System.Windows.Duration]::new([TimeSpan]::FromMilliseconds(2200)))
      $so.BeginTime = [TimeSpan]::FromMilliseconds(300)
      $star.BeginAnimation([System.Windows.UIElement]::OpacityProperty, $so)
    }
    $timer = New-Object System.Windows.Threading.DispatcherTimer
    $timer.Interval = [TimeSpan]::FromMilliseconds(3200)
    $timer.Tag = @{ canvas = $canvas; st = $st }
    $timer.add_Tick({
      param($sender, $e)
      try {
        $sender.Stop()
        $tag = $sender.Tag
        $tag.canvas.Children.Clear()
        try { $tag.canvas.Effect = $null } catch {}
        if ($tag.st) { $tag.st.FxTimer = $null }
      } catch {}
    })
    $timer.Start()
    $st.FxTimer = $timer
  } catch {}
}

try {
  Add-Type @"
using System;
using System.Runtime.InteropServices;
public class HubDpi2 { [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value); }
"@ -ErrorAction SilentlyContinue
  [void][HubDpi2]::SetProcessDpiAwarenessContext([IntPtr](-4))
} catch {}
try {
  Add-Type @"
using System;
using System.Runtime.InteropServices;
public class HubDpi { [DllImport("user32.dll")] public static extern bool SetProcessDPIAware(); }
"@ -ErrorAction SilentlyContinue
  [void][HubDpi]::SetProcessDPIAware()
} catch {}

try {
  Add-Type @"
using System;
using System.Runtime.InteropServices;
public class HubRtss {
  [DllImport("kernel32.dll", SetLastError=true, CharSet=CharSet.Unicode)] static extern IntPtr OpenFileMapping(uint access, bool inherit, string name);
  [DllImport("kernel32.dll", SetLastError=true)] static extern IntPtr MapViewOfFile(IntPtr h, uint access, uint offHigh, uint offLow, UIntPtr bytes);
  [DllImport("kernel32.dll")] static extern bool UnmapViewOfFile(IntPtr p);
  [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
  public static int GetFps(int targetPid) {
    IntPtr h = OpenFileMapping(0x0004, false, "RTSSSharedMemoryV2");
    if (h == IntPtr.Zero) return 0;
    IntPtr p = MapViewOfFile(h, 0x0004, 0, 0, UIntPtr.Zero);
    if (p == IntPtr.Zero) { CloseHandle(h); return 0; }
    try {
      int entrySize = Marshal.ReadInt32(p, 8);
      int arrOffset = Marshal.ReadInt32(p, 12);
      int arrSize = Marshal.ReadInt32(p, 16);
      if (entrySize <= 0 || arrOffset <= 0 || arrSize <= 0 || arrSize > 512) return 0;
      for (int i = 0; i < arrSize; i++) {
        int off = arrOffset + i * entrySize;
        int pid = Marshal.ReadInt32(p, off);
        int t0 = Marshal.ReadInt32(p, off + 268);
        int t1 = Marshal.ReadInt32(p, off + 272);
        int frames = Marshal.ReadInt32(p, off + 276);
        int frameTime = Marshal.ReadInt32(p, off + 280);
        if (pid == 0) continue;
        int fps = 0;
        if (frameTime > 0) { fps = (int)Math.Round(frameTime > 1000 ? 1000000.0 / frameTime : 1000.0 / frameTime); }
        else if (t0 > 0 && t1 > t0 && frames > 0) { fps = (int)Math.Round(1000.0 * frames / (t1 - t0)); }
        if (fps > 0 && fps < 1000) return fps;
      }
    } catch {} finally { UnmapViewOfFile(p); CloseHandle(h); }
    return 0;
  }
}
"@ -ErrorAction SilentlyContinue
} catch {}

try {
  Add-Type @"
using System;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
public class HubRtssOsd {
  [DllImport("kernel32.dll", SetLastError=true, CharSet=CharSet.Unicode)] static extern IntPtr OpenFileMapping(uint access, bool inherit, string name);
  [DllImport("kernel32.dll", SetLastError=true)] static extern IntPtr MapViewOfFile(IntPtr h, uint access, uint offHigh, uint offLow, UIntPtr bytes);
  [DllImport("kernel32.dll")] static extern bool UnmapViewOfFile(IntPtr p);
  [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
  public static int GetFps() {
    IntPtr h = OpenFileMapping(0x0004, false, "RTSSSharedMemoryV2");
    if (h == IntPtr.Zero) return 0;
    IntPtr p = MapViewOfFile(h, 0x0004, 0, 0, UIntPtr.Zero);
    if (p == IntPtr.Zero) { CloseHandle(h); return 0; }
    try {
      int entrySize = Marshal.ReadInt32(p, 20);
      int arrOffset = Marshal.ReadInt32(p, 24);
      int arrSize = Marshal.ReadInt32(p, 28);
      if (entrySize <= 0 || arrOffset <= 0 || arrSize <= 0 || arrSize > 64) return 0;
      for (int i = 0; i < arrSize; i++) {
        int off = arrOffset + i * entrySize;
        string txt = Marshal.PtrToStringAnsi((IntPtr)(p.ToInt64() + off));
        if (string.IsNullOrEmpty(txt)) continue;
        Match m = Regex.Match(txt, @"(\d{1,3})\s*(?:FPS|fps)");
        if (!m.Success) m = Regex.Match(txt, @"\b(\d{1,3})\b");
        if (m.Success) { int v; if (int.TryParse(m.Groups[1].Value, out v) && v > 0 && v < 500) return v; }
      }
    } catch {} finally { UnmapViewOfFile(p); CloseHandle(h); }
    return 0;
  }
}
"@ -ErrorAction SilentlyContinue
} catch {}

function New-Pet($cfg) {
  $id = [string]$cfg.id
  $prefs = Get-Prefs $id

  $win = New-Object System.Windows.Window
  $win.WindowStyle = [System.Windows.WindowStyle]::None
  $win.AllowsTransparency = $true
  $win.Background = [System.Windows.Media.Brushes]::Transparent
  $win.Topmost = $true
  $win.ShowInTaskbar = $false
  $win.ShowActivated = $false
  $win.ResizeMode = [System.Windows.ResizeMode]::NoResize
  $win.Title = 'AI娘-' + [string]$cfg.name

  $grid = New-Object System.Windows.Controls.Grid
  $grid.Background = [System.Windows.Media.Brushes]::Transparent

  $img = New-Object System.Windows.Controls.Image
  $img.HorizontalAlignment = [System.Windows.HorizontalAlignment]::Right
  $img.VerticalAlignment = [System.Windows.VerticalAlignment]::Bottom
  $img.Stretch = [System.Windows.Media.Stretch]::Uniform
  $img.RenderTransformOrigin = New-Object System.Windows.Point(0.5, 1.0)
  $scale = New-Object System.Windows.Media.ScaleTransform(1.0, 1.0)
  $img.RenderTransform = $scale
  [void]$grid.Children.Add($img)

  $info = New-Object System.Windows.Controls.Border
  $info.CornerRadius = New-Object System.Windows.CornerRadius(14)
  $info.Background = New-Brush '#fffdf7' 0.97
  $info.BorderThickness = New-Object System.Windows.Thickness(2)
  $info.BorderBrush = New-Brush ([string]$cfg.accent) 1
  $info.Padding = New-Object System.Windows.Thickness(10, 7, 10, 7)
  $info.HorizontalAlignment = [System.Windows.HorizontalAlignment]::Right
  $info.VerticalAlignment = [System.Windows.VerticalAlignment]::Top
  $info.Margin = New-Object System.Windows.Thickness(0, 6, 6, 0)
  $infoStack = New-Object System.Windows.Controls.StackPanel
  $info.Child = $infoStack

  $txtName = New-Object System.Windows.Controls.TextBlock
  $txtName.Text = [string]$cfg.name
  $txtName.FontWeight = [System.Windows.FontWeights]::SemiBold
  $txtName.Foreground = New-Brush ([string]$cfg.accent) 1
  [void]$infoStack.Children.Add($txtName)
  $txtBalance = New-Object System.Windows.Controls.TextBlock
  $txtBalance.Foreground = New-Brush '#2a2140' 1
  [void]$infoStack.Children.Add($txtBalance)
  $txtPeak = New-Object System.Windows.Controls.TextBlock
  $txtPeak.Foreground = New-Brush '#6b6580' 1
  [void]$infoStack.Children.Add($txtPeak)
  $txtToday = New-Object System.Windows.Controls.TextBlock
  $txtToday.Foreground = New-Brush '#6b6580' 1
  [void]$infoStack.Children.Add($txtToday)
  $txtTurn = New-Object System.Windows.Controls.TextBlock
  $txtTurn.Foreground = New-Brush '#2a2140' 1
  [void]$infoStack.Children.Add($txtTurn)
  $txtMutter = New-Object System.Windows.Controls.TextBlock
  $txtMutter.Foreground = New-Brush '#8e75f0' 1
  $txtMutter.FontStyle = [System.Windows.FontStyles]::Italic
  $txtMutter.Visibility = [System.Windows.Visibility]::Collapsed
  [void]$infoStack.Children.Add($txtMutter)
  $info.Visibility = [System.Windows.Visibility]::Collapsed
  [void]$grid.Children.Add($info)

  $win.Content = $grid

  $st = @{
    Win = $win; Img = $img; Scale = $scale; InfoBorder = $info
    TxtName = $txtName; TxtBalance = $txtBalance; TxtPeak = $txtPeak; TxtToday = $txtToday; TxtTurn = $txtTurn; TxtMutter = $txtMutter
    Cfg = $cfg; Prefs = $prefs; Size = [double]$prefs.size; MenuWin = $null
    Drag = $null; Moved = $false; Data = @{}; InfoTimer = $null; LastEventAt = 0; JustShowedInfo = $false; LastTurn = $null; LastMutter = $null; MutterTimer = $null; MutterWaitLbl = $null
    SizeVal = $null; TsVal = $null; VolLabel2 = $null; Fx = $null; FxTimer = $null; LastSwitchMs = 0
  }
  $win.Tag = $st

  Set-PetImage $st (Pet-ImagePath $st)
  Apply-PetLayout $st

  $left = $null
  $top = $null
  if ($script:Pos.ContainsKey($id)) {
    try { $left = [double]$script:Pos[$id][0]; $top = [double]$script:Pos[$id][1] } catch {}
  }
  if ($null -eq $left) {
    $wa = [System.Windows.SystemParameters]::WorkArea
    $left = [double]($wa.Left + ($wa.Width - $win.Width) / 2)
    $top = [double]($wa.Top + ($wa.Height - $win.Height) / 2 + ($script:Pets.Count * 30))
  }
  try {
    $wa0 = [System.Windows.SystemParameters]::WorkArea
    if ($left -lt $wa0.Left) { $left = $wa0.Left }
    if ($top -lt $wa0.Top) { $top = $wa0.Top }
    if ($left -gt ($wa0.Right - $win.Width)) { $left = $wa0.Right - $win.Width }
    if ($top -gt ($wa0.Bottom - $win.Height)) { $top = $wa0.Bottom - $win.Height }
  } catch {}
  $win.Left = $left
  $win.Top = $top

  $win.Add_MouseLeftButtonDown({
    param($sender, $e)
    try {
      $s2 = $sender.Tag
      if ($s2.InfoBorder -and (Test-InsideElement $e.OriginalSource $s2.InfoBorder)) { return }
      $p = $sender.PointToScreen($e.GetPosition($sender))
      if ($s2.InfoBorder.Visibility -ne [System.Windows.Visibility]::Visible) {
        $s2.JustShowedInfo = $true
        Show-Info $s2 8
      } else {
        $s2.JustShowedInfo = $false
      }
      $s2.Drag = @{ sx = $p.X; sy = $p.Y; wx = $sender.Left; wy = $sender.Top }
      $s2.Moved = $false
      [void]$sender.CaptureMouse()
      $e.Handled = $true
    } catch {}
  })
  $win.Add_MouseMove({
    param($sender, $e)
    try {
      $s2 = $sender.Tag
      if (-not $s2.Drag) { return }
      $p = $sender.PointToScreen($e.GetPosition($sender))
      $dx = ($p.X - $s2.Drag.sx)
      $dy = ($p.Y - $s2.Drag.sy)
      try {
        $src = [System.Windows.PresentationSource]::FromVisual($sender)
        $m = $src.CompositionTarget.TransformFromDevice
        $dip = $m.Transform((New-Object System.Windows.Point($dx, $dy)))
        $dx = $dip.X
        $dy = $dip.Y
      } catch {}
      if ([math]::Abs($dx) + [math]::Abs($dy) -gt 5) { $s2.Moved = $true }
      if ($s2.Moved) {
        $wa = [System.Windows.SystemParameters]::WorkArea
        $nl = $s2.Drag.wx + $dx
        $nt = $s2.Drag.wy + $dy
        if ($nl -lt $wa.Left) { $nl = $wa.Left }
        if ($nt -lt $wa.Top) { $nt = $wa.Top }
        if ($nl -gt ($wa.Right - $sender.Width)) { $nl = $wa.Right - $sender.Width }
        if ($nt -gt ($wa.Bottom - $sender.Height)) { $nt = $wa.Bottom - $sender.Height }
        $sender.Left = $nl
        $sender.Top = $nt
        if ($s2.MenuWin) { Position-Menu $s2 }
      }
    } catch {}
  })
  $win.Add_MouseLeftButtonUp({
    param($sender, $e)
    try {
      $s2 = $sender.Tag
      [void]$sender.ReleaseMouseCapture()
      if (-not $s2.Drag) { return }
      $moved = $s2.Moved
      $s2.Drag = $null
      if ($moved) {
        $script:Pos[[string]$s2.Cfg.id] = @([double]$sender.Left, [double]$sender.Top)
        Save-Positions
        return
      }
      Bounce $s2
      Play-Sound $s2 ([string]$s2.Cfg.sound1)
      Invoke-PetVoice $s2 ''
      if (-not $s2.JustShowedInfo) { Toggle-Info $s2 }
      $e.Handled = $true
    } catch {}
  })
  $info.Tag = $st
  $info.add_MouseLeftButtonUp({
    param($sender, $e)
    try {
      $s2 = $sender.Tag
      Mutter-Pet $s2
      Reset-MutterTimer $s2
      $e.Handled = $true
    } catch {}
  })
  $win.Add_MouseRightButtonUp({
    param($sender, $e)
    try { Open-Menu $sender.Tag; $e.Handled = $true } catch {}
  })

  $gear = New-Object System.Windows.Controls.Border
  $gear.CornerRadius = New-Object System.Windows.CornerRadius(10)
  $gear.Background = New-Brush ([string]$cfg.accent) 0.92
  $gear.Padding = New-Object System.Windows.Thickness(9, 3, 9, 3)
  $gear.HorizontalAlignment = [System.Windows.HorizontalAlignment]::Left
  $gear.VerticalAlignment = [System.Windows.VerticalAlignment]::Bottom
  $gear.Margin = New-Object System.Windows.Thickness(6, 0, 0, 8)
  $gear.Cursor = [System.Windows.Input.Cursors]::Hand
  $gearText = New-Object System.Windows.Controls.TextBlock
  $gearText.Text = '☰ 菜单'
  $gearText.FontSize = 11
  $gearText.Foreground = [System.Windows.Media.Brushes]::White
  $gear.Child = $gearText
  $gear.Tag = $st
  $gear.add_MouseLeftButtonDown({ param($sender, $e) try { Open-Menu $sender.Tag; $e.Handled = $true } catch {} })
  [void]$grid.Children.Add($gear)
  $fx = New-Object System.Windows.Controls.Canvas
  $fx.IsHitTestVisible = $false
  [void]$grid.Children.Add($fx)
  $st.Fx = $fx

  $script:Pets[$id] = $st
  $win.Add_Closed({ param($sender, $e) try { $script:Pets.Remove([string]$sender.Tag.Cfg.id) | Out-Null } catch {} })
  $win.Show()
  Update-PetInfo $st
  Reset-MutterTimer $st
  return $st
}

function Close-Pet([string]$id) {
  $st = $script:Pets[$id]
  if (-not $st) { return }
  try { if ($st.MenuWin) { $st.MenuWin.Close() } } catch {}
  try { $st.Win.Close() } catch {}
  $script:Pets.Remove($id) | Out-Null
}

function Sync-Config() {
  try {
    $info = Get-Item -LiteralPath $ConfigFile -ErrorAction SilentlyContinue
    if (-not $info) { return }
    if ($info.LastWriteTime -le $script:ConfigMtime) { return }
    $script:ConfigMtime = $info.LastWriteTime
    $cfg = Read-JsonFile $ConfigFile
    if (-not $cfg) { return }
    $pets = @()
    try { $pets = @($cfg.pets) } catch {}
    if ($pets.Count -eq 0) {
      foreach ($id in @($script:Pets.Keys)) { Close-Pet $id }
      return
    }
    if (-not [string]::IsNullOrWhiteSpace([string]$cfg.authUrl)) { Ensure-Session ([string]$cfg.authUrl) }

    $wanted = @{}
    foreach ($p in $pets) { $wanted[[string]$p.id] = $p }
    foreach ($id in @($script:Pets.Keys)) { if (-not $wanted.ContainsKey($id)) { Close-Pet $id } }
    foreach ($id in $wanted.Keys) {
      if ($script:Pets.ContainsKey($id)) {
        $script:Pets[$id].Cfg = $wanted[$id]
        Update-PetInfo $script:Pets[$id]
        try {
          $ev = $wanted[$id].event
          if ($null -ne $ev -and $null -ne $ev.at) {
            $evAt = [double]$ev.at
            if ($evAt -gt [double]$script:Pets[$id].LastEventAt) {
              $script:Pets[$id].LastEventAt = $evAt
              $stEv = $script:Pets[$id]
              $stEv.LastTurn = @{ amount = $ev.amount; currency = $ev.currency; ts = $ev.ts }
              if ($null -eq $stEv.Prefs.turns) { $stEv.Prefs.turns = @() }
              if ($null -ne $ev.amount) {
                $turns = @($stEv.Prefs.turns)
                $atTs = $ev.ts
                if ($null -eq $atTs) { $atTs = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds() }
                $turns += @{ at = [double]$atTs; amount = [double]$ev.amount; currency = [string]$ev.currency }
                if ($turns.Count -gt 100) { $turns = @($turns | Select-Object -Last 100) }
                $stEv.Prefs.turns = $turns
                Save-Prefs
              }
              $nowMs = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
              if (($nowMs - $evAt) -lt 60000) { Show-Info $stEv 8 }
            }
          }
        } catch {}
      } else {
        New-Pet $wanted[$id] | Out-Null
      }
    }

    try {
      $recAt = 0
      try { $recAt = [double]$cfg.recenterAt } catch {}
      if ($recAt -gt $script:LastRecenterAt) {
        $script:LastRecenterAt = $recAt
        $wa2 = [System.Windows.SystemParameters]::WorkArea
        $idx2 = 0
        foreach ($k2 in @($script:Pets.Keys)) {
          $st2 = $script:Pets[$k2]
          if (-not $st2) { continue }
          $st2.Win.Left = [double]($wa2.Left + ($wa2.Width - $st2.Win.Width) / 2)
          $st2.Win.Top = [double]($wa2.Top + ($wa2.Height - $st2.Win.Height) / 2 + ($idx2 * 30))
          $script:Pos[[string]$k2] = @([double]$st2.Win.Left, [double]$st2.Win.Top)
          $idx2 += 1
        }
        Save-Positions
      }
    } catch {}
    $script:IdleStarted = [datetime]::Now
  } catch {}
}

$script:PidFile = $PosFile + '.pid'
try {
  $mutex = New-Object System.Threading.Mutex($false, 'Global\DshAiHubDesktopPetHelper')
  if (-not $mutex.WaitOne(0)) {
    try {
      if (Test-Path -LiteralPath $script:PidFile) {
        $oldPid = 0
        try { $oldPid = [int]((Get-Content -LiteralPath $script:PidFile -Raw) -replace '[^0-9]', '') } catch {}
        if ($oldPid -gt 0 -and $oldPid -ne $PID) { Stop-Process -Id $oldPid -Force -ErrorAction SilentlyContinue }
      }
    } catch {}
    Start-Sleep -Milliseconds 500
    if (-not $mutex.WaitOne(4000)) { exit }
  }
  $script:Mutex = $mutex
  try {
    $allHelpers = Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" -ErrorAction SilentlyContinue
    foreach ($hp in @($allHelpers)) {
      if ($null -eq $hp) { continue }
      if ($hp.ProcessId -ne $PID -and $hp.CommandLine -and $hp.CommandLine -like '*desktop-pet.ps1*') {
        try { Stop-Process -Id $hp.ProcessId -Force -ErrorAction SilentlyContinue } catch {}
      }
    }
  } catch {}
  Start-Sleep -Milliseconds 250
  try { Set-Content -LiteralPath $script:PidFile -Value $PID -Encoding ASCII } catch {}
} catch {}

$timer = New-Object System.Windows.Threading.DispatcherTimer
$timer.Interval = [TimeSpan]::FromMilliseconds(1200)
$timer.add_Tick({ Sync-Config })
$timer.Start()

$dataTimer = New-Object System.Windows.Threading.DispatcherTimer
$dataTimer.Interval = [TimeSpan]::FromSeconds(20)
$dataTimer.add_Tick({
  try {
    foreach ($id in @($script:Pets.Keys)) {
      try { Update-PetInfo $script:Pets[$id] } catch {}
    }
  } catch {}
})
$dataTimer.Start()

$script:IdleStarted = [datetime]::Now
$idleTimer = New-Object System.Windows.Threading.DispatcherTimer
$idleTimer.Interval = [TimeSpan]::FromSeconds(5)
$idleTimer.add_Tick({
  try {
    if ($script:Pets.Count -eq 0 -and ([datetime]::Now - $script:IdleStarted).TotalSeconds -gt 30) {
      $idleTimer.Stop()
      $script:App.Shutdown()
    }
  } catch {}
})
$idleTimer.Start()

Sync-Config
try { [void]$script:App.Run() } finally {
  try {
    if (Test-Path -LiteralPath $script:PidFile) {
      $cur = (Get-Content -LiteralPath $script:PidFile -Raw) -replace '[^0-9]', ''
      if ($cur -eq "$PID") { Remove-Item -LiteralPath $script:PidFile -Force -ErrorAction SilentlyContinue }
    }
  } catch {}
  try { if ($script:Mutex) { $script:Mutex.ReleaseMutex() } } catch {}
}
