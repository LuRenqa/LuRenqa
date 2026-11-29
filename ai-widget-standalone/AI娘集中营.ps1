# ============================================================================
# AI娘集中营 · 独立版（不依赖 DeepSeek Harness）
# ----------------------------------------------------------------------------
# 功能：
#   · 9 只 AI娘桌宠（Gemini/Kimi/GLM/千问/Grok/DeepSeek/Claude/GPT/MIMO），各自开关
#   · 常驻信息框：名字 / 余额 / 峰谷时段（余额与峰谷来自 DeepSeek 官方接口，需填 API Key）
#   · 菜单：大小 / 文本框 / 形态(状态1↔状态2) / 电竞 / 粒子 / 音效 / 碎碎念 / 表情包(即将推出) / 语音(即将推出) / 性能监控
#   · 托盘图标 + 设置窗口（9 张卡片开关、API Key、全部开启/关闭、重新居中）
# 说明：
#   · 桌宠本体是同目录的 desktop-pet.ps1（由 ../../dsh-ai-widget-hub/assets 生成，去掉 DSH 相关功能）
#   · 本程序负责：写配置、取余额、拉起/看护桌宠进程、提供设置界面
#   · 数据目录：%LOCALAPPDATA%\AI娘集中营
# ============================================================================
param(
  [string]$DataDir = '',
  [switch]$SelfTest,
  [switch]$NoPet,
  [int]$SmokeSeconds = 0
)

$ErrorActionPreference = 'Continue'
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase, System.Windows.Forms, System.Drawing

$script:Root = $PSScriptRoot
$script:PetScript = Join-Path $script:Root 'desktop-pet.ps1'

function First-Existing([string[]]$paths) {
  foreach ($p in $paths) { if ($p -and (Test-Path -LiteralPath $p)) { return $p } }
  return ''
}

# 素材目录：优先本目录（打包后的 dist），其次同级插件目录（仓库里开发时）
$script:WidgetRoot = First-Existing @(
  (Join-Path $script:Root 'widgets'),
  (Join-Path $script:Root '..\dsh-ai-widget-hub\widgets'),
  (Join-Path $script:Root 'assets\widgets')
)
$script:EsportsRoot = First-Existing @(
  (Join-Path $script:Root 'esports'),
  (Join-Path $script:Root 'assets\esports'),
  (Join-Path $script:Root '..\dsh-ai-widget-hub\assets\esports')
)
$script:IconRoot = First-Existing @(
  (Join-Path $script:Root 'icons'),
  (Join-Path $script:Root '..\dsh-ai-widget-hub\assets\icons')
)

$script:DataDir = $DataDir
if ([string]::IsNullOrWhiteSpace($script:DataDir)) {
  $script:DataDir = Join-Path $env:LOCALAPPDATA 'AI娘集中营'
}
try { if (-not (Test-Path -LiteralPath $script:DataDir)) { New-Item -ItemType Directory -Path $script:DataDir -Force | Out-Null } } catch {}
$script:LogFile = Join-Path $script:DataDir 'app.log'
function Log([string]$msg) {
  try {
    $line = (Get-Date -Format 'HH:mm:ss') + ' ' + $msg
    Add-Content -LiteralPath $script:LogFile -Value $line -Encoding UTF8
    $info = Get-Item -LiteralPath $script:LogFile -ErrorAction SilentlyContinue
    if ($info -and $info.Length -gt 262144) { Set-Content -LiteralPath $script:LogFile -Value '' -Encoding UTF8 }
  } catch {}
}

$script:SettingsFile = Join-Path $script:DataDir 'settings.json'
$script:PetConfigFile = Join-Path $script:DataDir 'pet-config.json'
$script:PosFile = Join-Path $script:DataDir 'pet-pos.json'

# ── 9 只 AI娘 ───────────────────────────────────────────────────────────────
$script:Widgets = @(
  @{ id = 'neko';     name = 'Gemini娘';   accent = '#8e75f0'; img1 = 'neko1.png' },
  @{ id = 'kimi';     name = 'Kimi娘';     accent = '#9aa7b5'; img1 = 'kimi1.png' },
  @{ id = 'glm';      name = 'GLM娘';      accent = '#6b6b6b'; img1 = 'glm1.png' },
  @{ id = 'qwen';     name = '千问娘';     accent = '#7cc8f0'; img1 = 'qwen1.png' },
  @{ id = 'grok';     name = 'Grok娘';     accent = '#d4af37'; img1 = 'grok1.png' },
  @{ id = 'whale';    name = 'DeepSeek娘'; accent = '#4d6bfe'; img1 = 'DSniang1.png' },
  @{ id = 'xiaoke';   name = 'Claude娘';   accent = '#d97757'; img1 = 'xiaoke1.png' },
  @{ id = 'gptniang'; name = 'GPT娘';      accent = '#10a37f'; img1 = 'gptniang1.png' },
  @{ id = 'mimo';     name = 'MIMO娘';     accent = '#ff6a00'; img1 = 'mimo1.png' }
)

