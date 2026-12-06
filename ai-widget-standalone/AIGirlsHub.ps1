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
$script:WallpaperRoot = First-Existing @(
  (Join-Path $script:Root 'wallpapers'),
  (Join-Path $script:Root '..\dsh-ai-widget-hub\assets\wallpapers')
)

# 壁纸文件：kind = 'ui'（设置界面背景，模糊+薄雾）或 'card'（桌宠信息卡片，磨砂）
function Wallpaper-File([string]$id, [string]$kind) {
  if (-not $script:WallpaperRoot -or -not $id) { return '' }
  if ($kind -eq 'card') {
    foreach ($ext in @('.jpg', '.png')) {
      $p = Join-Path $script:WallpaperRoot (Join-Path 'card' ($id + $ext))
      if (Test-Path -LiteralPath $p) { return $p }
    }
  } elseif ($kind -eq 'raw') {
    foreach ($ext in @('.jpg', '.png')) {
      $p = Join-Path $script:WallpaperRoot ($id + $ext)
      if (Test-Path -LiteralPath $p) { return $p }
    }
    foreach ($ext in @('.jpg', '.png')) {
      $p = Join-Path $script:WallpaperRoot (Join-Path 'ui' ($id + $ext))
      if (Test-Path -LiteralPath $p) { return $p }
    }
  } elseif ($kind -eq 'ui') {
    foreach ($ext in @('.jpg', '.png')) {
      $p = Join-Path $script:WallpaperRoot (Join-Path 'ui' ($id + $ext))
      if (Test-Path -LiteralPath $p) { return $p }
    }
    foreach ($ext in @('.jpg', '.png')) {
      $p = Join-Path $script:WallpaperRoot ($id + $ext)
      if (Test-Path -LiteralPath $p) { return $p }
    }
  }
  return ''
}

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
# 构建标记：升级后第一次启动会弹一次设置窗（让用户知道它起来了），之后就托盘常驻
$script:BuildTag = '0.1.2'

# API Key 加密（Windows DPAPI，CurrentUser）：settings.json 里不再出现明文 key
function Protect-Key([string]$plain) {
  try {
    if ([string]::IsNullOrEmpty($plain)) { return '' }
    Add-Type -AssemblyName System.Security -ErrorAction SilentlyContinue
    $raw = [System.Text.Encoding]::UTF8.GetBytes($plain)
    $enc = [System.Security.Cryptography.ProtectedData]::Protect($raw, $null, [System.Security.Cryptography.DataProtectionScope]::CurrentUser)
    return [Convert]::ToBase64String($enc)
  } catch { try { Log ('dpapi: 加密失败 ' + $_.Exception.Message) } catch {}; return '' }
}

function Unprotect-Key([string]$b64) {
  try {
    if ([string]::IsNullOrEmpty($b64)) { return '' }
    Add-Type -AssemblyName System.Security -ErrorAction SilentlyContinue
    $enc = [Convert]::FromBase64String($b64)
    $raw = [System.Security.Cryptography.ProtectedData]::Unprotect($enc, $null, [System.Security.Cryptography.DataProtectionScope]::CurrentUser)
    return [System.Text.Encoding]::UTF8.GetString($raw)
  } catch { return '' }
}

# ── 9 只 AI娘 ───────────────────────────────────────────────────────────────
# ── 语言 / Language ─────────────────────────────────────────────────────────
function Detect-DefaultLang {
  try {
    $n = [System.Globalization.CultureInfo]::InstalledUICulture.Name
    if ($n -match '^(zh-TW|zh-HK|zh-MO|zh-Hant)') { return 'zh-TW' }
    if ($n -match '^zh') { return 'zh-CN' }
    if ($n -match '^en') { return 'en' }
  } catch {}
  return 'zh-CN'
}

$script:Lang = Detect-DefaultLang
# Win11 上 DWM 亚克力不可用时，退到分层亚克力（建窗时定，改这个值要重建窗口）
$script:ForceLayered = $false
$script:Str = @{
  appTitle      = @{ 'zh-CN' = 'AI娘集中营 · 独立版'; 'zh-TW' = 'AI娘集中營 · 獨立版'; en = 'AI Girls Hub · Standalone' }
  winTitle      = @{ 'zh-CN' = 'AI娘集中营 · 设置（独立版）'; 'zh-TW' = 'AI娘集中營 · 設定（獨立版）'; en = 'AI Girls Hub · Settings (Standalone)' }
  subtitle      = @{ 'zh-CN' = '9 只 AI娘桌宠，各自开关。余额与峰谷来自 DeepSeek 官方接口，需要填写 API Key。';
                     'zh-TW' = '9 隻 AI娘桌寵，各自開關。餘額與峰谷來自 DeepSeek 官方介面，需要填寫 API Key。';
                     en = 'Nine desktop pets, each with its own switch. Balance and peak hours come from the official DeepSeek API and need an API key.' }
    apiKey        = @{ 'zh-CN' = 'API Key'; 'zh-TW' = 'API Key'; en = 'API Key' }
  glassMode     = @{ 'zh-CN' = '液态玻璃'; 'zh-TW' = '液態玻璃'; en = 'Liquid glass' }
  openOnStart   = @{ 'zh-CN' = '启动打开设置'; 'zh-TW' = '啟動開啟設定'; en = 'Open on start' }
  openOnStartHint = @{ 'zh-CN' = '关掉时只驻留托盘，点托盘再打开（省内存）'; 'zh-TW' = '關掉時只駐留托盤，點托盤再開啟（省記憶體）'; en = 'Off = tray only; open from the tray (saves RAM)' }
  alertTemp     = @{ 'zh-CN' = '温度提示'; 'zh-TW' = '溫度提示'; en = 'Temp alert' }
  alertTempHint = @{ 'zh-CN' = '超过这个温度让桌宠提醒（只在性能监控开着时生效）'; 'zh-TW' = '超過這個溫度讓桌寵提醒（只在效能監控開著時生效）'; en = 'Pet warns above this temp (only while the monitor window is open)' }
  uiBgTransparent = @{ 'zh-CN' = '透明（直接看到后面）'; 'zh-TW' = '透明（直接看到後面）'; en = 'Transparent' }
  uiBgBlack     = @{ 'zh-CN' = '纯黑'; 'zh-TW' = '純黑'; en = 'Black' }
  uiBgWhite     = @{ 'zh-CN' = '纯白'; 'zh-TW' = '純白'; en = 'White' }
  reportDir     = @{ 'zh-CN' = '报告目录'; 'zh-TW' = '報告目錄'; en = 'Report folder' }
  reportPick    = @{ 'zh-CN' = '选择…'; 'zh-TW' = '選擇…'; en = 'Browse…' }
  reportReset   = @{ 'zh-CN' = '默认'; 'zh-TW' = '預設'; en = 'Default' }
  reportTip     = @{ 'zh-CN' = '性能监控「开始记录」结束后的 HTML 报告存到这里'; 'zh-TW' = '效能監控「開始記錄」結束後的 HTML 報告存到這裡'; en = 'Where performance reports are saved' }
  glassHint     = @{ 'zh-CN' = '卡片半透明磨砂，背景壁纸透出来'; 'zh-TW' = '卡片半透明磨砂，背景桌布透出來'; en = 'Frosted translucent cards over the wallpaper' }
  langLabel     = @{ 'zh-CN' = '语言'; 'zh-TW' = '語言'; en = 'Language' }
  saveTest      = @{ 'zh-CN' = '保存并测试'; 'zh-TW' = '儲存並測試'; en = 'Save & test' }
  refreshBal    = @{ 'zh-CN' = '刷新余额'; 'zh-TW' = '重新整理餘額'; en = 'Refresh' }
  allOn         = @{ 'zh-CN' = '全部开启'; 'zh-TW' = '全部開啟'; en = 'Enable all' }
  allOff        = @{ 'zh-CN' = '全部关闭'; 'zh-TW' = '全部關閉'; en = 'Disable all' }
  recenter      = @{ 'zh-CN' = '桌宠重新居中'; 'zh-TW' = '桌寵重新置中'; en = 'Re-center pets' }
  quit          = @{ 'zh-CN' = '退出程序'; 'zh-TW' = '結束程式'; en = 'Quit' }
  balance       = @{ 'zh-CN' = '余额 '; 'zh-TW' = '餘額 '; en = 'Balance ' }
  balanceNone   = @{ 'zh-CN' = '余额 —'; 'zh-TW' = '餘額 —'; en = 'Balance —' }
  loading       = @{ 'zh-CN' = '正在查询余额…'; 'zh-TW' = '正在查詢餘額…'; en = 'Fetching balance…' }
  peak          = @{ 'zh-CN' = '峰时'; 'zh-TW' = '峰時'; en = 'peak' }
  valley        = @{ 'zh-CN' = '谷时'; 'zh-TW' = '谷時'; en = 'off-peak' }
  remaining     = @{ 'zh-CN' = ' · 剩余 '; 'zh-TW' = ' · 剩餘 '; en = ' · left ' }
  hours         = @{ 'zh-CN' = ' 小时 '; 'zh-TW' = ' 小時 '; en = ' h ' }
  minutes       = @{ 'zh-CN' = ' 分'; 'zh-TW' = ' 分'; en = ' m' }
  seconds       = @{ 'zh-CN' = ' 秒'; 'zh-TW' = ' 秒'; en = ' s' }
  noKey         = @{ 'zh-CN' = '未填写 API Key'; 'zh-TW' = '未填寫 API Key'; en = 'API key not set' }
  fetchTimeout  = @{ 'zh-CN' = '余额请求超时（网络或代理问题）'; 'zh-TW' = '餘額請求逾時（網路或代理問題）'; en = 'Balance request timed out (network or proxy)' }
  badKey        = @{ 'zh-CN' = 'API Key 无效或已过期：'; 'zh-TW' = 'API Key 無效或已過期：'; en = 'Invalid or expired API key: ' }
  httpError     = @{ 'zh-CN' = 'HTTP '; 'zh-TW' = 'HTTP '; en = 'HTTP ' }
  noBalance     = @{ 'zh-CN' = '接口未返回余额'; 'zh-TW' = '介面未回傳餘額'; en = 'The API returned no balance' }
  noResponse    = @{ 'zh-CN' = '请求没有返回'; 'zh-TW' = '請求沒有回應'; en = 'No response' }
  badFormat     = @{ 'zh-CN' = '返回格式异常'; 'zh-TW' = '回傳格式異常'; en = 'Unexpected response format' }
  twoForms      = @{ 'zh-CN' = ' · 双形态'; 'zh-TW' = ' · 雙形態'; en = ' · dual form' }
  switchOn      = @{ 'zh-CN' = '开'; 'zh-TW' = '開'; en = 'ON' }
  switchOff     = @{ 'zh-CN' = '关'; 'zh-TW' = '關'; en = 'OFF' }
  trayTip       = @{ 'zh-CN' = 'AI娘集中营（独立版）'; 'zh-TW' = 'AI娘集中營（獨立版）'; en = 'AI Girls Hub (Standalone)' }
  startBalloon  = @{ 'zh-CN' = '已启动：桌宠在桌面上，双击托盘图标打开设置（右键可退出）'; 'zh-TW' = '已啟動：桌寵在桌面上，雙擊托盤圖示開啟設定（右鍵可退出）'; en = 'Running: pet is on your desktop. Double-click the tray icon for settings.' }
  trayOpen      = @{ 'zh-CN' = '打开设置'; 'zh-TW' = '開啟設定'; en = 'Settings' }
  bottomTip     = @{ 'zh-CN' = '提示：桌宠在主屏幕上，拖动可移动；点击桌宠上的菜单按钮可切换形态、开电竞模式、调音效与碎碎念。关闭本窗口不会退出程序，程序在托盘里。';
                     'zh-TW' = '提示：桌寵在主螢幕上，拖曳可移動；點擊桌寵上的選單按鈕可切換形態、開電競模式、調音效與碎念。關閉本視窗不會結束程式，程式在系統匣裡。';
                     en = 'Tip: pets live on the desktop — drag to move, use the menu button on a pet to switch form, enable game mode, adjust sound and chatter. Closing this window keeps the app running in the tray.' }
  keyTip        = @{ 'zh-CN' = 'DeepSeek 开放平台 API Key（sk-…），只保存在本机 settings.json';
                     'zh-TW' = 'DeepSeek 開放平台 API Key（sk-…），只儲存在本機 settings.json';
                     en = 'DeepSeek platform API key (sk-…); stored only in the local settings.json' }
  langHint      = @{ 'zh-CN' = '切换语言后桌宠会重启一次'; 'zh-TW' = '切換語言後桌寵會重新啟動一次'; en = 'Changing language restarts the pets once' }
  err          = @{ 'zh-CN' = '错误'; 'zh-TW' = '錯誤'; en = 'Error' }
  uiBg         = @{ 'zh-CN' = '界面背景'; 'zh-TW' = '介面背景'; en = 'Wallpaper' }
  uiBgNone     = @{ 'zh-CN' = '无'; 'zh-TW' = '無'; en = 'None' }
  cardBg       = @{ 'zh-CN' = '背景'; 'zh-TW' = '背景'; en = 'BG' }
  setAsBg      = @{ 'zh-CN' = '设为背景'; 'zh-TW' = '設為背景'; en = 'Set as BG' }
  soundPick    = @{ 'zh-CN' = '音效片段'; 'zh-TW' = '音效片段'; en = 'Sound clip' }
  groupBg      = @{ 'zh-CN' = '大合照（普通风格）'; 'zh-TW' = '大合照（普通風格）'; en = 'Group photo (normal)' }
  bgNone       = @{ 'zh-CN' = '无'; 'zh-TW' = '無'; en = 'None' }
  bgAuto       = @{ 'zh-CN' = '专属'; 'zh-TW' = '專屬'; en = 'Own' }
  bgUi         = @{ 'zh-CN' = '跟随界面'; 'zh-TW' = '跟隨介面'; en = 'With UI' }
  lparen        = @{ 'zh-CN' = '（'; 'zh-TW' = '（'; en = ' (' }
  rparen        = @{ 'zh-CN' = '）'; 'zh-TW' = '）'; en = ')' }
}

