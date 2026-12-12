param(
  [string]$Target = '',
  [switch]$Silent
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
[System.Windows.Forms.Application]::EnableVisualStyles()

$version = 'F0.0.2-alpha'
$here = $PSScriptRoot
$payload = Join-Path $here 'payload'
if (-not (Test-Path $payload)) { $payload = $here }
$exeName = 'AIGirlsHubNext.exe'

if (-not $Target) {
  if (Test-Path 'D:\') { $Target = 'D:\AI娘集中营-F0' }
  else { $Target = Join-Path $env:LOCALAPPDATA 'AI娘集中营-F0' }
}

function New-Font([double]$size, [string]$name = '', [bool]$bold = $false) {
  if ([string]::IsNullOrWhiteSpace($name)) { $name = 'Microsoft YaHei UI' }
  $style = if ($bold) { [System.Drawing.FontStyle]::Bold } else { [System.Drawing.FontStyle]::Regular }
  return New-Object System.Drawing.Font($name, $size, $style)
}

function Do-Install([string]$dir, [bool]$shortcut, [bool]$launch) {
  New-Item -ItemType Directory -Path $dir -Force | Out-Null
  if (Test-Path (Join-Path $dir $exeName)) {
    Get-ChildItem -LiteralPath $dir -Force | Where-Object { $_.Name -ne 'uninstall.ps1' } |
      Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
  }
  Copy-Item (Join-Path $payload '*') $dir -Recurse -Force

  $exe = Join-Path $dir $exeName
  $shell = New-Object -ComObject WScript.Shell
  if ($shortcut) {
    $desk = [Environment]::GetFolderPath('Desktop')
    $lnk = $shell.CreateShortcut((Join-Path $desk 'AI娘集中营 F0.lnk'))
    $lnk.TargetPath = $exe
    $lnk.WorkingDirectory = $dir
    $lnk.Description = 'AI娘集中营 独立版 F0'
    $lnk.Save()

    $start = Join-Path ([Environment]::GetFolderPath('Programs')) 'AI娘集中营 F0.lnk'
    $lnk2 = $shell.CreateShortcut($start)
    $lnk2.TargetPath = $exe
    $lnk2.WorkingDirectory = $dir
    $lnk2.Save()
  }

  $reg = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\AIGirlsHub-F0'
  New-Item -Path $reg -Force | Out-Null
  Set-ItemProperty -Path $reg -Name DisplayName -Value 'AI娘集中营 F0'
  Set-ItemProperty -Path $reg -Name DisplayVersion -Value $version
  Set-ItemProperty -Path $reg -Name InstallLocation -Value $dir
  Set-ItemProperty -Path $reg -Name DisplayIcon -Value $exe
  Set-ItemProperty -Path $reg -Name Publisher -Value '阴阳同盟'
  $uninst = Join-Path $dir '卸载.bat'
  if (Test-Path $uninst) { Set-ItemProperty -Path $reg -Name UninstallString -Value ('"' + $uninst + '"') }

  if ($launch) { Start-Process -FilePath $exe -WorkingDirectory $dir }
}

if ($Silent) {
  Do-Install $Target $false $false
  exit 0
}

# ── 安装向导 ───────────────────────────────────────────────
$form = New-Object System.Windows.Forms.Form
$form.Text = "AI娘集中营 $version · 安装程序"
$form.Size = New-Object System.Drawing.Size(560, 360)
$form.StartPosition = 'Manual'
$form.Location = New-Object System.Drawing.Point(320, 200)
$form.TopMost = $true
$form.FormBorderStyle = 'FixedDialog'
$form.MaximizeBox = $false
$form.MinimizeBox = $false
$form.BackColor = [System.Drawing.Color]::FromArgb(246, 248, 252)

$title = New-Object System.Windows.Forms.Label
$title.Text = 'AI娘集中营 · 独立版'
$title.Font = New-Font 17 $null $true
$title.AutoSize = $true
$title.Location = New-Object System.Drawing.Point(26, 20)
$form.Controls.Add($title)

$sub = New-Object System.Windows.Forms.Label
$sub.Text = "$version（Avalonia / Skia）· 自包含安装，无需预装 .NET"
$sub.Font = New-Font 9.5
$sub.ForeColor = [System.Drawing.Color]::FromArgb(90, 105, 125)
$sub.AutoSize = $true
$sub.Location = New-Object System.Drawing.Point(28, 56)
$form.Controls.Add($sub)

$lblPath = New-Object System.Windows.Forms.Label
$lblPath.Text = '安装位置'
$lblPath.Font = New-Font 9.5
$lblPath.AutoSize = $true
$lblPath.Location = New-Object System.Drawing.Point(28, 100)
$form.Controls.Add($lblPath)

$txtPath = New-Object System.Windows.Forms.TextBox
$txtPath.Font = New-Font 9.5
$txtPath.Location = New-Object System.Drawing.Point(100, 96)
$txtPath.Size = New-Object System.Drawing.Size(340, 26)
$txtPath.Text = $Target
$form.Controls.Add($txtPath)

$btnBrowse = New-Object System.Windows.Forms.Button
$btnBrowse.Text = '浏览…'
$btnBrowse.Font = New-Font 9
$btnBrowse.Location = New-Object System.Drawing.Point(448, 95)
$btnBrowse.Size = New-Object System.Drawing.Size(86, 28)
$btnBrowse.Add_Click({
  $dlg = New-Object System.Windows.Forms.FolderBrowserDialog
  $dlg.Description = '选择安装目录'
  $dlg.SelectedPath = $txtPath.Text
  if ($dlg.ShowDialog() -eq 'OK') { $txtPath.Text = $dlg.SelectedPath }
})
$form.Controls.Add($btnBrowse)

$chkShortcut = New-Object System.Windows.Forms.CheckBox
$chkShortcut.Text = '创建桌面和开始菜单快捷方式'
$chkShortcut.Font = New-Font 9.5
$chkShortcut.Checked = $true
$chkShortcut.AutoSize = $true
$chkShortcut.Location = New-Object System.Drawing.Point(100, 138)
$form.Controls.Add($chkShortcut)

$chkLaunch = New-Object System.Windows.Forms.CheckBox
$chkLaunch.Text = '安装完成后立即启动'
$chkLaunch.Font = New-Font 9.5
$chkLaunch.Checked = $true
$chkLaunch.AutoSize = $true
$chkLaunch.Location = New-Object System.Drawing.Point(100, 166)
$form.Controls.Add($chkLaunch)

$status = New-Object System.Windows.Forms.Label
$status.Text = ''
$status.Font = New-Font 9
$status.ForeColor = [System.Drawing.Color]::FromArgb(60, 120, 90)
$status.AutoSize = $true
$status.Location = New-Object System.Drawing.Point(28, 210)
$form.Controls.Add($status)

$btnInstall = New-Object System.Windows.Forms.Button
$btnInstall.Text = '开始安装'
$btnInstall.Font = New-Font 10.5 $null $true
$btnInstall.Size = New-Object System.Drawing.Size(130, 38)
$btnInstall.Location = New-Object System.Drawing.Point(286, 262)
$btnInstall.BackColor = [System.Drawing.Color]::FromArgb(46, 138, 230)
$btnInstall.ForeColor = [System.Drawing.Color]::White
$btnInstall.FlatStyle = 'Flat'
$btnInstall.Add_Click({
  $dir = $txtPath.Text.Trim()
  if ([string]::IsNullOrWhiteSpace($dir)) {
    [System.Windows.Forms.MessageBox]::Show('请填写安装位置。', '提示') | Out-Null
    return
  }
  $btnInstall.Enabled = $false
  $btnInstall.Text = '安装中…'
  $status.Text = '正在安装，请稍候…'
  $form.Refresh()
  try {
    Do-Install $dir $chkShortcut.Checked $chkLaunch.Checked
    $status.Text = '安装完成：' + $dir
    [System.Windows.Forms.MessageBox]::Show("安装完成！`n`n位置：$dir", 'AI娘集中营 F0', 'OK', 'Information') | Out-Null
    $form.Close()
  } catch {
    $btnInstall.Enabled = $true
    $btnInstall.Text = '重新安装'
    $status.Text = '安装失败'
    [System.Windows.Forms.MessageBox]::Show(('安装失败：' + $_.Exception.Message), '错误', 'OK', 'Error') | Out-Null
  }
})
$form.Controls.Add($btnInstall)

$btnCancel = New-Object System.Windows.Forms.Button
$btnCancel.Text = '取消'
$btnCancel.Font = New-Font 9.5
$btnCancel.Size = New-Object System.Drawing.Size(86, 38)
$btnCancel.Location = New-Object System.Drawing.Point(432, 262)
$btnCancel.Add_Click({ $form.Close() })
$form.Controls.Add($btnCancel)

$form.Add_Shown({ $form.Activate() })
[void]$form.ShowDialog()