function Widget-File([string]$id, [string]$name, [string]$fallbackRoot) {
  if (-not $name) { return '' }
  $p = ''
  if ($id -and $script:WidgetRoot) { $p = Join-Path $script:WidgetRoot (Join-Path $id (Join-Path 'assets' $name)) }
  if ($p -and (Test-Path -LiteralPath $p)) { return $p }
  if ($fallbackRoot) {
    $p2 = Join-Path $fallbackRoot $name
    if (Test-Path -LiteralPath $p2) { return $p2 }
  }
  return ''
}

function Get-WidgetVersion([string]$id) {
  try {
    $p = Join-Path $script:WidgetRoot (Join-Path $id 'package.json')
    if (Test-Path -LiteralPath $p) {
      $j = Get-Content -LiteralPath $p -Raw -Encoding UTF8 | ConvertFrom-Json
      if ($j.version) { return [string]$j.version }
    }
  } catch {}
  return '1.0.0'
}

# ── JSON 读写（原子替换） ───────────────────────────────────────────────────
function Read-Json([string]$path) {
  try {
    if (-not (Test-Path -LiteralPath $path)) { return $null }
    $raw = Get-Content -LiteralPath $path -Raw -Encoding UTF8
    if ([string]::IsNullOrWhiteSpace($raw)) { return $null }
    return ($raw | ConvertFrom-Json)
  } catch { return $null }
}

function Write-Json([string]$path, $value) {
  try {
    $dir = Split-Path -Parent $path
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    $tmp = $path + '.tmp'
    $text = ($value | ConvertTo-Json -Depth 10)
    $enc = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($tmp, $text, $enc)
    Move-Item -LiteralPath $tmp -Destination $path -Force
    return $true
  } catch { return $false }
}

# ── 设置 ────────────────────────────────────────────────────────────────────
function Default-Settings() {
  $enabled = @{}
  foreach ($w in $script:Widgets) { $enabled[$w.id] = ($w.id -eq 'mimo') }
  return [pscustomobject]@{
    version = 1
    apiKey = ''
    enabled = $enabled
    autoStartPet = $true
  }
}

function Load-Settings() {
  $s = Read-Json $script:SettingsFile
  $def = Default-Settings
  if (-not $s) { return $def }
  try {
    if ($s.apiKey) { $def.apiKey = [string]$s.apiKey }
    if ($s.enabled) {
      foreach ($w in $script:Widgets) {
        $v = $s.enabled.($w.id)
        if ($null -ne $v) { $def.enabled[$w.id] = [bool]$v }
      }
    }
    if ($null -ne $s.autoStartPet) { $def.autoStartPet = [bool]$s.autoStartPet }
  } catch {}
  return $def
}

$script:Settings = Load-Settings

function Save-Settings() {
  $enabled = @{}
  foreach ($w in $script:Widgets) { $enabled[$w.id] = [bool]$script:Settings.enabled[$w.id] }
  $obj = [pscustomobject]@{ version = 1; apiKey = [string]$script:Settings.apiKey; enabled = $enabled; autoStartPet = [bool]$script:Settings.autoStartPet }
  Write-Json $script:SettingsFile $obj | Out-Null
}

# ── 峰谷时段（与 DSH 版挂件同一套规则） ─────────────────────────────────────
$script:PeakHours = @(@(9, 12), @(14, 18))
$script:WeekendValleyFrom = 1787414400L   # 北京时间 2026-08-23 00:00
$script:HolidayValleyFrom = 1790006400L   # 北京时间 2026-09-19 00:00
$script:HolidayValley = @(
  '2026-01-01','2026-01-02','2026-01-03',
  '2026-02-15','2026-02-16','2026-02-17','2026-02-18','2026-02-19','2026-02-20','2026-02-21','2026-02-22','2026-02-23',
  '2026-04-04','2026-04-05','2026-04-06',
  '2026-05-01','2026-05-02','2026-05-03','2026-05-04','2026-05-05',
  '2026-06-19','2026-06-20','2026-06-21',
  '2026-09-25','2026-09-26','2026-09-27',
  '2026-10-01','2026-10-02','2026-10-03','2026-10-04','2026-10-05','2026-10-06','2026-10-07'
)

function Get-BeijingTime([long]$sec) {
  return ([DateTimeOffset]::FromUnixTimeSeconds($sec)).ToOffset([TimeSpan]::FromHours(8))
}

function Test-PeakTime([long]$sec) {
  try {
    $bj = Get-BeijingTime $sec
    if ($sec -ge $script:WeekendValleyFrom) {
      $dw = $bj.DayOfWeek
      if ($dw -eq [DayOfWeek]::Saturday -or $dw -eq [DayOfWeek]::Sunday) { return $false }
    }
    if ($sec -ge $script:HolidayValleyFrom) {
      $d = $bj.ToString('yyyy-MM-dd')
      if ($script:HolidayValley -contains $d) { return $false }
    }
    $h = $bj.Hour
    foreach ($p in $script:PeakHours) {
      if ($h -ge [int]$p[0] -and $h -lt [int]$p[1]) { return $true }
    }
  } catch {}
  return $false
}