function T([string]$key) {
  try {
    $m = $script:Str[$key]
    if ($m) {
      if ($m.ContainsKey($script:Lang)) { return [string]$m[$script:Lang] }
      if ($m.ContainsKey('zh-CN')) { return [string]$m['zh-CN'] }
    }
  } catch {}
  return $key
}

$script:Widgets = @(
  @{ id = 'neko';     name = 'Gemini娘';   accent = '#8e75f0'; img1 = 'neko1.png';   style = '银灰笔记风 · 双形态' },
  @{ id = 'kimi';     name = 'Kimi娘';     accent = '#9aa7b5'; img1 = 'kimi1.png';   style = '月白镜面 · 双形态' },
  @{ id = 'glm';      name = 'GLM娘';      accent = '#6b6b6b'; img1 = 'glm1.png';    style = '纯黑镜面 · 双形态' },
  @{ id = 'qwen';     name = '千问娘';     accent = '#7cc8f0'; img1 = 'qwen1.png';   style = '清透水色 · 双形态' },
  @{ id = 'grok';     name = 'Grok娘';     accent = '#d4af37'; img1 = 'grok1.png';   style = '金色 · 双形态' },
  @{ id = 'whale';    name = 'DeepSeek娘'; accent = '#4d6bfe'; img1 = 'DSniang1.png'; style = '深蓝鲸鱼 · 双形态' },
  @{ id = 'xiaoke';   name = 'Claude娘';   accent = '#d97757'; img1 = 'xiaoke1.png'; style = '珊瑚橙 · 双形态' },
  @{ id = 'gptniang'; name = 'GPT娘';      accent = '#10a37f'; img1 = 'gptniang1.png'; style = '森林绿 · 双形态' },
  @{ id = 'mimo';     name = 'MIMO娘';     accent = '#ff6a00'; img1 = 'mimo1.png';   style = '亮橙 · 双形态' }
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

# 每只 AI娘的信息卡片背景：none / auto（自己的专属）/ ui（跟随界面背景）
function New-BgMap([string]$mode) {
  $m = [ordered]@{}
  foreach ($w in $script:Widgets) { $m[$w.id] = $mode }
  return $m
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
    lang = (Detect-DefaultLang)
    uiBackground = 'mimo'
    glass = $true
    # 启动时是否直接弹出设置窗；默认只驻留托盘（设置窗很重，打开才建、关掉就释放）
    openOnStart = $false
    # 温度提示阈值（性能监控里超过就让桌宠提醒）
    alertCpu = 85
    alertGpu = 85
    reportDir = ''
    bg = (New-BgMap 'auto')
  }
}

function Load-Settings() {
  $s = Read-Json $script:SettingsFile
  $def = Default-Settings
  if (-not $s) { return $def }
  try {
    # API Key：优先读 DPAPI 密文；兼容旧版明文并当场迁移（下次 Save-Settings 就只剩密文）
    $encK = ''
    try { $encK = [string]$s.apiKeyEnc } catch {}
    if ($encK) {
      $plainK = Unprotect-Key $encK
      if ($plainK) { $def.apiKey = $plainK }
      else { Log 'apiKey: DPAPI 解密失败（换了用户或机器），需要重新填写' }
    } elseif ($s.apiKey) {
      # 老版本可能把掩码存进了配置（sk-••••••f216），这种值一律丢掉，让用户重新填
      $k0 = [string]$s.apiKey
      if ($k0 -and $k0 -notmatch '•') { $def.apiKey = $k0; $script:KeyNeedsMigrate = $true }
    }
    if ($s.lastRunVersion) { $def | Add-Member -NotePropertyName lastRunVersion -NotePropertyValue ([string]$s.lastRunVersion) -Force }
    if ($s.enabled) {
      foreach ($w in $script:Widgets) {
        $v = $s.enabled.($w.id)
        if ($null -ne $v) { $def.enabled[$w.id] = [bool]$v }
      }
    }
    if ($null -ne $s.autoStartPet) { $def.autoStartPet = [bool]$s.autoStartPet }
    if ($s.lang -and @('zh-CN', 'zh-TW', 'en') -contains [string]$s.lang) {
      $def.lang = [string]$s.lang
      $script:Lang = [string]$s.lang
    }
    if ($s.uiBackground) { $def.uiBackground = [string]$s.uiBackground }
    if ($null -ne $s.glass) { $def.glass = [bool]$s.glass }
    if ($null -ne $s.openOnStart) { $def.openOnStart = [bool]$s.openOnStart }
    if ($null -ne $s.alertCpu) { $def.alertCpu = [int]$s.alertCpu }
    if ($null -ne $s.alertGpu) { $def.alertGpu = [int]$s.alertGpu }
    if ($null -ne $s.reportDir) { $def.reportDir = [string]$s.reportDir }
    # v3：改回清晰壁纸 + 模块玻璃；老配置一次性迁到 MIMO
    try { if ([int]$s.version -lt 5) { $def.uiBackground = 'mimo' } } catch {}
    if ($s.bg) {
      foreach ($w in $script:Widgets) {
        try {
          $v = [string]$s.bg.($w.id)
          if ($v -and @('none', 'auto', 'ui') -contains $v) { $def.bg[$w.id] = $v }
        } catch {}
      }
    }
  } catch {}
  return $def
}

$script:Settings = Load-Settings
# 是不是"升级后第一次启动"（要在 Save-Settings 把版本写回去之前判断）
$script:WasUpgrade = ([string]$script:Settings.lastRunVersion) -ne $script:BuildTag

function Save-Settings() {
  $enabled = @{}
  foreach ($w in $script:Widgets) { $enabled[$w.id] = [bool]$script:Settings.enabled[$w.id] }
  $bg = [ordered]@{}
  foreach ($w in $script:Widgets) {
    $v = 'auto'
    try { $v = [string]$script:Settings.bg[$w.id] } catch {}
    if (@('none', 'auto', 'ui') -notcontains $v) { $v = 'auto' }
    $bg[$w.id] = $v
  }
  $obj = [pscustomobject]@{ version = 9; apiKeyEnc = (Protect-Key ([string]$script:Settings.apiKey)); enabled = $enabled; autoStartPet = [bool]$script:Settings.autoStartPet; lang = [string]$script:Lang; uiBackground = [string]$script:Settings.uiBackground; glass = [bool]$script:Settings.glass; openOnStart = [bool]$script:Settings.openOnStart; alertCpu = [int]$script:Settings.alertCpu; alertGpu = [int]$script:Settings.alertGpu; lastRunVersion = [string]$script:BuildTag; reportDir = [string]$script:Settings.reportDir; bg = $bg }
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
  if ($code -eq 401) { return @{ ok = $false; kind = '401'; msg = $msg } }
  if ($code -gt 0) { return @{ ok = $false; kind = 'http'; code = $code; msg = $msg } }
  return @{ ok = $false; kind = 'net'; msg = $msg }
}
$infos = @($r.balance_infos)
$pick = $null
foreach ($i in $infos) { if ([string]$i.currency -eq 'CNY') { $pick = $i; break } }
if ($null -eq $pick -and $infos.Count -gt 0) { $pick = $infos[0] }
if ($null -eq $pick) { return @{ ok = $false; kind = 'nobal' } }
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
      $script:Balance.error = (T 'noKey')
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
      $script:Balance.error = (T 'fetchTimeout')
      return $false
    }
    if (-not $script:FetchHandle -or -not $script:FetchHandle.IsCompleted) { return $false }
    $out = $null
    try { $out = $script:FetchPs.EndInvoke($script:FetchHandle) } catch { $out = $null }
    $script:FetchHandle = $null
    $script:Balance.loading = $false
    if ($null -eq $out -or $out.Count -eq 0) {
      $script:Balance.ok = $false
      $script:Balance.error = (T 'noResponse')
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
        $kind = [string]$res['kind']
        $msg = [string]$res['msg']
        if ($kind -eq '401') { $script:Balance.error = (T 'badKey') + $msg }
        elseif ($kind -eq 'http') { $script:Balance.error = (T 'httpError') + [string]$res['code'] + '：' + $msg }
        elseif ($kind -eq 'nobal') { $script:Balance.error = (T 'noBalance') }
        elseif ($kind -eq 'net') { $script:Balance.error = $msg }
        else { $script:Balance.error = (T 'badFormat') }
      }
    } else {
      $script:Balance.ok = $false
      $script:Balance.error = (T 'badFormat')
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
  $txt = (T 'valley')
  if ($script:Balance.isPeak) { $txt = (T 'peak') }
  if (-not $script:Balance.peakAt -or $script:Balance.peakAt -le 0) { return $txt + (T 'remaining') + '—' }
  $remain = [long]($script:Balance.peakAt - [DateTimeOffset]::UtcNow.ToUnixTimeSeconds())
  if ($remain -lt 0) { $remain = 0 }
  $h = [int][math]::Floor($remain / 3600)
  $m = [int][math]::Floor(($remain % 3600) / 60)
  if ($h -gt 0) { return $txt + (T 'remaining') + $h + (T 'hours') + $m + (T 'minutes') }
  if ($m -gt 0) { return $txt + (T 'remaining') + $m + (T 'minutes') }
  return $txt + (T 'remaining') + $remain + (T 'seconds')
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

# 该 AI娘信息卡片使用的背景图路径（'' = 用默认奶白卡片）
function Get-PetBgPath([string]$id) {
  try {
    $mode = 'auto'
    try { $mode = [string]$script:Settings.bg[$id] } catch {}
    if ($mode -eq 'none') { return '' }
    if ($mode -eq 'ui') {
      $ui = [string]$script:Settings.uiBackground
      if ($ui -and $ui -ne 'none') { return (Wallpaper-File $ui 'card') }
      return ''
    }
    return (Wallpaper-File $id 'card')
  } catch { return '' }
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
        bg = ''
        reportDir = [string]$script:Settings.reportDir
        alert = @{ cpu = [int]$script:Settings.alertCpu; gpu = [int]$script:Settings.alertGpu }
        data = $data
      }
      [void]$pets.Add($pet)
    }
    $cfg = [ordered]@{ pets = @($pets); recenterAt = [long]$script:RecenterAt; lang = [string]$script:Lang }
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
      $tg.Content = (T 'switchOn')
      $tg.Background = New-Brush '#16a34a' 1
      $tg.Foreground = [System.Windows.Media.Brushes]::White
    } else {
      $tg.Content = (T 'switchOff')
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
  Sync-CardToggles
  Update-BalanceText
}

