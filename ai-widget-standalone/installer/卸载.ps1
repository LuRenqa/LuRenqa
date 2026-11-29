# AI娘集中营 · 卸载程序（由安装程序放进安装目录）
param([switch]$Silent, [switch]$KeepData)
Add-Type -AssemblyName System.Windows.Forms, PresentationFramework

$dir = $PSScriptRoot
$parent = Split-Path -Parent $dir
$dataDir = Join-Path $env:LOCALAPPDATA 'AI娘集中营'

function Detect-Lang {
  try {
    $n = [System.Globalization.CultureInfo]::InstalledUICulture.Name
    if ($n -match '^(zh-TW|zh-HK|zh-MO|zh-Hant)') { return 'zh-TW' }
    if ($n -match '^zh') { return 'zh-CN' }
    if ($n -match '^en') { return 'en' }
  } catch {}
  return 'zh-CN'
}
$lang = Detect-Lang
try {
  $sf = Join-Path $dataDir 'settings.json'
  if (Test-Path -LiteralPath $sf) {
    $s = (Get-Content -LiteralPath $sf -Raw -Encoding UTF8) | ConvertFrom-Json
    if ($s.lang -in @('zh-CN', 'zh-TW', 'en')) { $lang = [string]$s.lang }
  }
} catch {}

$msg = @{
  'zh-CN' = @{ title = '卸载 AI娘集中营'; ask = '确定要卸载「AI娘集中营 独立版」吗？' + "`n`n" + '点「是」保留设置与日志（%LOCALAPPDATA%\AI娘集中营），点「否」连设置一起删除。'; done = '已卸载。'; err = '卸载时出错：' }
  'zh-TW' = @{ title = '解除安裝 AI娘集中營'; ask = '確定要解除安裝「AI娘集中營 獨立版」嗎？' + "`n`n" + '點「是」保留設定與日誌（%LOCALAPPDATA%\AI娘集中营），點「否」連設定一起刪除。'; done = '已解除安裝。'; err = '解除安裝時發生錯誤：' }
  en = @{ title = 'Uninstall AI Girls Hub'; ask = 'Remove "AI Girls Hub (Standalone)"?' + "`n`n" + 'Yes = keep settings and logs, No = delete them too.'; done = 'Uninstalled.'; err = 'Uninstall failed: ' }
}
$t = $msg[$lang]

try {
  if (-not $Silent) {
    $res = [System.Windows.MessageBox]::Show($t.ask, $t.title, [System.Windows.MessageBoxButton]::YesNoCancel)
    if ($res -eq [System.Windows.MessageBoxResult]::Cancel) { exit 0 }
    if ($res -eq [System.Windows.MessageBoxResult]::No) { $KeepData = $false } else { $KeepData = $true }
  }

  # 1) 结束程序与桌宠进程
  try {
    # 只杀「主程序 / 桌宠 / 启动器」，并排除自己（否则会把自己 taskkill 掉）
    Get-CimInstance Win32_Process -Filter "Name='powershell.exe' OR Name='wscript.exe'" -ErrorAction SilentlyContinue |
      Where-Object {
        $_.ProcessId -ne $PID -and
        $_.CommandLine -and
        $_.CommandLine -like ('*' + $dir + '*') -and
        $_.CommandLine -match '(AIGirlsHub\.ps1|AI娘集中营\.ps1|desktop-pet\.ps1|启动\.vbs)'
      } |
      ForEach-Object { & taskkill /PID ([string]$_.ProcessId) /T /F 2>$null | Out-Null }
  } catch {}

  # 2) 删除快捷方式（三种语言命名都清）
  $shell = New-Object -ComObject WScript.Shell
  $desktop = [Environment]::GetFolderPath('Desktop')
  $programs = [Environment]::GetFolderPath('Programs')
  foreach ($n in @('AI娘集中营', 'AI娘集中營', 'AI Girls Hub')) {
    $lnk = Join-Path $desktop ($n + '.lnk')
    if (Test-Path -LiteralPath $lnk) { Remove-Item -LiteralPath $lnk -Force -ErrorAction SilentlyContinue }
    $smDir = Join-Path $programs $n
    if (Test-Path -LiteralPath $smDir) { Remove-Item -LiteralPath $smDir -Recurse -Force -ErrorAction SilentlyContinue }
  }

  # 3) 删除数据（可选）
  if (-not $KeepData -and (Test-Path -LiteralPath $dataDir)) {
    Remove-Item -LiteralPath $dataDir -Recurse -Force -ErrorAction SilentlyContinue
  }

  # 4) 删除安装目录（延迟到本进程退出后，用 cmd 删）
  $cmd = 'ping -n 3 127.0.0.1 >nul & rmdir /s /q "' + $dir + '"'
  Start-Process -FilePath 'cmd.exe' -ArgumentList ('/c ' + $cmd) -WindowStyle Hidden | Out-Null

  if (-not $Silent) { [System.Windows.MessageBox]::Show($t.done, $t.title) | Out-Null }
  exit 0
} catch {
  if (-not $Silent) { [System.Windows.MessageBox]::Show(($t.err + $_.Exception.Message), $t.title) | Out-Null }
  exit 1
}
