param(
  [switch]$Silent,
  [switch]$RemoveConfig
)

$ErrorActionPreference = 'Continue'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
[System.Windows.Forms.Application]::EnableVisualStyles()

$here = $PSScriptRoot
$appName = 'AI娘集中营 F0'
$configDir = Join-Path $env:LOCALAPPDATA 'AI娘集中营'

function Do-Uninstall([bool]$removeConfig) {
  Get-Process AIGirlsHubNext -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue

  $desk = Join-Path ([Environment]::GetFolderPath('Desktop')) 'AI娘集中营 F0.lnk'
  if (Test-Path $desk) { Remove-Item $desk -Force -ErrorAction SilentlyContinue }
  $start = Join-Path ([Environment]::GetFolderPath('Programs')) 'AI娘集中营 F0.lnk'
  if (Test-Path $start) { Remove-Item $start -Force -ErrorAction SilentlyContinue }

  $reg = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\AIGirlsHub-F0'
  if (Test-Path $reg) { Remove-Item $reg -Recurse -Force -ErrorAction SilentlyContinue }

  if ($removeConfig -and (Test-Path $configDir)) {
    Remove-Item $configDir -Recurse -Force -ErrorAction SilentlyContinue
  }

  $target = $here
  Start-Process -FilePath 'cmd.exe' -ArgumentList @('/c', 'ping 127.0.0.1 -n 3 >nul & rmdir /s /q "' + $target + '"') -WindowStyle Hidden
}

if ($Silent) {
  Do-Uninstall ($RemoveConfig.IsPresent)
  exit 0
}

$form = New-Object System.Windows.Forms.Form
$form.Text = "$appName · 卸载程序"
$form.Size = New-Object System.Drawing.Size(520, 250)
$form.StartPosition = 'Manual'
$form.Location = New-Object System.Drawing.Point(360, 220)
$form.TopMost = $true
$form.FormBorderStyle = 'FixedDialog'
$form.MaximizeBox = $false
$form.MinimizeBox = $false
$form.BackColor = [System.Drawing.Color]::FromArgb(246, 248, 252)

$title = New-Object System.Windows.Forms.Label
$title.Text = "卸载 $appName"
$title.Font = New-Object System.Drawing.Font('Microsoft YaHei UI', 16, [System.Drawing.FontStyle]::Bold)
$title.AutoSize = $true
$title.Location = New-Object System.Drawing.Point(24, 18)
$form.Controls.Add($title)

$info = New-Object System.Windows.Forms.Label
$info.Text = "将从以下目录移除程序：`n$here"
$info.Font = New-Object System.Drawing.Font('Microsoft YaHei UI', 9.5)
$info.ForeColor = [System.Drawing.Color]::FromArgb(90, 105, 125)
$info.AutoSize = $true
$info.Location = New-Object System.Drawing.Point(26, 62)
$form.Controls.Add($info)

$chkConfig = New-Object System.Windows.Forms.CheckBox
$chkConfig.Text = '同时删除用户配置与性能报告（不可恢复）'
$chkConfig.Font = New-Object System.Drawing.Font('Microsoft YaHei UI', 9.5)
$chkConfig.AutoSize = $true
$chkConfig.Location = New-Object System.Drawing.Point(26, 120)
$form.Controls.Add($chkConfig)

$btnYes = New-Object System.Windows.Forms.Button
$btnYes.Text = '卸载'
$btnYes.Font = New-Object System.Drawing.Font('Microsoft YaHei UI', 10.5, [System.Drawing.FontStyle]::Bold)
$btnYes.Size = New-Object System.Drawing.Size(110, 36)
$btnYes.Location = New-Object System.Drawing.Point(250, 165)
$btnYes.BackColor = [System.Drawing.Color]::FromArgb(214, 82, 82)
$btnYes.ForeColor = [System.Drawing.Color]::White
$btnYes.FlatStyle = 'Flat'
$btnYes.Add_Click({
  $r = [System.Windows.Forms.MessageBox]::Show('确定要卸载吗？', '确认卸载', 'YesNo', 'Question')
  if ($r -ne 'Yes') { return }
  $btnYes.Enabled = $false
  try {
    Do-Uninstall $chkConfig.Checked
    [System.Windows.Forms.MessageBox]::Show('卸载完成。', $appName, 'OK', 'Information') | Out-Null
    $form.Close()
  } catch {
    [System.Windows.Forms.MessageBox]::Show(('卸载失败：' + $_.Exception.Message), '错误', 'OK', 'Error') | Out-Null
    $btnYes.Enabled = $true
  }
})
$form.Controls.Add($btnYes)

$btnNo = New-Object System.Windows.Forms.Button
$btnNo.Text = '取消'
$btnNo.Font = New-Object System.Drawing.Font('Microsoft YaHei UI', 9.5)
$btnNo.Size = New-Object System.Drawing.Size(86, 36)
$btnNo.Location = New-Object System.Drawing.Point(376, 165)
$btnNo.Add_Click({ $form.Close() })
$form.Controls.Add($btnNo)

$form.Add_Shown({ $form.Activate() })
[void]$form.ShowDialog()