# 把设置里的开关状态同步到窗口上的 9 个开关（托盘/全部开启等入口调用后不会显示旧状态）
function Sync-CardToggles {
  try {
    foreach ($w in $script:Widgets) {
      $tg = $script:CardToggles[$w.id]
      if ($tg) { Update-Switch $tg ([bool]$script:Settings.enabled[$w.id]) }
    }
  } catch {}
}

function Update-BalanceText {
  try {
    if (-not $script:BalanceText) { return }
    if ($script:Balance.loading) { $script:BalanceText.Text = (T 'loading'); return }
    if ($script:Balance.ok) {
      $script:BalanceText.Text = (T 'balance') + (Format-Money $script:Balance.balance $script:Balance.currency) + '　' + (Peak-Text)
    } else {
      $script:BalanceText.Text = (T 'balanceNone') + '　' + (Peak-Text) + (T 'lparen') + $script:Balance.error + (T 'rparen')
      if ($script:LastLoggedError -ne $script:Balance.error) {
        $script:LastLoggedError = $script:Balance.error
        Log ('balance error: ' + $script:Balance.error)
      }
    }
  } catch {}
}

# 圆角药丸按钮（插件版那种）：玻璃质感、圆角、悬停变亮
# ── 真·实时模糊（DWM 亚克力）：窗口客户区透明，系统把背后的桌面/窗口实时模糊 ──
if (-not ('AiGirlsAcrylic' -as [type])) {
  Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

public class AiGirlsAcrylic
{
    [StructLayout(LayoutKind.Sequential)]
    public struct AccentPolicy
    {
        public int AccentState;
        public int AccentFlags;
        public int GradientColor;
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct WindowCompositionAttributeData
    {
        public int Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    [DllImport("user32.dll")]
    private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

    public static bool SetAccent(IntPtr hwnd, int state, int gradientColor)
    {
        var policy = new AccentPolicy();
        policy.AccentState = state;
        policy.AccentFlags = 2;
        policy.GradientColor = gradientColor;
        int size = Marshal.SizeOf(policy);
        IntPtr ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(policy, ptr, false);
            var data = new WindowCompositionAttributeData();
            data.Attribute = 19; // WCA_ACCENT_POLICY
            data.Data = ptr;
            data.SizeOfData = size;
            return SetWindowCompositionAttribute(hwnd, ref data) != 0;
        }
        finally { Marshal.FreeHGlobal(ptr); }
    }
}
'@
}

# DWM：把整个客户区变成玻璃，并探测合成是否可用
if (-not ('AiGirlsDwm' -as [type])) {
  Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public class AiGirlsDwm
{
    [StructLayout(LayoutKind.Sequential)]
    public struct MARGINS { public int Left, Right, Top, Bottom; }

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS m);

    [DllImport("dwmapi.dll")]
    private static extern int DwmIsCompositionEnabled(out bool enabled);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    // Win11 22H2+: DWMWA_SYSTEMBACKDROP_TYPE(38)
    //   2 = Mica, 3 = Acrylic(Transient), 4 = Tabbed
    public static int SetBackdrop(IntPtr hwnd, int kind)
    {
        try { int v = kind; return DwmSetWindowAttribute(hwnd, 38, ref v, 4); } catch { return -1; }
    }

    // Win11 21H2/22H2 旧版 Mica 属性（1029），SYSTEMBACKDROP_TYPE 不支持时兜底
    public static int SetMicaLegacy(IntPtr hwnd)
    {
        try { int v = 1; return DwmSetWindowAttribute(hwnd, 1029, ref v, 4); } catch { return -1; }
    }

    // DWMWA_WINDOW_CORNER_PREFERENCE(33): 2 = round
    public static int SetRounded(IntPtr hwnd)
    {
        try { int v = 2; return DwmSetWindowAttribute(hwnd, 33, ref v, 4); } catch { return -1; }
    }

    public static bool Extend(IntPtr hwnd)
    {
        try
        {
            var m = new MARGINS();
            m.Left = -1; m.Right = -1; m.Top = -1; m.Bottom = -1;
            return DwmExtendFrameIntoClientArea(hwnd, ref m) == 0;
        }
        catch { return false; }
    }

    public static bool CompositionOn()
    {
        try { bool on; DwmIsCompositionEnabled(out on); return on; } catch { return false; }
    }
}
'@
}

# 开启/关闭窗口背后的实时模糊（gradientColor = 0xAABBGGRR）
function Set-WindowBlur([IntPtr]$hwnd, [bool]$on) {
  try {
    if ($hwnd -eq [IntPtr]::Zero) { return }
    if ($on) {
      # 3 = ACCENT_ENABLE_BLURBEHIND, 4 = ACRYLICBLURBEHIND（Win10 1803+ / Win11 均可）
      $ok = [AiGirlsAcrylic]::SetAccent($hwnd, 4, [int]0x66FFFFFF)
      if (-not $ok) { [void][AiGirlsAcrylic]::SetAccent($hwnd, 3, [int]0x66FFFFFF) }
    } else {
      [void][AiGirlsAcrylic]::SetAccent($hwnd, 0, 0)
    }
  } catch {}
}

# API Key 遮罩：sk-••••••••1234（聚焦时显示原文，失焦自动遮回去）
function Mask-Key([string]$k) {
  if ([string]::IsNullOrEmpty($k)) { return '' }
  if ($k.Length -le 10) { return ('•' * $k.Length) }
  return $k.Substring(0, 3) + ('•' * 10) + $k.Substring($k.Length - 4)
}

function New-PillButton([string]$text, [string]$fg = '#2a2140', [double]$bgA = 0.74) {
  $b = New-Object System.Windows.Controls.Button
  $b.Content = $text
  $b.Foreground = New-Brush $fg 1
  $b.Background = New-Brush '#ffffff' $bgA
  $b.BorderBrush = New-Brush '#ffffff' 0.95
  $b.BorderThickness = New-Object System.Windows.Thickness(1)
  $b.Padding = New-Object System.Windows.Thickness(16, 5, 16, 5)
  $b.FontSize = 12
  $b.Cursor = [System.Windows.Input.Cursors]::Hand
  $xaml = '<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button"><Border x:Name="bd" CornerRadius="14" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" Padding="{TemplateBinding Padding}"><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="bd" Property="Opacity" Value="0.84"/></Trigger><Trigger Property="IsPressed" Value="True"><Setter TargetName="bd" Property="Opacity" Value="0.66"/></Trigger><Trigger Property="IsEnabled" Value="False"><Setter TargetName="bd" Property="Opacity" Value="0.5"/></Trigger></ControlTemplate.Triggers></ControlTemplate>'
  $b.Template = [System.Windows.Markup.XamlReader]::Parse($xaml)
  return $b
}

# 液态玻璃面板登记表：背景切换时统一刷新
$script:GlassPanels = New-Object System.Collections.ArrayList

# 用当前背景的模糊版做玻璃面板底：真的半透明磨砂（不是白色实心）
function New-GlassBrush([double]$alpha = 0.92) {
  try {
    $ui = [string]$script:Settings.uiBackground
    if (-not $ui -or $ui -eq 'none') { return $null }
    $path = Wallpaper-File $ui 'ui'
    if (-not $path) { return $null }
    $bmp = New-Object System.Windows.Media.Imaging.BitmapImage
    $bmp.BeginInit()
    $bmp.CacheOption = [System.Windows.Media.Imaging.BitmapCacheOption]::OnLoad
    $bmp.UriSource = (New-Object System.Uri($path))
    $bmp.EndInit()
    $iw = [double]$script:BlurBmp.PixelWidth
    $ih = [double]$script:BlurBmp.PixelHeight
    if ($iw -le 0 -or $ih -le 0) { return $null }
    $br = New-Object System.Windows.Media.ImageBrush
    $br.ImageSource = $script:BlurBmp
    $br.Stretch = [System.Windows.Media.Stretch]::Fill
    $br.TileMode = [System.Windows.Media.TileMode]::None
    $br.ViewboxUnits = [System.Windows.Media.BrushMappingMode]::RelativeToBoundingBox
    $br.Viewbox = New-Object System.Windows.Rect(($pt.X / $iw), ($pt.Y / $ih), ($w / $iw), ($h / $ih))
    $br.ViewportUnits = [System.Windows.Media.BrushMappingMode]::Absolute
    $br.Viewport = New-Object System.Windows.Rect(0, 0, $w, $h)
    return $br
  } catch { Log ('backdrop err: ' + $_.Exception.Message); return $null }
}

# 液态玻璃开关（设置里可切，默认开）
function Glass-On {
  try { return [bool]$script:Settings.glass } catch { return $true }
}