function Get-NextPeakChange([long]$sec) {
  try {
    $cur = Test-PeakTime $sec
    $bj = Get-BeijingTime $sec
    $day0 = ([DateTimeOffset]::new($bj.Year, $bj.Month, $bj.Day, 0, 0, 0, [TimeSpan]::FromHours(8))).ToUnixTimeSeconds()
    for ($d = 0; $d -le 12; $d++) {
      foreach ($edge in @(0, 9, 12, 14, 18)) {
        $cand = [long]($day0 + $d * 86400 + $edge * 3600)
        if ($cand -le ($sec + 1)) { continue }
        if ((Test-PeakTime $cand) -ne $cur) { return $cand }
      }
    }
  } catch {}
  return 0L
}

# ── 余额（DeepSeek 官方接口） ───────────────────────────────────────────────
$script:Balance = @{ ok = $false; balance = $null; currency = 'CNY'; isPeak = $false; peakAt = 0; error = ''; at = 0; loading = $false }
$script:FetchPs = $null
$script:FetchHandle = $null

$script:FetchScript = @'
param([string]$ApiKey)
$ErrorActionPreference = 'Stop'
$headers = @{ 'Authorization' = 'Bearer ' + $ApiKey; 'Accept' = 'application/json' }
$r = $null
try {
  $r = Invoke-RestMethod -Uri 'https://api.deepseek.com/user/balance' -Headers $headers -Method Get -TimeoutSec 12
} catch {
  $code = 0
  $body = ''
  try {
    $resp = $_.Exception.Response
    if ($resp) {
      $code = [int]$resp.StatusCode
      $stream = $resp.GetResponseStream()
      if ($stream) {
        $reader = New-Object System.IO.StreamReader($stream)
        $body = $reader.ReadToEnd()
      }
    }
  } catch {}
  $msg = ''
  if ($body) {
    try { $j = $body | ConvertFrom-Json; if ($j.error.message) { $msg = [string]$j.error.message } } catch {}
  }
  if (-not $msg) { $msg = $_.Exception.Message }
  if ($code -eq 401) { $msg = 'API Key 无效或已过期：' + $msg }
  elseif ($code -gt 0) { $msg = 'HTTP ' + $code + '：' + $msg }
  return @{ ok = $false; error = $msg }
}
$infos = @($r.balance_infos)
$pick = $null
foreach ($i in $infos) { if ([string]$i.currency -eq 'CNY') { $pick = $i; break } }
if ($null -eq $pick -and $infos.Count -gt 0) { $pick = $infos[0] }
if ($null -eq $pick) { return @{ ok = $false; error = '接口未返回余额' } }
return @{ ok = $true; balance = [double]$pick.total_balance; currency = [string]$pick.currency }
'@

function Update-PeakNow {
  try {
    $now = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
    $script:Balance.isPeak = (Test-PeakTime $now)
    $script:Balance.peakAt = (Get-NextPeakChange $now)
  } catch {}
}

function Start-BalanceFetch {
  Update-PeakNow
  try {
    if ($script:FetchPs -and $script:FetchHandle -and -not $script:FetchHandle.IsCompleted) { return }
    $key = [string]$script:Settings.apiKey
    if ([string]::IsNullOrWhiteSpace($key)) {
      $script:Balance.ok = $false
      $script:Balance.error = '未填写 API Key'
      Update-PeakNow
      Write-PetConfig | Out-Null
      return
    }
    if ($script:FetchPs) { try { $script:FetchPs.Dispose() } catch {} }
    $script:FetchPs = [PowerShell]::Create()
    [void]$script:FetchPs.AddScript($script:FetchScript).AddParameter('ApiKey', $key)
    $script:FetchHandle = $script:FetchPs.BeginInvoke()
    $script:FetchStartedAt = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
    $script:Balance.loading = $true
  } catch {
    $script:Balance.loading = $false
    $script:Balance.error = '发起请求失败：' + $_.Exception.Message
  }
}

function Complete-BalanceFetch {
  try {
    if ($script:FetchStartedAt -and ([DateTimeOffset]::UtcNow.ToUnixTimeSeconds() - [long]$script:FetchStartedAt) -gt 25) {
      try { if ($script:FetchPs) { $script:FetchPs.Stop() } } catch {}
      $script:FetchHandle = $null
      $script:Balance.loading = $false
      $script:Balance.ok = $false
      $script:Balance.error = '余额请求超时（网络或代理问题）'
      return $false
    }
    if (-not $script:FetchHandle -or -not $script:FetchHandle.IsCompleted) { return $false }
    $out = $null
    try { $out = $script:FetchPs.EndInvoke($script:FetchHandle) } catch { $out = $null }
    $script:FetchHandle = $null
    $script:Balance.loading = $false
    if ($null -eq $out -or $out.Count -eq 0) {
      $script:Balance.ok = $false
      $script:Balance.error = '请求没有返回'
      return $false
    }
    $res = $out[0]
    if ($res -is [System.Collections.IDictionary] -and $res.Contains('ok')) {
      if ($res['ok'] -eq $true) {
        $script:Balance.ok = $true
        $script:Balance.balance = [double]$res['balance']
        $script:Balance.currency = [string]$res['currency']
        $script:Balance.error = ''
      } else {
        $script:Balance.ok = $false
        $script:Balance.error = [string]$res['error']
      }
    } else {
      $script:Balance.ok = $false
      $script:Balance.error = '返回格式异常'
    }
    $now = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
    $script:Balance.isPeak = (Test-PeakTime $now)
    $script:Balance.peakAt = (Get-NextPeakChange $now)
    $script:Balance.at = $now
    return $true
  } catch {
    $script:Balance.loading = $false
    $script:Balance.error = '读取结果失败：' + $_.Exception.Message
    return $false
  }
}

