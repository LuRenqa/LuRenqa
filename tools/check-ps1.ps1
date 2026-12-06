# =============================================================================
# check-ps1.ps1 - parse check for every shipped PowerShell script
# -----------------------------------------------------------------------------
# Uses the real PowerShell parser (no execution), so BOM/CRLF/syntax mistakes
# are caught before packaging.
#
#   powershell -File tools\check-ps1.ps1
#   powershell -File tools\check-ps1.ps1 -Path ai-widget-standalone\desktop-pet.ps1
# =============================================================================
param(
  [string[]]$Path
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot

if (-not $Path -or $Path.Count -eq 0) {
  $Path = @(
    'ai-widget-standalone\desktop-pet.ps1',
    'ai-widget-standalone\AIGirlsHub.ps1',
    'ai-widget-standalone\installer\install.ps1',
    'ai-widget-standalone\installer\build-exe.ps1',
    'ai-widget-standalone\pack.ps1',
    'dsh-ai-widget-hub\assets\desktop-pet.ps1',
    'dsh-ai-widget-hub\assets\fps-monitor.ps1',
    'tools\measure-mem.ps1'
  ) | ForEach-Object { Join-Path $repo $_ }
}

$fail = 0
foreach ($f in $Path) {
  if (-not (Test-Path -LiteralPath $f)) {
    [Console]::Out.WriteLine(('MISSING  ' + $f))
    $fail++
    continue
  }
  $tokens = $null
  $errors = $null
  $bytes = [System.IO.File]::ReadAllBytes($f)
  try {
    [void][System.Management.Automation.Language.Parser]::ParseFile($f, [ref]$tokens, [ref]$errors)
  } catch {
    [Console]::Out.WriteLine(('FAIL     ' + $f + ' : ' + $_.Exception.Message))
    $fail++
    continue
  }
  $hasBom = ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF)
  $name = Split-Path -Leaf $f
  if ($errors -and $errors.Count -gt 0) {
    [Console]::Out.WriteLine(('FAIL     {0}  ({1} errors)' -f $name, $errors.Count))
    $errors | Select-Object -First 5 | ForEach-Object {
      [Console]::Out.WriteLine(('           line {0}: {1}' -f $_.Extent.StartLineNumber, $_.Message))
    }
    $fail++
  } else {
    # BOM 规则：含非 ASCII（中文）的 .ps1 没有 BOM，PowerShell 5.1 会按 ANSI 读 → 乱码甚至解析失败
    $hasNonAscii = $false
    foreach ($byte in $bytes) { if ($byte -gt 127) { $hasNonAscii = $true; break } }
    if (-not $hasBom -and $hasNonAscii) {
      [Console]::Out.WriteLine(('FAIL     {0}  [UTF-8 without BOM, contains non-ASCII]' -f $name))
      $fail++
    } else {
      [Console]::Out.WriteLine(('OK       {0}' -f $name))
    }
  }
}

if ($fail -gt 0) {
  [Console]::Out.WriteLine(('--- {0} file(s) failed ---' -f $fail))
  exit 1
}
[Console]::Out.WriteLine('--- all scripts parse cleanly ---')
exit 0