# 给一个 Border 穿上液态玻璃（半透明磨砂 + 高光描边 + 顶部反光）
# 关掉液态玻璃时退回实心白卡片，保证清晰可读
function Use-Glass($border, [double]$alpha = 0.92) {
  try {
    if (Glass-On) {
      # 背景先给个占位，真正的内容是"面板背后那块被模糊的背景"（布局好之后再算 Viewport）
      $border.Background = New-Brush '#ffffff' 0.22
      # 高光：细白边 + 顶部一道更亮的线
      $border.BorderBrush = New-Brush '#ffffff' 0.88
      $border.BorderThickness = New-Object System.Windows.Thickness(1)
      try { $border.CornerRadius = New-Object System.Windows.CornerRadius(20) } catch {}
    } else {
      $border.Background = New-Brush '#ffffff' 0.96
      $border.BorderBrush = New-Brush '#d7dce6' 1
      $border.BorderThickness = New-Object System.Windows.Thickness(1)
    }
    if (-not $script:GlassPanels.Contains($border)) { [void]$script:GlassPanels.Add($border) }
    $border.Tag = 'glass'
  } catch {}
}

# 背景变化时，把所有玻璃面板换成新背景的模糊版
# 取面板背后那一块模糊背景：Viewport 用面板在窗口里的绝对位置，
# 面板大小/位置一变就重取一次 —— 这就是网页里的 backdrop-filter: blur()
function Get-PanelBackdrop($panel) {
  try {
    if (-not $script:BlurBmp) { return $null }
    # 简单可靠：整张模糊图铺满模块（UniformToFill 取中心裁切），看起来就是一块磨砂玻璃
    $br = New-Object System.Windows.Media.ImageBrush
    $br.ImageSource = $script:BlurBmp
    $br.Stretch = [System.Windows.Media.Stretch]::UniformToFill
    $br.TileMode = [System.Windows.Media.TileMode]::None
    return $br
  } catch { return $null }
}

function Refresh-GlassPanels {
  try {
    $on = Glass-On
    $acry = $false
    try { $acry = [bool]$script:AcrylicOn } catch {}
    # 模糊底图只渲一次（模块用 UniformToFill 铺，不依赖尺寸），改窗口大小时不再重渲
    foreach ($p in $script:GlassPanels) {
      if ($null -eq $p) { continue }
      $ubg = 'none'
      try { $ubg = [string]$script:Settings.uiBackground } catch {}
      if ($on -and ($ubg -eq 'black')) {
        # 纯黑底：白玻璃卡片，字才看得清
        $p.Background = New-Brush '#ffffff' 0.86
        $p.BorderBrush = New-Brush '#ffffff' 0.30
      } elseif ($on -and ($ubg -eq 'white')) {
        $p.Background = New-Brush '#ffffff' 0.78
        $p.BorderBrush = New-Brush '#c9d2df' 0.95
      } elseif ($on -and ($ubg -eq 'none') -and $acry) {
        # Win11 vibrancy：后面是 DWM 实时磨砂，面板只要一层很薄的白色玻璃
        $p.Background = New-Brush '#ffffff' 0.22
        $p.BorderBrush = New-Brush '#ffffff' 0.75
      } elseif ($on -and ($ubg -eq 'none')) {
        # Win10：真透明到桌面，面板用磨砂白保证可读
        $p.Background = New-Brush '#ffffff' 0.46
        $p.BorderBrush = New-Brush '#ffffff' 0.92
      } elseif ($on -and $acry) {
        $p.Background = New-Brush '#ffffff' 0.20
        $p.BorderBrush = New-Brush '#ffffff' 0.72
      } elseif ($on) {
        $bd = Get-PanelBackdrop $p
        if ($bd) { $p.Background = $bd } else { $p.Background = New-Brush '#ffffff' 0.62 }
        $p.BorderBrush = New-Brush '#ffffff' 0.88
      } else {
        $p.Background = New-Brush '#ffffff' 0.96
        $p.BorderBrush = New-Brush '#d7dce6' 1
      }
    }
    try { if ($script:ScrimRect) { $script:ScrimRect.Visibility = [System.Windows.Visibility]::Collapsed } } catch {}
  } catch {}
}

# 报告目录的显示文本：设置过就显示设置值，否则显示默认位置
function Get-ReportDir {
  try {
    $d = [string]$script:Settings.reportDir
    if ($d) { return $d }
  } catch {}
  try { return (Join-Path (Split-Path -Parent $script:PetConfigFile) 'reports') } catch {}
  return (Join-Path $env:LOCALAPPDATA 'AI娘集中营eports')
}

function Update-ReportPathBox {
  try { if ($script:ReportPathBox) { $script:ReportPathBox.Text = (Get-ReportDir) } } catch {}
}

function Build-Card($w) {
  $border = New-Object System.Windows.Controls.Border
  $border.Width = 392
  $border.Height = 92
  $border.Margin = New-Object System.Windows.Thickness(0, 0, 12, 12)
  $border.CornerRadius = New-Object System.Windows.CornerRadius(14)
  # 液态玻璃：半透明白 + 高光描边 + 柔和投影
  $border.Background = New-Brush '#ffffff' 0.70
  Use-Glass $border 0.93
  $border.BorderThickness = New-Object System.Windows.Thickness(1)
  $border.BorderBrush = New-Brush '#ffffff' 0.9
  $border.Padding = New-Object System.Windows.Thickness(10)
  try {
    $shadow = New-Object System.Windows.Media.Effects.DropShadowEffect
    $shadow.BlurRadius = 16; $shadow.ShadowDepth = 2; $shadow.Opacity = 0.12; $shadow.Color = [System.Windows.Media.Color]::FromArgb(255, 70, 90, 140)
    $border.Effect = $shadow
  } catch {}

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
  $subTxt = 'v' + (Get-WidgetVersion $w.id)
  try { if ($w.style) { $subTxt = $subTxt + ' · ' + [string]$w.style } } catch {}
  $ver = New-Text $subTxt 11 '#6a7486'
  [void]$stack.Children.Add($name)
  [void]$stack.Children.Add($ver)
  [System.Windows.Controls.Grid]::SetColumn($stack, 1)
  [void]$grid.Children.Add($stack)

  $tg = New-Object System.Windows.Controls.Primitives.ToggleButton
  $tgXaml = '<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="ToggleButton"><Border x:Name="bd" CornerRadius="13" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" Padding="{TemplateBinding Padding}"><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="bd" Property="Opacity" Value="0.85"/></Trigger><Trigger Property="IsPressed" Value="True"><Setter TargetName="bd" Property="Opacity" Value="0.7"/></Trigger></ControlTemplate.Triggers></ControlTemplate>'
  try { $tg.Template = [System.Windows.Markup.XamlReader]::Parse($tgXaml) } catch {}
  $tg.BorderThickness = New-Object System.Windows.Thickness(1)
  $tg.BorderBrush = New-Brush '#ffffff' 0.9
  $tg.Width = 52; $tg.Height = 26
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
      $wid = [string]$sender.Tag
      $script:Settings.enabled[$wid] = $on
      Update-Switch $sender $on
      Save-And-Apply
      $e.Handled = $true
    } catch {}
  })
  $tg.Tag = $id
  $script:CardToggles[$id] = $tg
  # 右侧：设为背景（药丸按钮）+ 开关
  $rightCol = New-Object System.Windows.Controls.StackPanel
  $rightCol.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
  $rightCol.HorizontalAlignment = [System.Windows.HorizontalAlignment]::Right
  $setBg = New-PillButton (T 'setAsBg') '#2a2140' 0.72
  $setBg.FontSize = 11
  $setBg.Padding = New-Object System.Windows.Thickness(10, 4, 10, 4)
  $setBg.Margin = New-Object System.Windows.Thickness(0, 0, 0, 6)
  $setBg.Tag = $id
  $setBg.add_Click({
    param($sender, $e)
    try {
      $wid2 = [string]$sender.Tag
      $script:Settings.uiBackground = $wid2
      Save-And-Apply
      Update-UiBackground
      if ($script:UiBgBox) {
        try {
          $codes2 = @($script:UiBgBox.Tag)
          for ($qi = 0; $qi -lt $codes2.Count; $qi++) { if ($codes2[$qi] -eq $wid2) { $script:UiBgBusy = $true; $script:UiBgBox.SelectedIndex = $qi; $script:UiBgBusy = $false; break } }
        } catch {}
      }
      $e.Handled = $true
    } catch {}
  })
  [void]$rightCol.Children.Add($setBg)
  [void]$rightCol.Children.Add($tg)
  [System.Windows.Controls.Grid]::SetColumn($rightCol, 2)
  [void]$grid.Children.Add($rightCol)
  $tg.HorizontalAlignment = [System.Windows.HorizontalAlignment]::Center

  $border.Child = $grid
  return $border
}

# 设置窗口背景：壁纸（模糊 + 薄雾）+ 玻璃面板；none 时不显示图片
# 把壁纸渲染成高斯模糊位图：玻璃面板后面是"糊掉的桌面"，这才像图二图三那种液态玻璃
$script:BlurCache = @{}

function Get-BlurredBitmap([string]$path, [int]$w = 1400, [int]$h = 900) {
  try {
    if (-not $path -or -not (Test-Path -LiteralPath $path)) { return $null }
    $key = $path + '|' + $w + 'x' + $h
    if ($script:BlurCache.ContainsKey($key)) { return $script:BlurCache[$key] }
    $src = New-Object System.Windows.Media.Imaging.BitmapImage
    $src.BeginInit()
    $src.CacheOption = [System.Windows.Media.Imaging.BitmapCacheOption]::OnLoad
    $src.UriSource = (New-Object System.Uri($path))
    $src.EndInit()
    $src.Freeze()
    $img = New-Object System.Windows.Controls.Image
    $img.Source = $src
    $img.Stretch = [System.Windows.Media.Stretch]::UniformToFill
    $img.Width = $w
    $img.Height = $h
    try {
      $fx = New-Object System.Windows.Media.Effects.BlurEffect
      $fx.Radius = 38
      $fx.KernelType = [System.Windows.Media.Effects.KernelType]::Gaussian
      $img.Effect = $fx
    } catch {}
    $img.Measure((New-Object System.Windows.Size($w, $h)))
    $img.Arrange((New-Object System.Windows.Rect(0, 0, $w, $h)))
    $rtb = New-Object System.Windows.Media.Imaging.RenderTargetBitmap($w, $h, 96, 96, [System.Windows.Media.PixelFormats]::Pbgra32)
    $rtb.Render($img)
    # 把柔光罩一起烤进这张位图：面板按坐标取图时，取到的就是屏幕上看到的那层背景
    $veilLayer = New-Object System.Windows.Media.DrawingVisual
    $vc = $veilLayer.RenderOpen()
    $vc.DrawImage($rtb, (New-Object System.Windows.Rect(0, 0, $w, $h)))
    $vg = New-Object System.Windows.Media.LinearGradientBrush
    $vg.StartPoint = New-Object System.Windows.Point(0.5, 0)
    $vg.EndPoint = New-Object System.Windows.Point(0.5, 1)
    $vg.GradientStops.Add((New-Object System.Windows.Media.GradientStop([System.Windows.Media.Color]::FromArgb(196, 255, 255, 255), 0)))
    $vg.GradientStops.Add((New-Object System.Windows.Media.GradientStop([System.Windows.Media.Color]::FromArgb(158, 255, 255, 255), 1)))
    $vc.DrawRectangle($vg, $null, (New-Object System.Windows.Rect(0, 0, $w, $h)))
    $vc.Close()
    $out = New-Object System.Windows.Media.Imaging.RenderTargetBitmap($w, $h, 96, 96, [System.Windows.Media.PixelFormats]::Pbgra32)
    $out.Render($veilLayer)
    try { $out.Freeze() } catch {}
    $script:BlurCache[$key] = $out
    $script:BlurBmp = $out
    return $out
  } catch { return $null }
}