function Format-Money($amount, [string]$currency) {
  try {
    if ($null -eq $amount) { return '—' }
    $sym = '¥'
    if ($currency -and $currency -ne 'CNY') { $sym = [string]$currency + ' ' }
    return $sym + ([double]$amount).ToString('0.00')
  } catch { return '—' }
}

function Peak-Text() {
  $txt = '谷时'
  if ($script:Balance.isPeak) { $txt = '峰时' }
  if (-not $script:Balance.peakAt -or $script:Balance.peakAt -le 0) { return $txt + ' · 剩余 —' }
  $remain = [long]($script:Balance.peakAt - [DateTimeOffset]::UtcNow.ToUnixTimeSeconds())
  if ($remain -lt 0) { $remain = 0 }
  $h = [int][math]::Floor($remain / 3600)
  $m = [int][math]::Floor(($remain % 3600) / 60)
  if ($h -gt 0) { return $txt + ' · 剩余 ' + $h + ' 小时 ' + $m + ' 分' }
  if ($m -gt 0) { return $txt + ' · 剩余 ' + $m + ' 分' }
  return $txt + ' · 剩余 ' + $remain + ' 秒'
}

# ── 宠物配置 ────────────────────────────────────────────────────────────────
$script:RecenterAt = 0

function Build-PetData() {
  return [ordered]@{
    ok = [bool]$script:Balance.ok
    balance = $script:Balance.balance
    currency = [string]$script:Balance.currency
    isPeak = [bool]$script:Balance.isPeak
    peakNextChangeAt = [long]$script:Balance.peakAt
    usageLabel = 'DeepSeek 官方余额'
  }
}

function Write-PetConfig {
  try {
    $data = Build-PetData
    $pets = New-Object System.Collections.ArrayList
    foreach ($w in $script:Widgets) {
      if (-not $script:Settings.enabled[$w.id]) { continue }
      $img2 = Widget-File $w.id ($w.id + '2.png') ''
      $img3 = Widget-File $w.id ($w.id + '.png') $script:EsportsRoot
      $sound = Widget-File $w.id 'D1.mp3' ''
      $pet = [ordered]@{
        id = $w.id
        name = $w.name
        accent = $w.accent
        img1 = (Widget-File $w.id $w.img1 '')
        img2 = $img2
        img3 = $img3
        sound1 = $sound
        data = $data
      }
      [void]$pets.Add($pet)
    }
    $cfg = [ordered]@{ pets = @($pets); recenterAt = [long]$script:RecenterAt }
    Write-Json $script:PetConfigFile $cfg | Out-Null
    return $true
  } catch { return $false }
}

# ── 宠物进程 ────────────────────────────────────────────────────────────────
$script:PetProc = $null

function Start-Pet {
  try {
    if ($script:NoPet) { return }
    if (-not (Test-Path -LiteralPath $script:PetScript)) { return }
    $petArgs = '-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "' + $script:PetScript + '" -ConfigFile "' + $script:PetConfigFile + '" -PosFile "' + $script:PosFile + '"'
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = 'powershell.exe'
    $psi.Arguments = $petArgs
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.WindowStyle = [System.Diagnostics.ProcessWindowStyle]::Hidden
    $script:PetProc = [System.Diagnostics.Process]::Start($psi)
  } catch {}
}

function Stop-Pet {
  try {
    if ($script:PetProc -and -not $script:PetProc.HasExited) {
      & taskkill /PID ([string]$script:PetProc.Id) /T /F 2>$null | Out-Null
    }
  } catch {}
  $script:PetProc = $null
}

function Test-PetAlive {
  try { if ($script:PetProc -and -not $script:PetProc.HasExited) { return $true } } catch {}
  return $false
}

# ── 托盘 + 设置窗口 ─────────────────────────────────────────────────────────
$script:App = New-Object System.Windows.Application
$script:App.ShutdownMode = [System.Windows.ShutdownMode]::OnExplicitShutdown
$script:Tray = $null
$script:Win = $null
$script:CardToggles = @{}
$script:Exiting = $false
$script:KeyBox = $null
$script:StatusText = $null
$script:BalanceText = $null

function New-Brush([string]$hex, [double]$opacity = 1) {
  try {
    $c = [System.Windows.Media.ColorConverter]::ConvertFromString($hex)
    $b = New-Object System.Windows.Media.SolidColorBrush($c)
    $b.Opacity = $opacity
    return $b
  } catch { return [System.Windows.Media.Brushes]::Gray }
}

function New-Text([string]$text, [double]$size, [string]$color = '#2a2140', [bool]$bold = $false) {
  $t = New-Object System.Windows.Controls.TextBlock
  $t.Text = $text
  $t.FontSize = $size
  $t.Foreground = New-Brush $color 1
  $t.TextWrapping = [System.Windows.TextWrapping]::Wrap
  if ($bold) { $t.FontWeight = [System.Windows.FontWeights]::SemiBold }
  return $t
}

