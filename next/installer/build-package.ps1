# ============================================================================
# F0.0.5-alpha 打包：把 R2R 单文件发布 + 素材 + 安装/卸载脚本 组装成发布目录
# 用法：powershell -ExecutionPolicy Bypass -File build-package.ps1 [-SkipPublish]
# ============================================================================
param(
  [switch]$SkipPublish,
  [string]$DotnetRoot = 'C:\dotnet\sdk-x'
)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$next = Split-Path -Parent $here
$proj = Join-Path $next 'AIGirlsHubNext'
$dist = Join-Path $next 'dist'
$out = Join-Path $dist 'F0.0.5-alpha'
$assetsSrc = 'D:\AI娘集中营'

if (-not $SkipPublish) {
  Write-Host '== dotnet publish (framework-dependent, single-file) =='
  $env:DOTNET_ROOT = $DotnetRoot
  $env:PATH = "$DotnetRoot;$env:PATH"
  Push-Location $proj
  try {
    & dotnet publish -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=true -o (Join-Path $dist 'f0-pkg') | Out-Host
    if ($LASTEXITCODE -ne 0) { throw ('publish 失败: ' + $LASTEXITCODE) }
  } finally { Pop-Location }
}

Write-Host '== 组装发布目录 =='
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory -Path $out -Force | Out-Null
$pkg = Join-Path $dist 'f0-pkg'
if (-not (Test-Path $pkg)) { throw ('找不到发布目录：' + $pkg + '（先不带 -SkipPublish 跑一次）') }
Copy-Item (Join-Path $pkg '*') $out -Recurse -Force

$assetsOut = Join-Path $out 'assets'
New-Item -ItemType Directory -Path $assetsOut -Force | Out-Null
foreach ($sub in @('esports', 'icons', 'lhm')) {
  $src = Join-Path $assetsSrc $sub
  if (Test-Path $src) { Copy-Item $src (Join-Path $assetsOut $sub) -Recurse -Force }
  else { Write-Warning ('缺少素材目录：' + $src) }
}
# ship normal pet art (form1/form2)
$widgetsOut = Join-Path $assetsOut 'widgets'
foreach ($id in @('whale','neko','glm','grok','kimi','qwen','mimo','gptniang','xiaoke')) {
  $srcDir = Join-Path $assetsSrc (Join-Path 'widgets' (Join-Path $id 'assets'))
  if (-not (Test-Path $srcDir)) { continue }
  $dstDir = Join-Path $widgetsOut (Join-Path $id 'assets')
  New-Item -ItemType Directory -Path $dstDir -Force | Out-Null
  foreach ($f in @(($id + '1.png'), 'DSniang1.png', ($id + '2.png'))) {
    $srcF = Join-Path $srcDir $f
    if (Test-Path $srcF) { Copy-Item $srcF $dstDir -Force }
  }
  # 点击音效素材（mp3/wav）
  foreach ($af in @(Get-ChildItem -LiteralPath $srcDir -File -ErrorAction SilentlyContinue | Where-Object { $_.Extension -match '\.(mp3|wav)$' })) {
    Copy-Item $af.FullName $dstDir -Force
  }
}

# 角色壁纸（仓库自带）：Assets/backgrounds/*.png -> assets/backgrounds
$bgRepo = Join-Path (Split-Path -Parent $here) (Join-Path 'AIGirlsHubNext' (Join-Path 'Assets' 'backgrounds'))
if (Test-Path $bgRepo) {
  $bgDst = Join-Path $assetsOut 'backgrounds'
  New-Item -ItemType Directory -Path $bgDst -Force | Out-Null
  Copy-Item (Join-Path $bgRepo '*.png') $bgDst -Force
}

$mutter = Join-Path $assetsSrc 'mutter-lines.txt'
if (Test-Path $mutter) { Copy-Item $mutter $assetsOut -Force }

Copy-Item (Join-Path $here 'install.ps1') $out -Force
Copy-Item (Join-Path $here 'setup.ps1') $out -Force
Copy-Item (Join-Path $here 'uninstall.ps1') $out -Force
Copy-Item (Join-Path $here '安装.bat') $out -Force
Copy-Item (Join-Path $here '卸载.bat') $out -Force
Copy-Item (Join-Path $here 'README-安装说明.txt') $out -Force

$size = [math]::Round(((Get-ChildItem $out -Recurse -File | Measure-Object Length -Sum).Sum) / 1MB, 1)
Write-Host ("发布目录：$out  （{0} MB）" -f $size)