function Update-UiBackground {
  try {
    if (-not $script:BgImage) { return }
    $ui = [string]$script:Settings.uiBackground
    if ($script:AcrylicOn -and $ui -eq 'none') {
      # vibrancy：窗口本身是磨砂玻璃，背景层全部不画
      try { if ($script:BgImage) { $script:BgImage.Source = $null; $script:BgImage.Visibility = [System.Windows.Visibility]::Collapsed } } catch {}
      try { if ($script:BgSolid) { $script:BgSolid.Visibility = [System.Windows.Visibility]::Collapsed } } catch {}
      Refresh-GlassPanels
      return
    }
    # 背景一律不模糊：模糊只发生在模块身上
    try { if ($script:BgSolid) { $script:BgSolid.Visibility = [System.Windows.Visibility]::Collapsed } } catch {}
    if ($ui -eq 'none') {
      # 透明：什么都不画，直接看到窗口后面的东西
      $script:BgImage.Source = $null
      $script:BgImage.Visibility = [System.Windows.Visibility]::Collapsed
    } elseif ($ui -eq 'black' -or $ui -eq 'white') {
      $script:BgImage.Source = $null
      $script:BgImage.Visibility = [System.Windows.Visibility]::Collapsed
      try {
        if ($script:BgSolid) {
          $script:BgSolid.Fill = (New-Brush $(if ($ui -eq 'black') { '#000000' } else { '#ffffff' }) 1)
          $script:BgSolid.Visibility = [System.Windows.Visibility]::Visible
        }
      } catch {}
    } else {
      $path = ''
      if ($ui) { $path = Wallpaper-File $ui 'raw' }
      if (-not $path) {
        $script:BgImage.Source = $null
        $script:BgImage.Visibility = [System.Windows.Visibility]::Collapsed
      } else {
        $bmp = New-Object System.Windows.Media.Imaging.BitmapImage
        $bmp.BeginInit()
        $bmp.CacheOption = [System.Windows.Media.Imaging.BitmapCacheOption]::OnLoad
        $bmp.UriSource = (New-Object System.Uri($path))
        $bmp.EndInit()
        $script:BgImage.Source = $bmp
        $script:BgImage.Visibility = [System.Windows.Visibility]::Visible
      }
    }
    Refresh-GlassPanels
  } catch {}
}