function Update-Switch([object]$tg, [bool]$on) {
  try {
    if ($on) {
      $tg.Content = '开'
      $tg.Background = New-Brush '#16a34a' 1
      $tg.Foreground = [System.Windows.Media.Brushes]::White
    } else {
      $tg.Content = '关'
      $tg.Background = New-Brush '#cbd2dc' 1
      $tg.Foreground = New-Brush '#41505f' 1
    }
    $tg.IsChecked = $on
  } catch {}
}

function Save-And-Apply {
  Save-Settings
  Write-PetConfig | Out-Null
  if (-not (Test-PetAlive)) { Start-Pet }
  Update-BalanceText
}

function Update-BalanceText {
  try {
    if (-not $script:BalanceText) { return }
    if ($script:Balance.loading) { $script:BalanceText.Text = '正在查询余额…'; return }
    if ($script:Balance.ok) {
      $script:BalanceText.Text = '余额 ' + (Format-Money $script:Balance.balance $script:Balance.currency) + '　' + (Peak-Text)
    } else {
      $script:BalanceText.Text = '余额 —　' + (Peak-Text) + '　（' + $script:Balance.error + '）'
      if ($script:LastLoggedError -ne $script:Balance.error) {
        $script:LastLoggedError = $script:Balance.error
        Log ('balance error: ' + $script:Balance.error)
      }
    }
  } catch {}
}

function Build-Card($w) {
  $border = New-Object System.Windows.Controls.Border
  $border.Width = 320
  $border.Height = 84
  $border.Margin = New-Object System.Windows.Thickness(0, 0, 12, 12)
  $border.CornerRadius = New-Object System.Windows.CornerRadius(12)
  $border.Background = New-Brush '#ffffff' 1
  $border.BorderThickness = New-Object System.Windows.Thickness(1)
  $border.BorderBrush = New-Brush '#e3e6ef' 1
  $border.Padding = New-Object System.Windows.Thickness(10)

  $grid = New-Object System.Windows.Controls.Grid
  $col1 = New-Object System.Windows.Controls.ColumnDefinition
  $col1.Width = [System.Windows.GridLength]::Auto
  $col2 = New-Object System.Windows.Controls.ColumnDefinition
  $col2.Width = New-Object System.Windows.GridLength(1, [System.Windows.GridUnitType]::Star)
  $col3 = New-Object System.Windows.Controls.ColumnDefinition
  $col3.Width = [System.Windows.GridLength]::Auto
  [void]$grid.ColumnDefinitions.Add($col1)
  [void]$grid.ColumnDefinitions.Add($col2)
  [void]$grid.ColumnDefinitions.Add($col3)

  $iconPath = ''
  if ($script:IconRoot) { $p = Join-Path $script:IconRoot ($w.id + '.png'); if (Test-Path -LiteralPath $p) { $iconPath = $p } }
  if (-not $iconPath) { $iconPath = (Widget-File $w.id $w.img1 '') }

  $img = New-Object System.Windows.Controls.Image
  $img.Width = 54; $img.Height = 54
  $img.Stretch = [System.Windows.Media.Stretch]::Uniform
  try {
    $bmp = New-Object System.Windows.Media.Imaging.BitmapImage
    $bmp.BeginInit(); $bmp.CacheOption = [System.Windows.Media.Imaging.BitmapCacheOption]::OnLoad
    $bmp.UriSource = New-Object System.Uri($iconPath); $bmp.EndInit(); $bmp.Freeze()
    $img.Source = $bmp
  } catch {}
  $img.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
  [System.Windows.Controls.Grid]::SetColumn($img, 0)
  [void]$grid.Children.Add($img)

  $stack = New-Object System.Windows.Controls.StackPanel
  $stack.Margin = New-Object System.Windows.Thickness(10, 0, 8, 0)
  $stack.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
  $name = New-Text $w.name 15 $w.accent $true
  $ver = New-Text ('v' + (Get-WidgetVersion $w.id) + ' · 双形态') 11 '#8b93a7'
  [void]$stack.Children.Add($name)
  [void]$stack.Children.Add($ver)
  [System.Windows.Controls.Grid]::SetColumn($stack, 1)
  [void]$grid.Children.Add($stack)

  $tg = New-Object System.Windows.Controls.Primitives.ToggleButton
  $tg.Width = 46; $tg.Height = 26
  $tg.FontSize = 12
  $tg.Cursor = [System.Windows.Input.Cursors]::Hand
  $tg.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
  $tg.HorizontalAlignment = [System.Windows.HorizontalAlignment]::Right
  Update-Switch $tg ([bool]$script:Settings.enabled[$w.id])
  $id = $w.id
  $tg.add_Click({
    param($sender, $e)
    try {
      $on = [bool]$sender.IsChecked
      $script:Settings.enabled[$id] = $on
      Update-Switch $sender $on
      Save-And-Apply
      $e.Handled = $true
    } catch {}
  })
  $script:CardToggles[$id] = $tg
  [System.Windows.Controls.Grid]::SetColumn($tg, 2)
  [void]$grid.Children.Add($tg)

  $border.Child = $grid
  return $border
}

