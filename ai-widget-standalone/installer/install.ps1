# ============================================================================
# AI娘集中营 · 独立版 —— 安装程序（图形界面 / 静默安装）
# ----------------------------------------------------------------------------
# 图形界面：选择语言（简体中文 / 繁體中文 / English）、安装位置、桌面与开始菜单快捷方式
# 静默安装：-Silent -InstallDir <目录> -Lang zh-CN|zh-TW|en [-NoDesktopShortcut] [-NoStartMenu] [-NoLaunch]
# 载荷目录：本文件同级的 payload\（由 pack.ps1 生成）
# ============================================================================
param(
  [string]$InstallDir = '',
  [ValidateSet('zh-CN', 'zh-TW', 'en')][string]$Lang = '',
  [switch]$Silent,
  [switch]$NoDesktopShortcut,
  [switch]$NoStartMenu,
  [switch]$NoLaunch,
  [int]$UiSmokeSeconds = 0
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase, System.Windows.Forms, System.Drawing

$script:Root = $PSScriptRoot
$script:Payload = Join-Path $script:Root 'payload'
$script:AppTitle = 'AI娘集中营 · 独立版'

function Detect-Lang {
  try {
    $n = [System.Globalization.CultureInfo]::InstalledUICulture.Name
    if ($n -match '^(zh-TW|zh-HK|zh-MO|zh-Hant)') { return 'zh-TW' }
    if ($n -match '^zh') { return 'zh-CN' }
    if ($n -match '^en') { return 'en' }
  } catch {}
  return 'zh-CN'
}

$script:UILang = if ($Lang) { $Lang } else { Detect-Lang }
$script:Name = 'AI娘集中营'
$script:DefaultDir = Join-Path $env:LOCALAPPDATA ('Programs\' + $script:Name)

function Localized-Name([string]$lang) {
  if ($lang -eq 'zh-TW') { return 'AI娘集中營' }
  if ($lang -eq 'en') { return 'AI Girls Hub' }
  return 'AI娘集中营'
}

$script:Str = @{
  title       = @{ 'zh-CN' = 'AI娘集中营 · 独立版 安装程序'; 'zh-TW' = 'AI娘集中營 · 獨立版 安裝程式'; en = 'AI Girls Hub · Standalone — Setup' }
  langLbl     = @{ 'zh-CN' = '语言'; 'zh-TW' = '語言'; en = 'Language' }
  pathLbl     = @{ 'zh-CN' = '安装位置'; 'zh-TW' = '安裝位置'; en = 'Install location' }
  browse      = @{ 'zh-CN' = '浏览…'; 'zh-TW' = '瀏覽…'; en = 'Browse…' }
  desktop     = @{ 'zh-CN' = '创建桌面快捷方式'; 'zh-TW' = '建立桌面捷徑'; en = 'Create desktop shortcut' }
  startmenu   = @{ 'zh-CN' = '创建开始菜单快捷方式'; 'zh-TW' = '建立開始選單捷徑'; en = 'Create Start menu shortcut' }
  launchAfter = @{ 'zh-CN' = '安装完成后立即启动'; 'zh-TW' = '安裝完成後立即啟動'; en = 'Launch after install' }
  install     = @{ 'zh-CN' = '安装'; 'zh-TW' = '安裝'; en = 'Install' }
  cancel      = @{ 'zh-CN' = '取消'; 'zh-TW' = '取消'; en = 'Cancel' }
  installing  = @{ 'zh-CN' = '正在安装…'; 'zh-TW' = '正在安裝…'; en = 'Installing…' }
  done        = @{ 'zh-CN' = '安装完成！'; 'zh-TW' = '安裝完成！'; en = 'Installation complete!' }
  doneHint    = @{ 'zh-CN' = '桌面（或开始菜单）里已经有快捷方式；第一次启动时请在设置窗口里填写 DeepSeek API Key。';
                   'zh-TW' = '桌面（或開始選單）裡已經有捷徑；第一次啟動時請在設定視窗裡填寫 DeepSeek API Key。';
                   en = 'A shortcut is on your desktop (or Start menu). On first launch, enter your DeepSeek API key in the settings window.' }
  openFolder  = @{ 'zh-CN' = '打开安装目录'; 'zh-TW' = '開啟安裝目錄'; en = 'Open folder' }
  ok          = @{ 'zh-CN' = '确定'; 'zh-TW' = '確定'; en = 'OK' }
  needPath    = @{ 'zh-CN' = '请选择安装位置'; 'zh-TW' = '請選擇安裝位置'; en = 'Please choose an install location' }
  badPayload  = @{ 'zh-CN' = '安装包不完整：缺少 payload 目录（请重新下载）'; 'zh-TW' = '安裝包不完整：缺少 payload 目錄（請重新下載）'; en = 'Installer is incomplete: payload folder missing' }
  exists      = @{ 'zh-CN' = '该目录里已经有安装过的版本，将覆盖安装（设置会保留）'; 'zh-TW' = '該目錄裡已經有安裝過的版本，將覆蓋安裝（設定會保留）'; en = 'That folder already contains a copy; it will be overwritten (settings are kept)' }
}

function T([string]$key) {
  try {
    $m = $script:Str[$key]
    if ($m) {
      if ($m.ContainsKey($script:UILang)) { return [string]$m[$script:UILang] }
      if ($m.ContainsKey('zh-CN')) { return [string]$m['zh-CN'] }
    }
  } catch {}
  return $key
}

function New-Brush([string]$hex) {
  try { return New-Object System.Windows.Media.SolidColorBrush ([System.Windows.Media.ColorConverter]::ConvertFromString($hex)) }
  catch { return [System.Windows.Media.Brushes]::Gray }
}
function New-Text([string]$text, [double]$size, [string]$color = '#1c2333', [bool]$bold = $false) {
  $t = New-Object System.Windows.Controls.TextBlock
  $t.Text = $text
  $t.FontSize = $size
  $t.Foreground = New-Brush $color
  if ($bold) { $t.FontWeight = [System.Windows.FontWeights]::SemiBold }
  return $t
}

# ── 安装动作 ────────────────────────────────────────────────────────────────
function Install-App([string]$dir, [string]$lang, [bool]$desktop, [bool]$startmenu) {
  if (-not (Test-Path -LiteralPath $script:Payload)) { throw (T 'badPayload') }
  if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }

  # 1) 复制程序文件（覆盖升级，保留用户数据）
  Copy-Item -Path (Join-Path $script:Payload '*') -Destination $dir -Recurse -Force

  # 2) 启动器（VBS：无控制台窗口）
  $vbs = @'
Set sh = CreateObject("WScript.Shell")
p = CreateObject("Scripting.FileSystemObject").GetParentFolderName(WScript.ScriptFullName)
sh.Run "powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File """ & p & "\AIGirlsHub.ps1""", 0, False
'@
  $enc = New-Object System.Text.UTF8Encoding($false)
  [System.IO.File]::WriteAllText((Join-Path $dir '启动.vbs'), $vbs, $enc)

  # 3) 图标：安装包自带 app.ico 时直接用；否则从卡片头像生成
  $icoPath = Join-Path $dir 'app.ico'
  try {
    $png = Join-Path $dir 'icons\mimo.png'
    if ((-not (Test-Path -LiteralPath $icoPath)) -and (Test-Path -LiteralPath $png)) {
      $bmp = [System.Drawing.Image]::FromFile($png)
      $icon = [System.Drawing.Icon]::FromHandle($bmp.GetHicon())
      $fs = [System.IO.File]::Create($icoPath)
      $icon.Save($fs)
      $fs.Close()
      $bmp.Dispose()
    }
  } catch {}

  # 4) settings.json：保留已有配置，只更新语言
  $dataDir = Join-Path $env:LOCALAPPDATA $script:Name
  if (-not (Test-Path -LiteralPath $dataDir)) { New-Item -ItemType Directory -Path $dataDir -Force | Out-Null }
  $settingsFile = Join-Path $dataDir 'settings.json'
  $settings = $null
  try {
    if (Test-Path -LiteralPath $settingsFile) {
      $settings = (Get-Content -LiteralPath $settingsFile -Raw -Encoding UTF8) | ConvertFrom-Json
    }
  } catch {}
  if (-not $settings) {
    $enabled = [ordered]@{ neko = $false; kimi = $false; glm = $false; qwen = $false; grok = $false; whale = $false; xiaoke = $false; gptniang = $false; mimo = $true }
    $settings = [pscustomobject]@{ version = 1; apiKey = ''; enabled = $enabled; autoStartPet = $true; lang = $lang }
  } else {
    $settings | Add-Member -NotePropertyName lang -NotePropertyValue $lang -Force
  }
  [System.IO.File]::WriteAllText($settingsFile, (ConvertTo-Json $settings -Depth 8), $enc)

  # 5) 快捷方式
  $shell = New-Object -ComObject WScript.Shell
  $name = Localized-Name $lang
  if ($desktop) {
    $lnk = $shell.CreateShortcut((Join-Path ([Environment]::GetFolderPath('Desktop')) ($name + '.lnk')))
    $lnk.TargetPath = 'wscript.exe'
    $lnk.Arguments = '"' + (Join-Path $dir '启动.vbs') + '"'
    $lnk.WorkingDirectory = $dir
    if (Test-Path -LiteralPath $icoPath) { $lnk.IconLocation = $icoPath + ',0' }
    $lnk.Description = $name
    $lnk.Save()
  }
  if ($startmenu) {
    $smDir = Join-Path ([Environment]::GetFolderPath('Programs')) $name
    if (-not (Test-Path -LiteralPath $smDir)) { New-Item -ItemType Directory -Path $smDir -Force | Out-Null }
    $lnk2 = $shell.CreateShortcut((Join-Path $smDir ($name + '.lnk')))
    $lnk2.TargetPath = 'wscript.exe'
    $lnk2.Arguments = '"' + (Join-Path $dir '启动.vbs') + '"'
    $lnk2.WorkingDirectory = $dir
    if (Test-Path -LiteralPath $icoPath) { $lnk2.IconLocation = $icoPath + ',0' }
    $lnk2.Save()
    $un = Join-Path $dir '卸载.ps1'
    if (Test-Path -LiteralPath $un) {
      $lnk3 = $shell.CreateShortcut((Join-Path $smDir ('卸载 ' + $name + '.lnk')))
      $lnk3.TargetPath = 'powershell.exe'
      $lnk3.Arguments = '-NoProfile -ExecutionPolicy Bypass -File "' + $un + '"'
      $lnk3.WorkingDirectory = $dir
      $lnk3.Save()
    }
  }
  return $dir
}

# ── 静默安装 ────────────────────────────────────────────────────────────────
if ($Silent) {
  $dir = $InstallDir
  if (-not $dir) { $dir = Join-Path $env:LOCALAPPDATA ('Programs\' + (Localized-Name $script:UILang)) }
  $desktop = -not $NoDesktopShortcut
  $sm = -not $NoStartMenu
  try {
    Install-App $dir $script:UILang $desktop $sm | Out-Null
    Write-Output ('installed: ' + $dir + ' | lang=' + $script:UILang + ' | desktop=' + $desktop + ' | startmenu=' + $sm)
    if (-not $NoLaunch) { Start-Process -FilePath 'wscript.exe' -ArgumentList ('"' + (Join-Path $dir '启动.vbs') + '"') | Out-Null }
    exit 0
  } catch {
    Write-Output ('install failed: ' + $_.Exception.Message)
    exit 1
  }
}

# ── 图形界面 ────────────────────────────────────────────────────────────────
$script:ChosenDir = $InstallDir
$script:DoDesktop = $true
$script:DoStartMenu = $true
$script:DoLaunch = $true
$script:Reopen = $false
$script:Installed = $false

function Build-Window {
  $win = New-Object System.Windows.Window
  $win.Title = (T 'title')
  $win.Width = 620
  $win.Height = 400
  $win.WindowStartupLocation = [System.Windows.WindowStartupLocation]::CenterScreen
  $win.Background = New-Brush '#f4f6fb'
  $win.ResizeMode = [System.Windows.ResizeMode]::NoResize

  $grid = New-Object System.Windows.Controls.Grid
  $grid.Margin = New-Object System.Windows.Thickness(20)

  $head = New-Object System.Windows.Controls.StackPanel
  $head.Margin = New-Object System.Windows.Thickness(0, 0, 0, 12)
  $head.VerticalAlignment = [System.Windows.VerticalAlignment]::Top
  $h1 = New-Text (T 'title') 19 '#1c2333' $true
  [void]$head.Children.Add($h1)
  [void]$grid.Children.Add($head)

  $panel = New-Object System.Windows.Controls.StackPanel
  $panel.Margin = New-Object System.Windows.Thickness(0, 44, 0, 0)

  # 语言
  $langRow = New-Object System.Windows.Controls.StackPanel
  $langRow.Orientation = [System.Windows.Controls.Orientation]::Horizontal
  $langRow.Margin = New-Object System.Windows.Thickness(0, 0, 0, 10)
  $langLabel = New-Text (T 'langLbl') 13 '#2a2140' $true
  $langLabel.Width = 90
  $langLabel.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
  [void]$langRow.Children.Add($langLabel)
  $langBox = New-Object System.Windows.Controls.ComboBox
  $langBox.Width = 190
  $langBox.Height = 26
  [void]$langBox.Items.Add('简体中文')
  [void]$langBox.Items.Add('繁體中文')
  [void]$langBox.Items.Add('English')
  $idx = 0
  if ($script:UILang -eq 'zh-TW') { $idx = 1 } elseif ($script:UILang -eq 'en') { $idx = 2 }
  $script:LangBusy = $true
  $langBox.SelectedIndex = $idx
  $langBox.add_SelectionChanged({
    param($sender, $e)
    try {
      if ($script:LangBusy) { return }
      $codes = @('zh-CN', 'zh-TW', 'en')
      $i = [int]$sender.SelectedIndex
      if ($i -lt 0 -or $i -gt 2) { return }
      $script:UILang = $codes[$i]
      $script:Reopen = $true
      $script:Win.Close()
    } catch {}
  })
  [void]$langRow.Children.Add($langBox)

  # 安装位置
  $pathRow = New-Object System.Windows.Controls.StackPanel
  $pathRow.Orientation = [System.Windows.Controls.Orientation]::Horizontal
  $pathRow.Margin = New-Object System.Windows.Thickness(0, 0, 0, 10)
  $pathLabel = New-Text (T 'pathLbl') 13 '#2a2140' $true
  $pathLabel.Width = 90
  $pathLabel.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
  [void]$pathRow.Children.Add($pathLabel)
  $pathBox = New-Object System.Windows.Controls.TextBox
  $pathBox.Width = 340
  $pathBox.Height = 26
  $pathBox.FontSize = 12
  $pathBox.VerticalContentAlignment = [System.Windows.VerticalAlignment]::Center
  $pathBox.Text = if ($script:ChosenDir) { $script:ChosenDir } else { Join-Path $env:LOCALAPPDATA ('Programs\' + (Localized-Name $script:UILang)) }
  [void]$pathRow.Children.Add($pathBox)
  $browse = New-Object System.Windows.Controls.Button
  $browse.Content = (T 'browse')
  $browse.Width = 80
  $browse.Height = 26
  $browse.Margin = New-Object System.Windows.Thickness(8, 0, 0, 0)
  $browse.FontSize = 12
  $browse.add_Click({
    try {
      $dlg = New-Object System.Windows.Forms.FolderBrowserDialog
      $dlg.Description = (T 'pathLbl')
      $dlg.ShowNewFolderButton = $true
      if ($dlg.ShowDialog() -eq [System.Windows.Forms.DialogResult]::OK) {
        $script:ChosenDir = $dlg.SelectedPath
        $script:Reopen = $true
        $script:Win.Close()
      }
    } catch {}
  })
  [void]$pathRow.Children.Add($browse)
  [void]$panel.Children.Add($langRow)
  [void]$panel.Children.Add($pathRow)

  # 选项
  $cb1 = New-Object System.Windows.Controls.CheckBox
  $cb1.Content = (T 'desktop')
  $cb1.IsChecked = $script:DoDesktop
  $cb1.FontSize = 12
  $cb1.Margin = New-Object System.Windows.Thickness(90, 0, 0, 6)
  $cb1.add_Click({ param($s, $e) try { $script:DoDesktop = [bool]$s.IsChecked } catch {} })
  $cb2 = New-Object System.Windows.Controls.CheckBox
  $cb2.Content = (T 'startmenu')
  $cb2.IsChecked = $script:DoStartMenu
  $cb2.FontSize = 12
  $cb2.Margin = New-Object System.Windows.Thickness(90, 0, 0, 6)
  $cb2.add_Click({ param($s, $e) try { $script:DoStartMenu = [bool]$s.IsChecked } catch {} })
  $cb3 = New-Object System.Windows.Controls.CheckBox
  $cb3.Content = (T 'launchAfter')
  $cb3.IsChecked = $script:DoLaunch
  $cb3.FontSize = 12
  $cb3.Margin = New-Object System.Windows.Thickness(90, 0, 0, 6)
  $cb3.add_Click({ param($s, $e) try { $script:DoLaunch = [bool]$s.IsChecked } catch {} })
  [void]$panel.Children.Add($cb1)
  [void]$panel.Children.Add($cb2)
  [void]$panel.Children.Add($cb3)

  # 按钮
  $btnRow = New-Object System.Windows.Controls.StackPanel
  $btnRow.Orientation = [System.Windows.Controls.Orientation]::Horizontal
  $btnRow.Margin = New-Object System.Windows.Thickness(90, 14, 0, 0)
  $btnOk = New-Object System.Windows.Controls.Button
  $btnOk.Content = (T 'install')
  $btnOk.Width = 110
  $btnOk.Height = 30
  $btnOk.FontSize = 13
  $btnOk.IsDefault = $true
  $btnOk.add_Click({
    param($sender, $e)
    try {
      $dir = [string]$script:PathBox.Text
      if ([string]::IsNullOrWhiteSpace($dir)) {
        [System.Windows.MessageBox]::Show((T 'needPath'), (T 'title')) | Out-Null
        return
      }
      $script:ChosenDir = $dir
      $sender.IsEnabled = $false
      $script:Status.Text = (T 'installing')
      $script:Win.UpdateLayout()
      Install-App $dir $script:UILang $script:DoDesktop $script:DoStartMenu | Out-Null
      $script:Installed = $true
      if ($script:DoLaunch) {
        Start-Process -FilePath 'wscript.exe' -ArgumentList ('"' + (Join-Path $dir '启动.vbs') + '"') | Out-Null
      }
      $script:Win.Close()
    } catch {
      $script:Status.Text = $_.Exception.Message
      try { Add-Content -LiteralPath (Join-Path $env:TEMP 'hub-installer-error.log') -Value ((Get-Date -Format 'HH:mm:ss') + ' ' + $_.Exception.ToString()) -Encoding UTF8 } catch {}
    }
  })
  [void]$btnRow.Children.Add($btnOk)
  $btnCancel = New-Object System.Windows.Controls.Button
  $btnCancel.Content = (T 'cancel')
  $btnCancel.Width = 90
  $btnCancel.Height = 30
  $btnCancel.Margin = New-Object System.Windows.Thickness(10, 0, 0, 0)
  $btnCancel.FontSize = 13
  $btnCancel.add_Click({ param($s, $e) try { $script:Win.Close() } catch {} })
  [void]$btnRow.Children.Add($btnCancel)
  [void]$panel.Children.Add($btnRow)

  $status = New-Text '' 12 '#c0392b'
  $status.Margin = New-Object System.Windows.Thickness(0, 12, 0, 0)
  [void]$panel.Children.Add($status)

  [void]$grid.Children.Add($panel)
  $win.Content = $grid

  if ($UiSmokeSeconds -gt 0) {
    $win.Add_Loaded({
      try {
        $tm = New-Object System.Windows.Threading.DispatcherTimer
        $tm.Interval = [TimeSpan]::FromSeconds($UiSmokeSeconds)
        $tm.add_Tick({ param($s2, $e2) try { $s2.Stop(); Write-Output ('UI SMOKE ok: title=' + $script:Win.Title + ' | path=' + $script:PathBox.Text); $script:Win.Close() } catch {} })
        $tm.Start()
      } catch {}
    })
  }

  $script:PathBox = $pathBox
  try { $btnOk.Focus() | Out-Null } catch {}
  $script:Status = $status
  $script:LangBox = $langBox
  $script:LangBusy = $false
  $win.Add_Loaded({ try { $script:LangBusy = $false } catch {} })
  return $win
}

while ($true) {
  $script:Reopen = $false
  $w = Build-Window
  if ($w -isnot [System.Windows.Window]) {
    $w = @($w) | Where-Object { $_ -is [System.Windows.Window] } | Select-Object -Last 1
  }
  $script:Win = $w
  if ($script:Win -isnot [System.Windows.Window]) { throw 'installer window build failed' }
  [void]$script:Win.ShowDialog()
  if ($script:Reopen) { continue }
  break
}

if ($script:Installed) {
  $dir = [string]$script:ChosenDir
  $msg = (T 'done') + "`n`n" + (T 'doneHint') + "`n`n" + $dir
  $res = [System.Windows.MessageBox]::Show($msg, (T 'title'), [System.Windows.MessageBoxButton]::OK)
  try { Start-Process -FilePath 'explorer.exe' -ArgumentList ('"' + $dir + '"') | Out-Null } catch {}
}