function Build-SettingsWindow {
  $win = New-Object System.Windows.Window
  $win.Title = (T 'winTitle')
  # 窗口尺寸按屏幕来：小屏/笔记本上别开得比工作区还宽，否则右上角按钮会被切掉
  $wa0 = [System.Windows.SystemParameters]::WorkArea
  $wantW = 840.0
  $wantH = 920.0
  $maxW = [math]::Max(520, [double]$wa0.Width - 40)
  $maxH = [math]::Max(420, [double]$wa0.Height - 40)
  $win.Width = [math]::Min($wantW, $maxW)
  $win.Height = [math]::Min($wantH, $maxH)
  $win.MinWidth = [math]::Min(520, $maxW)
  $win.MinHeight = [math]::Min(420, $maxH)
  $win.WindowStartupLocation = [System.Windows.WindowStartupLocation]::CenterScreen
  # 自绘外壳：WindowChrome 把客户区做成"玻璃"，再由 DWM acrylic 提供实时模糊
  $win.WindowStyle = [System.Windows.WindowStyle]::None
  $win.ResizeMode = [System.Windows.ResizeMode]::CanResize
  # 背景模式：
  #   Win11 + 透明 → 不透明窗口 + DWM 亚克力（iOS 那种实时磨砂 vibrancy）
  #   Win10 + 透明 → 分层窗口（真透明，但不模糊）
  #   其它背景     → 不透明窗（缩放最流畅）
  $ui0 = 'none'
  try { $ui0 = [string]$script:Settings.uiBackground } catch {}
  $winBuild = 0
  # 注意：Windows PowerShell 的 [Environment]::OSVersion 受清单影响，
  # 在 Win11 上照样报 10.0.19045，判断操作系统必须读注册表
  try { $winBuild = [int](Get-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion' -Name CurrentBuildNumber -ErrorAction Stop).CurrentBuildNumber } catch {}
  if ($winBuild -le 0) { try { $winBuild = [int][System.Environment]::OSVersion.Version.Build } catch {} }
  try { Log ('os: build=' + [string]$winBuild) } catch {}
  $wantVib = ($ui0 -eq 'none') -and ($winBuild -ge 22000) -and (-not $script:ForceLayered)
  $layered = ($ui0 -eq 'none') -and (-not $wantVib)
  $script:WinVibrancy = $wantVib
  $script:WinLayered = $layered
  if ($wantVib -or $layered) {
    $win.Background = [System.Windows.Media.Brushes]::Transparent
    $win.AllowsTransparency = $layered
  } else {
    $win.Background = New-Brush '#f4f6fb' 1
    $win.AllowsTransparency = $false
  }
  $win.ShowInTaskbar = $true
  try {
    $chrome = New-Object System.Windows.Shell.WindowChrome
    $chrome.CaptionHeight = 0
    $chrome.ResizeBorderThickness = New-Object System.Windows.Thickness(6)
    $chrome.GlassFrameThickness = New-Object System.Windows.Thickness(-1)
    $chrome.CornerRadius = New-Object System.Windows.CornerRadius(0)
    $chrome.UseAeroCaptionButtons = $false
    [System.Windows.Shell.WindowChrome]::SetWindowChrome($win, $chrome)
  } catch {}

  $rootGrid = New-Object System.Windows.Controls.Grid
  $rT = New-Object System.Windows.Controls.RowDefinition
  $rT.Height = [System.Windows.GridLength]::Auto
  $r0 = New-Object System.Windows.Controls.RowDefinition
  $r0.Height = [System.Windows.GridLength]::Auto
  $r1 = New-Object System.Windows.Controls.RowDefinition
  $r1.Height = New-Object System.Windows.GridLength(1, [System.Windows.GridUnitType]::Star)
  $r2 = New-Object System.Windows.Controls.RowDefinition
  $r2.Height = [System.Windows.GridLength]::Auto
  [void]$rootGrid.RowDefinitions.Add($rT)
  [void]$rootGrid.RowDefinitions.Add($r0)
  [void]$rootGrid.RowDefinitions.Add($r1)
  [void]$rootGrid.RowDefinitions.Add($r2)

  # 自绘标题栏（WindowStyle=None 之后系统那条没了）
  $tbar = New-Object System.Windows.Controls.Grid
  $tbar.Height = 38
  # 半透明深色标题条：亮壁纸/暗壁纸/纯色底下都稳定可读
  $tbar.Background = New-Brush '#0b1220' 0.42
  $tTitle = New-Text (T 'winTitle') 12 '#f4f8ff'
  $tTitle.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
  $tTitle.Margin = New-Object System.Windows.Thickness(16, 0, 0, 0)
  [void]$tbar.Children.Add($tTitle)
  $tBtns = New-Object System.Windows.Controls.StackPanel
  $tBtns.Orientation = [System.Windows.Controls.Orientation]::Horizontal
  $tBtns.HorizontalAlignment = [System.Windows.HorizontalAlignment]::Right
  $tBtns.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
  $tBtns.Margin = New-Object System.Windows.Thickness(0, 0, 8, 0)
  $bMin = New-PillButton '－' '#ffffff' 0.0
  $bMin.Background = New-Brush '#0b1220' 0.62
  $bMin.BorderBrush = New-Brush '#ffffff' 0.55
  $bMin.Width = 40; $bMin.Height = 26; $bMin.FontSize = 13
  $bMin.Margin = New-Object System.Windows.Thickness(2, 0, 2, 0)
  $bMin.Padding = New-Object System.Windows.Thickness(0)
  $bMin.ToolTip = '最小化'
  $bMin.add_Click({ param($sender, $e) try { $script:Win.WindowState = [System.Windows.WindowState]::Minimized; $e.Handled = $true } catch {} })
  [void]$tBtns.Children.Add($bMin)
  $bMax = New-PillButton '□' '#ffffff' 0.0
  $bMax.Background = New-Brush '#0b1220' 0.62
  $bMax.BorderBrush = New-Brush '#ffffff' 0.55
  $bMax.Width = 40; $bMax.Height = 26; $bMax.FontSize = 12
  $bMax.Margin = New-Object System.Windows.Thickness(2, 0, 2, 0)
  $bMax.Padding = New-Object System.Windows.Thickness(0)
  $bMax.ToolTip = '最大化/还原'
  $bMax.add_Click({
    param($sender, $e)
    try {
      if ($script:Win.WindowState -eq [System.Windows.WindowState]::Maximized) { $script:Win.WindowState = [System.Windows.WindowState]::Normal }
      else { $script:Win.WindowState = [System.Windows.WindowState]::Maximized }
      $e.Handled = $true
    } catch {}
  })
  [void]$tBtns.Children.Add($bMax)
  $bClose = New-PillButton '✕' '#ffffff' 0.0
  $bClose.Background = New-Brush '#0b1220' 0.62
  $bClose.BorderBrush = New-Brush '#ffffff' 0.55
  $bClose.Width = 40; $bClose.Height = 26; $bClose.FontSize = 12
  $bClose.Margin = New-Object System.Windows.Thickness(2, 0, 0, 0)
  $bClose.Padding = New-Object System.Windows.Thickness(0)
  $bClose.ToolTip = '关闭（收进托盘）'
  $bClose.add_MouseEnter({ param($sender, $e) try { $sender.Background = New-Brush '#c33131' 0.92 } catch {} })
  $bClose.add_MouseLeave({ param($sender, $e) try { $sender.Background = New-Brush '#0b1220' 0.62 } catch {} })
  $bClose.add_Click({ param($sender, $e) try { $script:Win.Close(); $e.Handled = $true } catch {} })
  [void]$tBtns.Children.Add($bClose)
  [void]$tbar.Children.Add($tBtns)
  # 拖动
  $tbar.Tag = @{ win = $win }
  $tbar.add_MouseLeftButtonDown({
    param($sender, $e)
    try {
      if ($e.ClickCount -eq 2) {
        $w = $sender.Tag.win
        if ($w.WindowState -eq [System.Windows.WindowState]::Maximized) { $w.WindowState = [System.Windows.WindowState]::Normal }
        else { $w.WindowState = [System.Windows.WindowState]::Maximized }
        return
      }
      $sender.Tag.win.DragMove()
    } catch {}
  })
  [System.Windows.Controls.Grid]::SetRow($tbar, 0)
  [void]$rootGrid.Children.Add($tbar)

  # 头部：标题 + 余额 + API Key
  $head = New-Object System.Windows.Controls.StackPanel
  $head.Margin = New-Object System.Windows.Thickness(18, 16, 18, 8)
  $title = New-Text (T 'appTitle') 20 '#1c2333' $true
  $sub = New-Text (T 'subtitle') 12 '#6b7280'
  $sub.Margin = New-Object System.Windows.Thickness(0, 4, 0, 10)
  [void]$head.Children.Add($title)
  [void]$head.Children.Add($sub)

  # 液态玻璃开关（关掉 = 实心白卡片，保证小屏/低对比壁纸下也能看清）
  $glassRow = New-Object System.Windows.Controls.StackPanel
  $glassRow.Orientation = [System.Windows.Controls.Orientation]::Horizontal
  $glassRow.Margin = New-Object System.Windows.Thickness(0, 0, 0, 10)
  $glassLabel = New-Text (T 'glassMode') 13 '#2a2140' $true
  $glassLabel.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
  $glassLabel.Width = 88
  [void]$glassRow.Children.Add($glassLabel)
  $glassTg = New-Object System.Windows.Controls.Primitives.ToggleButton
  $glassXaml = '<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="ToggleButton"><Border x:Name="bd" CornerRadius="13" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" Padding="{TemplateBinding Padding}"><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="bd" Property="Opacity" Value="0.85"/></Trigger><Trigger Property="IsPressed" Value="True"><Setter TargetName="bd" Property="Opacity" Value="0.7"/></Trigger></ControlTemplate.Triggers></ControlTemplate>'
  try { $glassTg.Template = [System.Windows.Markup.XamlReader]::Parse($glassXaml) } catch {}
  $glassTg.Width = 52; $glassTg.Height = 26
  $glassTg.FontSize = 12
  $glassTg.BorderThickness = New-Object System.Windows.Thickness(1)
  $glassTg.BorderBrush = New-Brush '#ffffff' 0.9
  $glassTg.Cursor = [System.Windows.Input.Cursors]::Hand
  $glassTg.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
  Update-Switch $glassTg (Glass-On)
  $glassTg.add_Click({
    param($sender, $e)
    try {
      $script:Settings.glass = [bool]$sender.IsChecked
      Update-Switch $sender $script:Settings.glass
      Save-Settings
      Refresh-GlassPanels
      $e.Handled = $true
    } catch {}
  })
  [void]$glassRow.Children.Add($glassTg)
  $glassHint = New-Text (T 'glassHint') 11 '#6b7280'
  $glassHint.Margin = New-Object System.Windows.Thickness(10, 0, 0, 0)
  $glassHint.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
  [void]$glassRow.Children.Add($glassHint)
  [void]$head.Children.Add($glassRow)

  # 启动行为：常驻托盘 or 直接弹设置窗（设置窗很重，默认只在需要时打开）
  $openRow = New-Object System.Windows.Controls.StackPanel
  $openRow.Orientation = [System.Windows.Controls.Orientation]::Horizontal
  $openRow.Margin = New-Object System.Windows.Thickness(0, 0, 0, 10)
  $openLabel = New-Text (T 'openOnStart') 13 '#2a2140' $true
  $openLabel.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
  $openLabel.Width = 88
  [void]$openRow.Children.Add($openLabel)
  $openTg = New-Object System.Windows.Controls.Primitives.ToggleButton
  try { $openTg.Template = [System.Windows.Markup.XamlReader]::Parse($glassXaml) } catch {}
  $openTg.Width = 52; $openTg.Height = 26
  $openTg.FontSize = 12
  $openTg.BorderThickness = New-Object System.Windows.Thickness(1)
  $openTg.BorderBrush = New-Brush '#ffffff' 0.9
  $openTg.Cursor = [System.Windows.Input.Cursors]::Hand
  $openTg.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
  Update-Switch $openTg ([bool]$script:Settings.openOnStart)
  $openTg.add_Click({
    param($sender, $e)
    try {
      $script:Settings.openOnStart = [bool]$sender.IsChecked
      Update-Switch $sender $script:Settings.openOnStart
      Save-Settings
      $e.Handled = $true
    } catch {}
  })
  [void]$openRow.Children.Add($openTg)
  $openHint = New-Text (T 'openOnStartHint') 11 '#6b7280'
  $openHint.Margin = New-Object System.Windows.Thickness(10, 0, 0, 0)
  $openHint.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
  [void]$openRow.Children.Add($openHint)
  [void]$head.Children.Add($openRow)

  # 温度提示：性能监控里 CPU/GPU 超过这个温度就让桌宠冒一句（开关在「碎碎念设置」里）
  $alertRow = New-Object System.Windows.Controls.StackPanel
  $alertRow.Orientation = [System.Windows.Controls.Orientation]::Horizontal
  $alertRow.Margin = New-Object System.Windows.Thickness(0, 0, 0, 10)
  $alertLabel = New-Text (T 'alertTemp') 13 '#2a2140' $true
  $alertLabel.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
  $alertLabel.Width = 88
  [void]$alertRow.Children.Add($alertLabel)
  $alertValues = @(65, 70, 75, 80, 85, 90, 95)
  $script:AlertBusy = $true
  $cpuBox = New-Object System.Windows.Controls.ComboBox
  $cpuBox.Width = 112; $cpuBox.Height = 26; $cpuBox.FontSize = 12
  foreach ($tv in $alertValues) { [void]$cpuBox.Items.Add('CPU ≥ ' + [string]$tv + '°C') }
  $cpuSel = 4
  for ($ai = 0; $ai -lt $alertValues.Count; $ai++) { if ([int]$alertValues[$ai] -eq [int]$script:Settings.alertCpu) { $cpuSel = $ai; break } }
  $cpuBox.SelectedIndex = $cpuSel
  [void]$alertRow.Children.Add($cpuBox)
  $gpuBox = New-Object System.Windows.Controls.ComboBox
  $gpuBox.Width = 112; $gpuBox.Height = 26; $gpuBox.FontSize = 12
  $gpuBox.Margin = New-Object System.Windows.Thickness(8, 0, 0, 0)
  foreach ($tv in $alertValues) { [void]$gpuBox.Items.Add('GPU ≥ ' + [string]$tv + '°C') }
  $gpuSel = 4
  for ($ai = 0; $ai -lt $alertValues.Count; $ai++) { if ([int]$alertValues[$ai] -eq [int]$script:Settings.alertGpu) { $gpuSel = $ai; break } }
  $gpuBox.SelectedIndex = $gpuSel
  [void]$alertRow.Children.Add($gpuBox)
  $script:AlertCpuBox = $cpuBox
  $script:AlertGpuBox = $gpuBox
  $applyAlert = {
    try {
      if ($script:AlertBusy) { return }
      $ci = [int]$script:AlertCpuBox.SelectedIndex
      $gi = [int]$script:AlertGpuBox.SelectedIndex
      if ($ci -ge 0 -and $ci -lt $alertValues.Count) { $script:Settings.alertCpu = [int]$alertValues[$ci] }
      if ($gi -ge 0 -and $gi -lt $alertValues.Count) { $script:Settings.alertGpu = [int]$alertValues[$gi] }
      Save-Settings
      Write-PetConfig | Out-Null
    } catch {}
  }.GetNewClosure()
  $cpuBox.add_SelectionChanged({ param($s, $e) try { & $applyAlert } catch {} })
  $gpuBox.add_SelectionChanged({ param($s, $e) try { & $applyAlert } catch {} })
  $alertHint = New-Text (T 'alertTempHint') 11 '#6b7280'
  $alertHint.Margin = New-Object System.Windows.Thickness(10, 0, 0, 0)
  $alertHint.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
  [void]$alertRow.Children.Add($alertHint)
  $script:AlertBusy = $false
  [void]$head.Children.Add($alertRow)

  # 报告目录：显示当前路径 + 选择 + 恢复默认
  $repRow = New-Object System.Windows.Controls.StackPanel
  $repRow.Orientation = [System.Windows.Controls.Orientation]::Horizontal
  $repRow.Margin = New-Object System.Windows.Thickness(0, 0, 0, 10)
  $repLabel = New-Text (T 'reportDir') 13 '#2a2140' $true
  $repLabel.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
  $repLabel.Width = 88
  [void]$repRow.Children.Add($repLabel)
  $repPathBox = New-Object System.Windows.Controls.TextBox
  $repPathBox.Width = 420
  $repPathBox.Height = 26
  $repPathBox.FontSize = 12
  $repPathBox.IsReadOnly = $true
  $repPathBox.VerticalContentAlignment = [System.Windows.VerticalAlignment]::Center
  $script:ReportPathBox = $repPathBox
  [void]$repRow.Children.Add($repPathBox)
  $btnPickRep = New-PillButton (T 'reportPick') '#2a2140' 0.72
  $btnPickRep.Height = 26
  $btnPickRep.Margin = New-Object System.Windows.Thickness(8, 0, 0, 0)
  $btnPickRep.Padding = New-Object System.Windows.Thickness(12, 3, 12, 3)
  $btnPickRep.add_Click({
    param($sender, $e)
    try {
      $dlg = New-Object System.Windows.Forms.FolderBrowserDialog
      $dlg.Description = (T 'reportTip')
      $dlg.ShowNewFolderButton = $true
      $cur = [string]$script:Settings.reportDir
      if ($cur -and (Test-Path -LiteralPath $cur)) { $dlg.SelectedPath = $cur }
      if ($dlg.ShowDialog() -eq [System.Windows.Forms.DialogResult]::OK) {
        $script:Settings.reportDir = [string]$dlg.SelectedPath
        Save-Settings
        Write-PetConfig | Out-Null
        Update-ReportPathBox
      }
      $e.Handled = $true
    } catch {}
  })
  [void]$repRow.Children.Add($btnPickRep)
  $btnResetRep = New-PillButton (T 'reportReset') '#2a2140' 0.55
  $btnResetRep.Height = 26
  $btnResetRep.Margin = New-Object System.Windows.Thickness(8, 0, 0, 0)
  $btnResetRep.Padding = New-Object System.Windows.Thickness(12, 3, 12, 3)
  $btnResetRep.add_Click({
    param($sender, $e)
    try {
      $script:Settings.reportDir = ''
      Save-Settings
      Write-PetConfig | Out-Null
      Update-ReportPathBox
      $e.Handled = $true
    } catch {}
  })
  [void]$repRow.Children.Add($btnResetRep)
  $repHint = New-Text (T 'reportTip') 11 '#6b7280'
  $repHint.Margin = New-Object System.Windows.Thickness(10, 0, 0, 0)
  $repHint.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
  [void]$repRow.Children.Add($repHint)
  [void]$head.Children.Add($repRow)
  Update-ReportPathBox

  $keyRow = New-Object System.Windows.Controls.StackPanel
  $keyRow.Orientation = [System.Windows.Controls.Orientation]::Horizontal
  $keyLabel = New-Text (T 'apiKey') 13 '#2a2140' $true
  $keyLabel.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
  $keyLabel.Width = $(if ($script:Lang -eq 'en') { 96 } else { 64 })
  [void]$keyRow.Children.Add($keyLabel)
  $box = New-Object System.Windows.Controls.TextBox
  $box.Width = 330
  $box.Height = 28
  $box.FontSize = 13
  $box.VerticalContentAlignment = [System.Windows.VerticalAlignment]::Center
  $box.Text = [string]$script:Settings.apiKey
  $box.ToolTip = (T 'keyTip')
  if ($script:Settings.apiKey) { $box.Text = (Mask-Key ([string]$script:Settings.apiKey)) }
  $box.add_GotFocus({
    param($s, $e)
    try {
      if ($s.Text -match '•') { $s.Text = [string]$script:Settings.apiKey }
    } catch {}
  })
  $box.add_LostFocus({
    param($s, $e)
    try {
      $val = [string]$s.Text
      if ($val -match '•') { return }
      if ($val) { $script:Settings.apiKey = $val }
      $s.Text = (Mask-Key ([string]$script:Settings.apiKey))
    } catch {}
  })
  [void]$keyRow.Children.Add($box)
  $btnSaveKey = New-PillButton ''
  $btnSaveKey.Content = (T 'saveTest')
  $btnSaveKey.Width = 96; $btnSaveKey.Height = 28
  $btnSaveKey.Margin = New-Object System.Windows.Thickness(8, 0, 0, 0)
  $btnSaveKey.FontSize = 12
  $btnSaveKey.add_Click({
    param($sender, $e)
    try {
      $typed = [string]$script:KeyBox.Text
      # 输入框里显示的可能是掩码（用户没点进去改过）—— 千万别把掩码当 key 存进去
      if ($typed -match '•') {
        Log 'apiKey: 输入框是掩码，保持原 key 不变'
      } else {
        $script:Settings.apiKey = $typed.Trim()
      }
      Save-Settings
      Start-BalanceFetch
      $e.Handled = $true
    } catch {}
  })
  [void]$keyRow.Children.Add($btnSaveKey)
  [void]$head.Children.Add($keyRow)

  # 语言 / Language
  $langRow = New-Object System.Windows.Controls.StackPanel
  $langRow.Orientation = [System.Windows.Controls.Orientation]::Horizontal
  $langRow.Margin = New-Object System.Windows.Thickness(0, 8, 0, 0)
  $langLabel = New-Text (T 'langLabel') 13 '#2a2140' $true
  $langLabel.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
  $langLabel.Width = $(if ($script:Lang -eq 'en') { 96 } else { 64 })
  [void]$langRow.Children.Add($langLabel)
  $langBox = New-Object System.Windows.Controls.ComboBox
  $langBox.Width = 180
  $langBox.Height = 26
  $langBox.FontSize = 12
  [void]$langBox.Items.Add('简体中文')
  [void]$langBox.Items.Add('繁體中文')
  [void]$langBox.Items.Add('English')
  $langIndex = 0
  if ($script:Lang -eq 'zh-TW') { $langIndex = 1 } elseif ($script:Lang -eq 'en') { $langIndex = 2 }
  $script:LangUpdating = $true
  $langBox.SelectedIndex = $langIndex
  $langHint = New-Text (T 'langHint') 11 '#8b93a7'
  $langHint.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
  $langHint.Margin = New-Object System.Windows.Thickness(10, 0, 0, 0)
  $langBox.add_SelectionChanged({
    param($sender, $e)
    try {
      if ($script:LangUpdating) { return }
      $codes = @('zh-CN', 'zh-TW', 'en')
      $idx = [int]$sender.SelectedIndex
      if ($idx -lt 0 -or $idx -gt 2) { return }
      $script:Lang = $codes[$idx]
      Save-Settings
      Write-PetConfig | Out-Null
      Log ('language -> ' + $script:Lang)
      # 桌宠按新语言重建（文案是创建时取的）
      Stop-Pet
      Start-Sleep -Milliseconds 300
      Start-Pet
      # 设置界面自身的文案也是创建时取的，重建一次才会跟着变
      try {
        $wOld = $script:Win
        $script:Recreating = $true
        $script:Win = $null
        if ($wOld) { $wOld.Close() }
        Show-Settings
      } catch {}
      $script:LastFetchAt = 0
      Update-BalanceText
      $e.Handled = $true
    } catch {}
  })
  [void]$langRow.Children.Add($langBox)
  [void]$langRow.Children.Add($langHint)
  $script:LangBox = $langBox
  $script:LangUpdating = $false
  [void]$head.Children.Add($langRow)

  # 界面背景
  $uiRow = New-Object System.Windows.Controls.StackPanel
  $uiRow.Orientation = [System.Windows.Controls.Orientation]::Horizontal
  $uiRow.Margin = New-Object System.Windows.Thickness(0, 8, 0, 0)
  $uiLabel = New-Text (T 'uiBg') 13 '#2a2140' $true
  $uiLabel.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
  $uiLabel.Width = $(if ($script:Lang -eq 'en') { 96 } else { 64 })
  [void]$uiRow.Children.Add($uiLabel)
  $uiBox = New-Object System.Windows.Controls.ComboBox
  $uiBox.Width = 180
  $uiBox.Height = 26
  $uiBox.FontSize = 12
  [void]$uiBox.Items.Add((T 'uiBgTransparent'))
  [void]$uiBox.Items.Add((T 'uiBgBlack'))
  [void]$uiBox.Items.Add((T 'uiBgWhite'))
  $uiCodes = @('none', 'black', 'white')
  foreach ($w in $script:Widgets) { [void]$uiBox.Items.Add($w.name); $uiCodes += $w.id }
  [void]$uiBox.Items.Add((T 'groupBg'))
  $uiCodes += 'group'
  $uiIdx = 0
  $curUi = [string]$script:Settings.uiBackground
  for ($qi = 0; $qi -lt $uiCodes.Count; $qi++) { if ($uiCodes[$qi] -eq $curUi) { $uiIdx = $qi; break } }
  $script:UiBgBusy = $true
  $uiBox.SelectedIndex = $uiIdx
  $uiBox.Tag = $uiCodes
  $uiBox.add_SelectionChanged({
    param($sender, $e)
    try {
      if ($script:UiBgBusy) { return }
      $codes2 = @($sender.Tag)
      $ix2 = [int]$sender.SelectedIndex
      if ($ix2 -lt 0 -or $ix2 -ge $codes2.Count) { return }
      $script:Settings.uiBackground = [string]$codes2[$ix2]
      Save-And-Apply
      $needLayered = ([string]$script:Settings.uiBackground -eq 'none')
      $curLayered = $false
      try { $curLayered = [bool]$script:WinLayered } catch {}
      if ($needLayered -ne $curLayered) {
        # 分层/不透明只能建窗时定，这里重建一次窗口（切背景时闪一下，换来缩放不卡）
        $script:Recreating = $true
        try { $script:Win.Close() } catch {}
        $script:Win = $null
        Show-Settings
      } else {
        Update-UiBackground
      }
      $e.Handled = $true
    } catch {}
  })
  [void]$uiRow.Children.Add($uiBox)
  $script:UiBgBox = $uiBox
  $script:UiBgBusy = $false
  [void]$head.Children.Add($uiRow)

  $balRow = New-Object System.Windows.Controls.StackPanel
  $balRow.Orientation = [System.Windows.Controls.Orientation]::Horizontal
  $balRow.Margin = New-Object System.Windows.Thickness(0, 8, 0, 0)
  $bal = New-Text (T 'balanceNone') 13 '#2255cc' $true
  $bal.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
  [void]$balRow.Children.Add($bal)
  $btnRefresh = New-PillButton ''
  $btnRefresh.Content = (T 'refreshBal')
  $btnRefresh.Width = 84; $btnRefresh.Height = 26
  $btnRefresh.Margin = New-Object System.Windows.Thickness(10, 0, 0, 0)
  $btnRefresh.FontSize = 12
  $btnRefresh.add_Click({ param($s, $e) try { Start-BalanceFetch; $e.Handled = $true } catch {} })
  [void]$balRow.Children.Add($btnRefresh)
  $btnAllOn = New-PillButton ''
  $btnAllOn.Content = (T 'allOn')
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
  $btnAllOff = New-PillButton ''
  $btnAllOff.Content = (T 'allOff')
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
  # 头部信息放进一块玻璃面板（壁纸直接透出来，面板本身是液态玻璃）
  $headPanel = New-Object System.Windows.Controls.Border
  $headPanel.CornerRadius = New-Object System.Windows.CornerRadius(18)
  $headPanel.Background = New-Brush '#ffffff' 0.38
  Use-Glass $headPanel 0.9
  $headPanel.BorderThickness = New-Object System.Windows.Thickness(1)
  $headPanel.BorderBrush = New-Brush '#ffffff' 0.9
  $headPanel.Padding = New-Object System.Windows.Thickness(6, 10, 6, 10)
  $headPanel.Margin = New-Object System.Windows.Thickness(18, 14, 18, 6)
  try {
    $hsh = New-Object System.Windows.Media.Effects.DropShadowEffect
    $hsh.BlurRadius = 20; $hsh.ShadowDepth = 3; $hsh.Opacity = 0.12; $hsh.Color = [System.Windows.Media.Color]::FromArgb(255, 70, 90, 140)
    $headPanel.Effect = $hsh
  } catch {}
  $head.Margin = New-Object System.Windows.Thickness(10, 4, 10, 4)
  $headPanel.Child = $head
  # 头部那几行（报告目录 + 按钮 + 说明文字）在小屏/笔记本上会比窗口还宽，
  # 直接塞进 Grid 会被切掉（右上角标题栏按钮也会连带看不见）→ 套一层可横向滚动的容器
  $headScroll = New-Object System.Windows.Controls.ScrollViewer
  $headScroll.HorizontalScrollBarVisibility = [System.Windows.Controls.ScrollBarVisibility]::Hidden
  $headScroll.VerticalScrollBarVisibility = [System.Windows.Controls.ScrollBarVisibility]::Disabled
  $headScroll.Content = $headPanel
  [System.Windows.Controls.Grid]::SetRow($headScroll, 1)
  [void]$rootGrid.Children.Add($headScroll)

  # 卡片区
  $scroll = New-Object System.Windows.Controls.ScrollViewer
  $scroll.VerticalScrollBarVisibility = [System.Windows.Controls.ScrollBarVisibility]::Auto
  $scroll.Margin = New-Object System.Windows.Thickness(18, 4, 8, 4)
  $wrap = New-Object System.Windows.Controls.WrapPanel
  $wrap.Orientation = [System.Windows.Controls.Orientation]::Horizontal
  foreach ($w in $script:Widgets) { [void]$wrap.Children.Add((Build-Card $w)) }
  $scroll.Content = $wrap
  [System.Windows.Controls.Grid]::SetRow($scroll, 2)
  [void]$rootGrid.Children.Add($scroll)

  # 底部
  $footPanel = New-Object System.Windows.Controls.Border
  $footPanel.CornerRadius = New-Object System.Windows.CornerRadius(16)
  $footPanel.Background = New-Brush '#ffffff' 0.38
  Use-Glass $footPanel 0.92
  $footPanel.BorderThickness = New-Object System.Windows.Thickness(1)
  $footPanel.BorderBrush = New-Brush '#ffffff' 0.9
  $footPanel.Padding = New-Object System.Windows.Thickness(12, 8, 12, 10)
  $footPanel.Margin = New-Object System.Windows.Thickness(18, 8, 18, 16)
  $foot = New-Object System.Windows.Controls.StackPanel
  $foot.Margin = New-Object System.Windows.Thickness(0)
  $tip = New-Text (T 'bottomTip') 11 '#8b93a7'
  [void]$foot.Children.Add($tip)
  $footRow = New-Object System.Windows.Controls.StackPanel
  $footRow.Orientation = [System.Windows.Controls.Orientation]::Horizontal
  $footRow.Margin = New-Object System.Windows.Thickness(0, 6, 0, 0)
  $btnRecenter = New-PillButton ''
  $btnRecenter.Content = (T 'recenter')
  $btnRecenter.Width = 120; $btnRecenter.Height = 28
  $btnRecenter.FontSize = 12
  $btnRecenter.add_Click({
    param($s, $e)
    try { $script:RecenterAt = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds(); Write-PetConfig | Out-Null; $e.Handled = $true } catch {}
  })
  [void]$footRow.Children.Add($btnRecenter)
  $btnQuit = New-PillButton ''
  $btnQuit.Content = (T 'quit')
  $btnQuit.Width = 96; $btnQuit.Height = 28
  $btnQuit.Margin = New-Object System.Windows.Thickness(8, 0, 0, 0)
  $btnQuit.FontSize = 12
  $btnQuit.add_Click({ param($s, $e) try { Exit-App; $e.Handled = $true } catch {} })
  [void]$footRow.Children.Add($btnQuit)
  [void]$foot.Children.Add($footRow)
  $footPanel.Child = $foot
  [System.Windows.Controls.Grid]::SetRow($footPanel, 3)
  [void]$rootGrid.Children.Add($footPanel)

  # 液态玻璃：亚克力实时模糊（默认）或壁纸背景层 + 玻璃卡片
  $hostGrid = New-Object System.Windows.Controls.Grid
  $bgImage = New-Object System.Windows.Controls.Image
  $bgImage.Stretch = [System.Windows.Media.Stretch]::UniformToFill
  [void]$hostGrid.Children.Add($bgImage)
  $bgSolid = New-Object System.Windows.Shapes.Rectangle
  $bgSolid.Visibility = [System.Windows.Visibility]::Collapsed
  $script:BgSolid = $bgSolid
  [void]$hostGrid.Children.Add($bgSolid)
  try { if (-not $script:WinLayered) { $hostGrid.Background = New-Brush '#f4f6fb' 1 } } catch {}
  # 柔光罩：压住壁纸的对比度，液态玻璃上的字才读得清
  $scrim = New-Object System.Windows.Shapes.Rectangle
  try {
    $sg = New-Object System.Windows.Media.LinearGradientBrush
    $sg.StartPoint = New-Object System.Windows.Point(0.5, 0)
    $sg.EndPoint = New-Object System.Windows.Point(0.5, 1)
    $sg.GradientStops.Add((New-Object System.Windows.Media.GradientStop([System.Windows.Media.Color]::FromArgb(196, 255, 255, 255), 0)))
    $sg.GradientStops.Add((New-Object System.Windows.Media.GradientStop([System.Windows.Media.Color]::FromArgb(158, 255, 255, 255), 1)))
    $scrim.Fill = $sg
  } catch { $scrim.Fill = New-Brush '#ffffff' 0.55 }
  $script:ScrimRect = $scrim
  [void]$hostGrid.Children.Add($scrim)
  [void]$hostGrid.Children.Add($rootGrid)
  $script:BgImage = $bgImage

  $win.Content = $hostGrid
  $script:HostGrid = $hostGrid
  $win.Add_Loaded({ param($s, $e) try { Refresh-GlassPanels } catch {} })
  $win.Add_SizeChanged({ param($s, $e) try { Refresh-GlassPanels } catch {} })

  # 窗口句柄就绪后开启亚克力（无壁纸时）
  $win.Add_SourceInitialized({
    param($s, $e)
    try {
      $helper = New-Object System.Windows.Interop.WindowInteropHelper($s)
      $script:WinHwnd = $helper.Handle
      $script:AcrylicOn = $false
      if ($script:WinVibrancy) {
        # Win11 22H2+：DWMWA_SYSTEMBACKDROP_TYPE = 3（Transient / Acrylic）
        $hr = -1
        try { [void][AiGirlsDwm]::SetRounded($script:WinHwnd) } catch {}
        try { [void][AiGirlsDwm]::Extend($script:WinHwnd) } catch {}
        try { $hr = [AiGirlsDwm]::SetBackdrop($script:WinHwnd, 3) } catch {}
        # Acrylic(3) 不行就依次试 Tabbed(4) / Mica(2)，新版本系统上各不相同
        if ($hr -ne 0) { try { $hr4 = [AiGirlsDwm]::SetBackdrop($script:WinHwnd, 4); if ($hr4 -eq 0) { $hr = 0 } else { try { $hr2 = [AiGirlsDwm]::SetBackdrop($script:WinHwnd, 2); if ($hr2 -eq 0) { $hr = 0 } } catch {} } } catch {} }
        if ($hr -ne 0) { try { $hrM = [AiGirlsDwm]::SetMicaLegacy($script:WinHwnd); if ($hrM -eq 0) { $hr = 0; Log 'vibrancy: legacy Mica(1029) 生效' } } catch {} }
        if ($hr -eq 0) {
          $script:AcrylicOn = $true
          $script:WinLayered = $false
          try { $s.Background = [System.Windows.Media.Brushes]::Transparent } catch {}
          try { if ($script:BgImage) { $script:BgImage.Visibility = [System.Windows.Visibility]::Collapsed } } catch {}
          try { if ($script:BgSolid) { $script:BgSolid.Visibility = [System.Windows.Visibility]::Collapsed } } catch {}
          try { if ($script:ScrimRect) { $script:ScrimRect.Visibility = [System.Windows.Visibility]::Collapsed } } catch {}
          Log 'vibrancy: Win11 亚克力已启用（HRESULT=0）'
        } else {
          if (-not $script:ForceLayered) {
            # DWM 系统背景不支持 → 改用分层窗口 + SWCA 亚克力（Win10/11 都支持）
            $script:ForceLayered = $true
            Log ('vibrancy: DWM 失败 HRESULT=' + [string]$hr + '，改用分层亚克力重建')
            try {
              $w0 = $s
              $w0.Dispatcher.BeginInvoke([Action]{
                try {
                  $script:Recreating = $true
                  $script:Win = $null
                  $w0.Close()
                  Show-Settings
                } catch {}
              }) | Out-Null
            } catch {}
          } else {
            # 分层也起不来 → 浅色实底，绝不留透明黑窗
            $s.Background = New-Brush '#f4f6fb' 1
            Log ('vibrancy: 分层也失败 HRESULT=' + [string]$hr + '，退回浅色实底')
          }
        }
      } else {
        if ($script:WinLayered -and ([string]$script:Settings.uiBackground -eq 'none')) {
          try { Set-WindowBlur $script:WinHwnd $true; Log 'vibrancy: 分层亚克力已启用' } catch {}
        }
        Log 'vibrancy: 非 Win11 或背景不是透明，不启用 DWM 亚克力'
      }
    } catch {}
    try { Refresh-GlassPanels } catch {}
  })

  Update-UiBackground
  $win.Add_Closing({
    param($sender, $e)
    try {
      if ($script:Exiting) { $e.Cancel = $false; return }
      if ($script:Recreating) { $script:Recreating = $false; $e.Cancel = $false; return }
      # 关窗 = 真的关掉并释放（旧做法是 Hide，等于把整棵可视化树和窗口内存一直留着）
      $e.Cancel = $false
      Log 'settings window closing (释放窗口)'
    } catch {}
  })
  # 关窗后把窗口相关的全局引用全部断开，让 GC 能真的回收；下次点托盘时重建
  $win.Add_Closed({
    param($sender, $e)
    try {
      $script:Win = $null
      $script:HostGrid = $null
      $script:BgImage = $null
      $script:BgSolid = $null
      $script:ScrimRect = $null
      $script:GlassPanels = New-Object System.Collections.ArrayList
      $script:CardToggles = @{}
      $script:BalanceText = $null
      $script:StatusText = $null
      $script:KeyBox = $null
      $script:UiBgBox = $null
      $script:BlurBmp = $null
      $script:BlurCache = @{}
      $script:AcrylicOn = $false
      try { $sender.Content = $null } catch {}
      [GC]::Collect()
      [GC]::WaitForPendingFinalizers()
      [GC]::Collect()
      $mb = [math]::Round([System.Diagnostics.Process]::GetCurrentProcess().WorkingSet64 / 1MB, 1)
      Log ('settings window released, ws=' + [string]$mb + 'MB')
    } catch { Log ('release err: ' + $_.Exception.Message) }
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
  } catch { Log ('settings window failed: ' + $_.Exception.Message + ' @line ' + $_.InvocationInfo.ScriptLineNumber) }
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
    $script:Tray.Text = (T 'trayTip')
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
    $i1 = $menu.Items.Add((T 'trayOpen'))
    $i1.add_Click({ try { Show-Settings } catch {} })
    $i2 = $menu.Items.Add((T 'allOn'))
    $i2.add_Click({
      try {
        foreach ($w in $script:Widgets) { $script:Settings.enabled[$w.id] = $true }
        Save-And-Apply
      } catch {}
    })
    $i3 = $menu.Items.Add((T 'allOff'))
    $i3.add_Click({
      try {
        foreach ($w in $script:Widgets) { $script:Settings.enabled[$w.id] = $false }
        Save-And-Apply
      } catch {}
    })
    $i4 = $menu.Items.Add((T 'recenter'))
    $i4.add_Click({ try { $script:RecenterAt = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds(); Write-PetConfig | Out-Null } catch {} })
    [void]$menu.Items.Add((New-Object System.Windows.Forms.ToolStripSeparator))
    $i5 = $menu.Items.Add((T 'quit'))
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
$isFirstRun = -not (Test-Path -LiteralPath $script:SettingsFile)
if ($isFirstRun) { Save-Settings; Log 'settings.json created (defaults)' }
Save-Settings   # 把合并后的默认值（界面背景 / 每只的背景）持久化
if ($script:KeyNeedsMigrate) { Log 'apiKey: 已从明文迁移为 DPAPI 密文（settings.json 里不再有明文 key）' }
Init-Tray
Log ('tray: ' + ($null -ne $script:Tray))
# 启动气泡：托盘常驻时也要有"我起来了"的可见反馈
try {
  if ($script:Tray) {
    $tipTitle = (T 'appTitle')
    $tipText = (T 'startBalloon')
    $script:Tray.BalloonTipTitle = $tipTitle
    $script:Tray.BalloonTipText = $tipText
    $script:Tray.BalloonTipIcon = [System.Windows.Forms.ToolTipIcon]::Info
    $script:Tray.ShowBalloonTip(5000)
  }
} catch {}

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

$script:App.Add_Startup({
  try {
    $open = $false
    try { $open = [bool]$script:Settings.openOnStart } catch {}
    if ($isFirstRun) { $open = $true }
    # 升级后第一次启动：把设置窗弹一次，别让用户以为没打开
    if ($script:WasUpgrade) { $open = $true }
    if ($open) { Show-Settings } else { Log 'startup: 托盘常驻（设置窗按需打开）' }
    # 验收钩子：AIHUB_DEBUG_OPEN=settings 时 2 秒后按需打开设置窗（测懒加载重建）
    if ($env:AIHUB_DEBUG_OPEN -eq 'settings') {
      $dbgWin = New-Object System.Windows.Threading.DispatcherTimer
      $dbgWin.Interval = [TimeSpan]::FromSeconds(2)
      $dbgWin.add_Tick({ param($s2, $e2) try { $s2.Stop(); Show-Settings } catch {} })
      $dbgWin.Start()
      $script:DebugWinTimer = $dbgWin
    }
  } catch {}
})
[void]$script:App.Run()