function Build-SettingsWindow {
  $win = New-Object System.Windows.Window
  $win.Title = 'AI娘集中营 · 设置（独立版）'
  $win.Width = 760
  $win.Height = 720
  $win.WindowStartupLocation = [System.Windows.WindowStartupLocation]::CenterScreen
  $win.Background = New-Brush '#f4f6fb' 1
  $win.ShowInTaskbar = $true

  $rootGrid = New-Object System.Windows.Controls.Grid
  $r0 = New-Object System.Windows.Controls.RowDefinition
  $r0.Height = [System.Windows.GridLength]::Auto
  $r1 = New-Object System.Windows.Controls.RowDefinition
  $r1.Height = New-Object System.Windows.GridLength(1, [System.Windows.GridUnitType]::Star)
  $r2 = New-Object System.Windows.Controls.RowDefinition
  $r2.Height = [System.Windows.GridLength]::Auto
  [void]$rootGrid.RowDefinitions.Add($r0)
  [void]$rootGrid.RowDefinitions.Add($r1)
  [void]$rootGrid.RowDefinitions.Add($r2)

  # 头部：标题 + 余额 + API Key
  $head = New-Object System.Windows.Controls.StackPanel
  $head.Margin = New-Object System.Windows.Thickness(18, 16, 18, 8)
  $title = New-Text 'AI娘集中营 · 独立版' 20 '#1c2333' $true
  $sub = New-Text '9 只 AI娘桌宠，各自开关。余额与峰谷来自 DeepSeek 官方接口，需要填写 API Key。' 12 '#6b7280'
  $sub.Margin = New-Object System.Windows.Thickness(0, 4, 0, 10)
  [void]$head.Children.Add($title)
  [void]$head.Children.Add($sub)

  $keyRow = New-Object System.Windows.Controls.StackPanel
  $keyRow.Orientation = [System.Windows.Controls.Orientation]::Horizontal
  $keyLabel = New-Text 'API Key' 13 '#2a2140' $true
  $keyLabel.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
  $keyLabel.Width = 64
  [void]$keyRow.Children.Add($keyLabel)
  $box = New-Object System.Windows.Controls.TextBox
  $box.Width = 330
  $box.Height = 28
  $box.FontSize = 13
  $box.VerticalContentAlignment = [System.Windows.VerticalAlignment]::Center
  $box.Text = [string]$script:Settings.apiKey
  $box.ToolTip = 'DeepSeek 开放平台 API Key（sk-…），只保存在本机 %LOCALAPPDATA%\AI娘集中营\settings.json'
  [void]$keyRow.Children.Add($box)
  $btnSaveKey = New-Object System.Windows.Controls.Button
  $btnSaveKey.Content = '保存并测试'
  $btnSaveKey.Width = 96; $btnSaveKey.Height = 28
  $btnSaveKey.Margin = New-Object System.Windows.Thickness(8, 0, 0, 0)
  $btnSaveKey.FontSize = 12
  $btnSaveKey.add_Click({
    param($sender, $e)
    try {
      $script:Settings.apiKey = [string]$script:KeyBox.Text
      Save-Settings
      Start-BalanceFetch
      $e.Handled = $true
    } catch {}
  })
  [void]$keyRow.Children.Add($btnSaveKey)
  [void]$head.Children.Add($keyRow)

  $balRow = New-Object System.Windows.Controls.StackPanel
  $balRow.Orientation = [System.Windows.Controls.Orientation]::Horizontal
  $balRow.Margin = New-Object System.Windows.Thickness(0, 8, 0, 0)
  $bal = New-Text '余额 —' 13 '#2255cc' $true
  $bal.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
  [void]$balRow.Children.Add($bal)
  $btnRefresh = New-Object System.Windows.Controls.Button
  $btnRefresh.Content = '刷新余额'
  $btnRefresh.Width = 84; $btnRefresh.Height = 26
  $btnRefresh.Margin = New-Object System.Windows.Thickness(10, 0, 0, 0)
  $btnRefresh.FontSize = 12
  $btnRefresh.add_Click({ param($s, $e) try { Start-BalanceFetch; $e.Handled = $true } catch {} })
  [void]$balRow.Children.Add($btnRefresh)
  $btnAllOn = New-Object System.Windows.Controls.Button
  $btnAllOn.Content = '全部开启'
  $btnAllOn.Width = 84; $btnAllOn.Height = 26
  $btnAllOn.Margin = New-Object System.Windows.Thickness(10, 0, 0, 0)
  $btnAllOn.FontSize = 12
  $btnAllOn.add_Click({
    param($s, $e)
    try {
      foreach ($w in $script:Widgets) { $script:Settings.enabled[$w.id] = $true; Update-Switch $script:CardToggles[$w.id] $true }
      Save-And-Apply; $e.Handled = $true
    } catch {}
  })
  [void]$balRow.Children.Add($btnAllOn)
  $btnAllOff = New-Object System.Windows.Controls.Button
  $btnAllOff.Content = '全部关闭'
  $btnAllOff.Width = 84; $btnAllOff.Height = 26
  $btnAllOff.Margin = New-Object System.Windows.Thickness(8, 0, 0, 0)
  $btnAllOff.FontSize = 12
  $btnAllOff.add_Click({
    param($s, $e)
    try {
      foreach ($w in $script:Widgets) { $script:Settings.enabled[$w.id] = $false; Update-Switch $script:CardToggles[$w.id] $false }
      Save-And-Apply; $e.Handled = $true
    } catch {}
  })
  [void]$balRow.Children.Add($btnAllOff)
  [void]$head.Children.Add($balRow)
  [System.Windows.Controls.Grid]::SetRow($head, 0)
  [void]$rootGrid.Children.Add($head)

  # 卡片区
  $scroll = New-Object System.Windows.Controls.ScrollViewer
  $scroll.VerticalScrollBarVisibility = [System.Windows.Controls.ScrollBarVisibility]::Auto
  $scroll.Margin = New-Object System.Windows.Thickness(18, 4, 8, 4)
  $wrap = New-Object System.Windows.Controls.WrapPanel
  $wrap.Orientation = [System.Windows.Controls.Orientation]::Horizontal
  foreach ($w in $script:Widgets) { [void]$wrap.Children.Add((Build-Card $w)) }
  $scroll.Content = $wrap
  [System.Windows.Controls.Grid]::SetRow($scroll, 1)
  [void]$rootGrid.Children.Add($scroll)

  # 底部
  $foot = New-Object System.Windows.Controls.StackPanel
  $foot.Margin = New-Object System.Windows.Thickness(18, 6, 18, 14)
  $tip = New-Text '提示：桌宠在主屏幕上，拖动可移动；右键/点击桌宠上的菜单按钮可切换形态、开电竞模式、调音效与碎碎念。关闭本窗口不会退出程序，程序在托盘里。' 11 '#8b93a7'
  [void]$foot.Children.Add($tip)
  $footRow = New-Object System.Windows.Controls.StackPanel
  $footRow.Orientation = [System.Windows.Controls.Orientation]::Horizontal
  $footRow.Margin = New-Object System.Windows.Thickness(0, 6, 0, 0)
  $btnRecenter = New-Object System.Windows.Controls.Button
  $btnRecenter.Content = '桌宠重新居中'
  $btnRecenter.Width = 120; $btnRecenter.Height = 28
  $btnRecenter.FontSize = 12
  $btnRecenter.add_Click({
    param($s, $e)
    try { $script:RecenterAt = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds(); Write-PetConfig | Out-Null; $e.Handled = $true } catch {}
  })
  [void]$footRow.Children.Add($btnRecenter)
  $btnQuit = New-Object System.Windows.Controls.Button
  $btnQuit.Content = '退出程序'
  $btnQuit.Width = 96; $btnQuit.Height = 28
  $btnQuit.Margin = New-Object System.Windows.Thickness(8, 0, 0, 0)
  $btnQuit.FontSize = 12
  $btnQuit.add_Click({ param($s, $e) try { Exit-App; $e.Handled = $true } catch {} })
  [void]$footRow.Children.Add($btnQuit)
  [void]$foot.Children.Add($footRow)
  [System.Windows.Controls.Grid]::SetRow($foot, 2)
  [void]$rootGrid.Children.Add($foot)

  $win.Content = $rootGrid
  $win.Add_Closing({
    param($sender, $e)
    try {
      if ($script:Exiting) { $e.Cancel = $false; return }
      # 关窗=收进托盘，不退出程序
      $e.Cancel = $true; $script:Win.Hide()
    } catch {}
  })
  $script:KeyBox = $box
  $script:BalanceText = $bal
  $script:StatusText = $tip
  return $win
}

function Show-Settings {
  try {
    if ($null -eq $script:Win) { $script:Win = Build-SettingsWindow }
    $script:Win.Show()
    $script:Win.Activate()
    Log 'settings window shown'
    Update-BalanceText
  } catch {}
}

function Exit-App {
  $script:Exiting = $true
  try { Stop-Pet } catch {}
  try { if ($script:Tray) { $script:Tray.Visible = $false; $script:Tray.Dispose() } } catch {}
  try { $script:App.Shutdown() } catch {}
  [System.Environment]::Exit(0)
}

function Init-Tray {
  try {
    $script:Tray = New-Object System.Windows.Forms.NotifyIcon
    $script:Tray.Text = 'AI娘集中营（独立版）'
    try {
      $icoPath = ''
      if ($script:IconRoot) { $p = Join-Path $script:IconRoot 'mimo.png'; if (Test-Path -LiteralPath $p) { $icoPath = $p } }
      if ($icoPath) {
        $bmp = [System.Drawing.Image]::FromFile($icoPath)
        $script:Tray.Icon = [System.Drawing.Icon]::FromHandle($bmp.GetHicon())
      } else {
        $script:Tray.Icon = [System.Drawing.SystemIcons]::Application
      }
    } catch { $script:Tray.Icon = [System.Drawing.SystemIcons]::Application }
    $menu = New-Object System.Windows.Forms.ContextMenuStrip
    $i1 = $menu.Items.Add('打开设置')
    $i1.add_Click({ try { Show-Settings } catch {} })
    $i2 = $menu.Items.Add('全部开启')
    $i2.add_Click({
      try {
        foreach ($w in $script:Widgets) { $script:Settings.enabled[$w.id] = $true }
        Save-And-Apply
      } catch {}
    })
    $i3 = $menu.Items.Add('全部关闭')
    $i3.add_Click({
      try {
        foreach ($w in $script:Widgets) { $script:Settings.enabled[$w.id] = $false }
        Save-And-Apply
      } catch {}
    })
    $i4 = $menu.Items.Add('桌宠重新居中')
    $i4.add_Click({ try { $script:RecenterAt = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds(); Write-PetConfig | Out-Null } catch {} })
    [void]$menu.Items.Add((New-Object System.Windows.Forms.ToolStripSeparator))
    $i5 = $menu.Items.Add('退出')
    $i5.add_Click({ try { Exit-App } catch {} })
    $script:Tray.ContextMenuStrip = $menu
    $script:Tray.add_MouseDoubleClick({ try { Show-Settings } catch {} })
    $script:Tray.Visible = $true
  } catch {}
}

# ── 自检（不弹窗）：node 侧 CI 与手工排查都用它 ────────────────────────────
if ($SelfTest) {
  $now = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
  $info = [pscustomobject]@{
    nowBeijing = (Get-BeijingTime $now).ToString('yyyy-MM-dd HH:mm')
    isPeak = (Test-PeakTime $now)
    nextPeakChange = (Get-BeijingTime (Get-NextPeakChange $now)).ToString('yyyy-MM-dd HH:mm')
    widgets = @($script:Widgets | ForEach-Object { $_.id })
    widgetRoot = $script:WidgetRoot
    esportsRoot = $script:EsportsRoot
    iconRoot = $script:IconRoot
    petScript = (Test-Path -LiteralPath $script:PetScript)
    dataDir = $script:DataDir
  }
  Write-PetConfig | Out-Null
  $info | ConvertTo-Json -Depth 6
  exit 0
}

# ── 主流程 ──────────────────────────────────────────────────────────────────
$script:LastFetchAt = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
Log ('start: root=' + $script:Root)
Log ('assets: widgets=' + $script:WidgetRoot + ' esports=' + $script:EsportsRoot + ' icons=' + $script:IconRoot)
Write-PetConfig | Out-Null
Update-PeakNow
Write-PetConfig | Out-Null
Log ('pet-config written: ' + $script:PetConfigFile)
Start-BalanceFetch
Start-Pet
Log ('pet started: ' + (Test-PetAlive))
if (-not (Test-Path -LiteralPath $script:SettingsFile)) { Save-Settings; Log 'settings.json created (defaults)' }
Init-Tray
Log ('tray: ' + ($null -ne $script:Tray))

$script:Timer = New-Object System.Windows.Threading.DispatcherTimer
$script:Timer.Interval = [TimeSpan]::FromSeconds(2)
$script:Tick = 0
$script:Timer.add_Tick({
  try {
    $script:Tick++
    # 余额请求结果 + 每 60 秒刷新一次
    if (Complete-BalanceFetch) {
      Write-PetConfig | Out-Null
      Update-BalanceText
      $script:LastFetchAt = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
    }
    if (([DateTimeOffset]::UtcNow.ToUnixTimeSeconds() - [long]$script:LastFetchAt) -ge 60) {
      $script:LastFetchAt = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
      Start-BalanceFetch
    }
    # 桌宠看护（只在状态变化时写日志，避免刷屏）
    $alive = Test-PetAlive
    if (-not $alive) {
      Start-Pet
      if ($script:PetWasAlive -eq $true) { Log 'pet exited; restarting' }
      $script:PetWasAlive = $false
    } elseif ($script:PetWasAlive -ne $true) {
      $script:PetWasAlive = $true
      Log ('pet alive: pid=' + [string]$script:PetProc.Id)
    }
    # 峰谷剩余时间每秒都会变：窗口开着就刷新文字
    if ($script:Tick % 5 -eq 0) { Update-BalanceText }
  } catch {}
})
$script:Timer.Start()

if ($SmokeSeconds -gt 0) {
  $script:SmokeTimer = New-Object System.Windows.Threading.DispatcherTimer
  $script:SmokeTimer.Interval = [TimeSpan]::FromSeconds($SmokeSeconds)
  $script:SmokeTimer.add_Tick({ param($s, $e) try { $s.Stop(); $pets = @((Read-Json $script:PetConfigFile).pets); Log ('SMOKE ok: window=' + ($null -ne $script:Win) + ' visible=' + ($null -ne $script:Win -and $script:Win.IsVisible) + ' settings=' + (Test-Path -LiteralPath $script:SettingsFile) + ' petcfg=' + (Test-Path -LiteralPath $script:PetConfigFile) + ' pets=' + $pets.Count + ' balanceText=' + [string]$script:BalanceText.Text); Exit-App } catch { Log ('SMOKE fail: ' + $_.Exception.Message); Exit-App } })
  $script:SmokeTimer.Start()
}

$script:App.Add_Startup({ try { Show-Settings } catch {} })
[void]$script:App.Run()
