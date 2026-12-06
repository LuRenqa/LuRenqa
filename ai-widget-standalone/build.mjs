/**
 * 独立版宠物脚本生成器
 * ============================================================================
 * 从 DSH 插件的 assets/desktop-pet.ps1 生成「去 DSH 化」的 desktop-pet.ps1：
 *   · 删掉文本框里的「本次消耗 / 今日消耗」两行（需要 DSH 会话数据）
 *   · 删掉菜单里的「记账（余额 / 今日消耗）」按钮与整页记账窗口（DSH 账本）
 *   · 删掉菜单里的「切换专属背景」按钮（那是 DSH 页面背景，独立版没有宿主窗口）
 *   · 删掉 DSH 的 authUrl 会话预取
 *   · 顶部注释标注独立版
 * 用法：node build.mjs        生成 desktop-pet.ps1
 *      node build.mjs --check  只校验是否与源同步
 */
import fs from 'node:fs'
import path from 'node:path'

const ROOT = path.resolve(path.dirname(new URL(import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, '$1')), '..')
const SRC = path.join(ROOT, 'dsh-ai-widget-hub', 'assets', 'desktop-pet.ps1')
const OUT = path.join(ROOT, 'ai-widget-standalone', 'desktop-pet.ps1')

let src = fs.readFileSync(SRC, 'utf8')
const crlf = src.includes('\r\n')
let s = crlf ? src.replace(/\r\n/g, '\n') : src
const applied = []

function must(cond, what) {
  if (!cond) throw new Error('补丁锚点缺失：' + what)
}
function cut(startMarker, endMarker, label) {
  const i = s.indexOf(startMarker)
  must(i >= 0, label + ' (start)')
  const j = s.indexOf(endMarker, i)
  must(j > i, label + ' (end)')
  s = s.slice(0, i) + s.slice(j)
  applied.push(label)
}
function replaceOnce(from, to, label) {
  const i = s.indexOf(from)
  must(i >= 0, label)
  s = s.slice(0, i) + to + s.slice(i + from.length)
  applied.push(label)
}

// ── 1. 文件头注释：标注独立版 ───────────────────────────────────────────────
replaceOnce(
  '# DSH AI娘集中营 - 桌面挂件助手（单文件，随插件分发，不需要额外安装）',
  '# AI娘集中营 独立版 - 桌面挂件助手（单文件；不依赖 DeepSeek Harness）\n# 由 ..\\dsh-ai-widget-hub\\assets\\desktop-pet.ps1 生成，改动请改源文件后运行 node build.mjs 重新生成。',
  'header',
)

// ── 2. 删文本框「本次消耗」块（DSH 每轮消耗） ───────────────────────────────
cut(
  "    $turnText = '本次消耗 —'",
  '    if ($null -ne $data.today) {',
  'drop turn row (update)',
)
// 删文本框「今日消耗」块
cut(
  '    if ($null -ne $data.today) {',
  '  } catch {}\n}\n\nfunction Apply-PetLayout',
  'drop today row (update)',
)

// ── 3. Apply-PetLayout：删两行字号 ─────────────────────────────────────────
replaceOnce(
  '    $st.TxtToday.FontSize = [math]::Max(9, $font - 1.5)\n    if ($st.TxtTurn) { $st.TxtTurn.FontSize = [math]::Max(9, $font - 1.5) }\n',
  '',
  'drop turn/today font lines',
)

// ── 4. Show-Info：删两行可见性 ─────────────────────────────────────────────
replaceOnce(
  '      $st.TxtToday.Visibility = [System.Windows.Visibility]::Collapsed\n      if ($st.TxtTurn) { $st.TxtTurn.Visibility = [System.Windows.Visibility]::Collapsed }\n',
  '',
  'drop today/turn visibility (collapsed)',
)
replaceOnce(
  '      $st.TxtToday.Visibility = [System.Windows.Visibility]::Visible\n      if ($st.TxtTurn) { $st.TxtTurn.Visibility = [System.Windows.Visibility]::Visible }\n',
  '',
  'drop today/turn visibility (visible)',
)

// ── 5. 文本框控件创建：删 txtToday / txtTurn ───────────────────────────────
cut(
  '  $txtToday = New-Object System.Windows.Controls.TextBlock',
  '  $txtMutter',
  'drop today/turn controls',
)

// ── 6. 状态表：删两个字段 ──────────────────────────────────────────────────
replaceOnce(
  'TxtToday = $txtToday; TxtTurn = $txtTurn; ',
  '',
  'drop today/turn state fields',
)

// ── 7. 菜单：保留「记账」按钮（独立版现在也有余额/今日消耗数据）────────────
// （原来这里会 cut 掉记账按钮；按设计稿恢复）

// ── 8. 菜单：删「切换专属背景」按钮（DSH 页面背景） ────────────────────────
cut(
  "    $btnBg = New-RoundButton ('切换至「' + [string]$st.Cfg.name + '」专属背景')",
  "    $btnVoice = New-RoundButton '语音（即将推出）'",
  'drop wallpaper menu button',
)

// ── 9. 菜单按钮顺序表：去掉已删的「切换背景」，保留记账 ───────────────────
replaceOnce(
  '    foreach ($mb in @($btnForm, $btnEsports, $btnParticles, $btnBook, $btnSound, $btnMutterSet, $btnBg, $btnVoice, $btnLang, $btnMutter, $btnClose)) {',
  '    foreach ($mb in @($btnForm, $btnEsports, $btnParticles, $btnBook, $btnSound, $btnMutterSet, $btnVoice, $btnLang, $btnMutter, $btnClose)) {',
  'menu button order',
)

// ── 10. 保留 Open-Accounting（记账窗口），独立版要用 ───────────────────────

// ── 11. 删 DSH 会话预取（authUrl） ─────────────────────────────────────────
replaceOnce(
  "    if (-not [string]::IsNullOrWhiteSpace([string]$cfg.authUrl)) { Ensure-Session ([string]$cfg.authUrl) }\n",
  '',
  'drop authUrl prefetch',
)

// ── 11.5 资源根：独立版目录或同级 DSH 插件目录（dist 自带，仓库里开发时借用） ──
const ASSET_ROOT_SNIPPET = [
  "Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase, System.Xaml, System.Windows.Forms, System.Drawing",
  "",
  "# 资源根：本目录（打包后的 dist）优先；仓库里开发时退回同级插件目录的 assets",
  "$script:AssetRoot = $PSScriptRoot",
  "if (-not (Test-Path -LiteralPath (Join-Path $script:AssetRoot 'lhm'))) {",
  "  $alt = Join-Path $PSScriptRoot '..\\dsh-ai-widget-hub\\assets'",
  "  if (Test-Path -LiteralPath $alt) { $script:AssetRoot = $alt }",
  "}",
].join('\n')
replaceOnce(
  "Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase, System.Xaml, System.Windows.Forms, System.Drawing",
  ASSET_ROOT_SNIPPET,
  'asset root resolution',
)
replaceOnce("Join-Path $PSScriptRoot 'lhm'", "Join-Path $script:AssetRoot 'lhm'", 'lhm path')
replaceOnce("Join-Path $PSScriptRoot 'presentmon\\PresentMon.exe'", "Join-Path $script:AssetRoot 'presentmon\\PresentMon.exe'", 'presentmon path')
replaceOnce("Join-Path $PSScriptRoot 'fps-monitor.ps1'", "Join-Path $script:AssetRoot 'fps-monitor.ps1'", 'fps-monitor path')

// ── 11.8 单实例互斥量改名：独立版与 DSH 版桌宠可以并存 ──────────────────
replaceOnce(
  "'Global\\DshAiHubDesktopPetHelper'",
  "'Global\\AiWidgetStandaloneDesktopPet'",
  'mutex name',
)

// ── 11.9 语言（i18n）：桌宠信息框 / 菜单 / 性能监控窗口标题 —— zh-CN / zh-TW / en ──
const I18N_SNIPPET = [
  '',
  '# ===== 语言（独立版主程序在配置里下发 lang：zh-CN / zh-TW / en）=====',
  "$script:Lang = 'zh-CN'",
  '$script:Strings = @{',
  "  balance     = @{ 'zh-CN' = '余额 ';        'zh-TW' = '餘額 ';          en = 'Balance ' }",
  "  peakPrefix  = @{ 'zh-CN' = '峰谷 ';        'zh-TW' = '峰谷 ';          en = 'Peak ' }",
  "  peak        = @{ 'zh-CN' = '峰时';         'zh-TW' = '峰時';           en = 'peak' }",
  "  valley      = @{ 'zh-CN' = '谷时';         'zh-TW' = '谷時';           en = 'off-peak' }",
  "  remaining   = @{ 'zh-CN' = ' · 剩余 ';     'zh-TW' = ' · 剩餘 ';       en = ' · left ' }",
  "  hours       = @{ 'zh-CN' = ' 小时 ';       'zh-TW' = ' 小時 ';         en = ' h ' }",
  "  minutes     = @{ 'zh-CN' = ' 分';          'zh-TW' = ' 分';            en = ' m' }",
  "  seconds     = @{ 'zh-CN' = ' 秒';          'zh-TW' = ' 秒';            en = ' s' }",
  "  dash        = @{ 'zh-CN' = '—';            'zh-TW' = '—';              en = '—' }",
  "  perfTitle   = @{ 'zh-CN' = ' 性能监控';    'zh-TW' = ' 效能監控';      en = ' Performance' }",
  "  refresh     = @{ 'zh-CN' = '刷新参数';     'zh-TW' = '重新整理';       en = 'Refresh' }",
  "  closeWin    = @{ 'zh-CN' = '关闭窗口';     'zh-TW' = '關閉視窗';       en = 'Close' }",
  "  menu        = @{ 'zh-CN' = ' · 菜单';      'zh-TW' = ' · 選單';        en = ' · Menu' }",
  "  esportsMenu = @{ 'zh-CN' = ' · ⚡ 电竞菜单'; 'zh-TW' = ' · ⚡ 電競選單';  en = ' · ⚡ Game mode' }",
  "  textScale   = @{ 'zh-CN' = '文本框大小';   'zh-TW' = '文字框大小';     en = 'Text box size' }",
  "  esportsOn   = @{ 'zh-CN' = '电竞：开';     'zh-TW' = '電競：開';       en = 'Game: on' }",
  "  esportsOff  = @{ 'zh-CN' = '电竞：关';     'zh-TW' = '電競：關';       en = 'Game: off' }",
  "  particlesOn = @{ 'zh-CN' = '粒子：开';     'zh-TW' = '粒子：開';       en = 'Particles: on' }",
  "  particlesOff= @{ 'zh-CN' = '粒子：关';     'zh-TW' = '粒子：關';       en = 'Particles: off' }",
  "  soundSet    = @{ 'zh-CN' = '音效设置';     'zh-TW' = '音效設定';       en = 'Sound' }",
  "  mutterSet   = @{ 'zh-CN' = '碎碎念设置';   'zh-TW' = '碎念設定';       en = 'Chatter' }",
  "  closeMenu   = @{ 'zh-CN' = '关闭菜单';     'zh-TW' = '關閉選單';       en = 'Close menu' }",
  "  voiceSoon   = @{ 'zh-CN' = '语音（即将推出）'; 'zh-TW' = '語音（即將推出）'; en = 'Voice (soon)' }",
  "  stickerSoon = @{ 'zh-CN' = '表情包（即将推出）'; 'zh-TW' = '表情包（即將推出）'; en = 'Stickers (soon)' }",
  "  wait        = @{ 'zh-CN' = '等待时间 ';    'zh-TW' = '等待時間 ';      en = 'Wait ' }",
  "  form1       = @{ 'zh-CN' = '状态1';        'zh-TW' = '狀態1';          en = 'Form 1' }",
  "  form2       = @{ 'zh-CN' = '状态2';        'zh-TW' = '狀態2';          en = 'Form 2' }",
  "  soundPick   = @{ 'zh-CN' = '音效片段';     'zh-TW' = '音效片段';       en = 'Sound clip' }",
  "  miniMode    = @{ 'zh-CN' = '小窗';        'zh-TW' = '小窗';           en = 'Mini' }",
  "  startRecord = @{ 'zh-CN' = '开始记录';      'zh-TW' = '開始記錄';        en = 'Record' }",
  "  stopRecord  = @{ 'zh-CN' = '结束记录';      'zh-TW' = '結束記錄';        en = 'Stop' }",
  "  recHint     = @{ 'zh-CN' = '记录中';        'zh-TW' = '記錄中';          en = 'Recording' }",
  "  recTarget   = @{ 'zh-CN' = '监控软件';      'zh-TW' = '監控軟體';        en = 'App' }",
  "  recAllApps  = @{ 'zh-CN' = '无（监测所有帧率）'; 'zh-TW' = '無（監測所有幀率）'; en = 'All apps' }",
  "  recRefresh  = @{ 'zh-CN' = '刷新';          'zh-TW' = '重新整理';        en = 'Refresh' }",
  "  recTargetTxt= @{ 'zh-CN' = '只记录这个软件的帧率；它关掉就自动结束记录'; 'zh-TW' = '只記錄這個軟體的幀率；它關掉就自動結束記錄'; en = 'Record only this app; ends automatically when it exits' }",
  "  maxMode     = @{ 'zh-CN' = '最大化';      'zh-TW' = '最大化';         en = 'Maximize' }",
  "  minTray     = @{ 'zh-CN' = '╰ 最小化到状态栏'; 'zh-TW' = '╰ 最小化到狀態列'; en = '╰ Minimize to tray' }",
  '}',
  'function T([string]$key) {',
  '  try {',
  '    $m = $script:Strings[$key]',
  '    if ($m) {',
  '      if ($m.ContainsKey($script:Lang)) { return [string]$m[$script:Lang] }',
  "      if ($m.ContainsKey('zh-CN')) { return [string]$m['zh-CN'] }",
  '    }',
  '  } catch {}',
  '  return $key',
  '}',
].join('\n')
replaceOnce(
  'Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase, System.Xaml, System.Windows.Forms, System.Drawing',
  'Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase, System.Xaml, System.Windows.Forms, System.Drawing' + '\n' + I18N_SNIPPET,
  'i18n block',
)
// 配置里下发语言
replaceOnce(
  '    $cfg = Read-JsonFile $ConfigFile',
  '    $cfg = Read-JsonFile $ConfigFile\n    if ($cfg -and $cfg.lang) { $script:Lang = [string]$cfg.lang }',
  'lang from config',
)

// 文案替换（每处都要命中预期次数）
function replaceAll(from, to, label, expect) {
  const n = s.split(from).length - 1
  if (n !== expect) throw new Error('文案锚点次数不符：' + label + '（期望 ' + expect + '，实际 ' + n + '）')
  s = s.split(from).join(to)
  applied.push(label)
}
replaceAll("$txt = '谷时'", "$txt = (T 'valley')", 'i18n valley', 1)
replaceAll("$txt = '峰时'", "$txt = (T 'peak')", 'i18n peak', 1)
replaceAll("$txt + ' · 剩余 ' + $h + ' 小时 ' + $m + ' 分'", "$txt + (T 'remaining') + $h + (T 'hours') + $m + (T 'minutes')", 'i18n remaining h/m', 1)
replaceAll("$txt + ' · 剩余 ' + $m + ' 分'", "$txt + (T 'remaining') + $m + (T 'minutes')", 'i18n remaining m', 1)
replaceAll("$txt + ' · 剩余 ' + $remain + ' 秒'", "$txt + (T 'remaining') + $remain + (T 'seconds')", 'i18n remaining s', 1)
replaceAll("'余额 ' + (Format-Money", "(T 'balance') + (Format-Money", 'i18n balance', 1)
replaceAll("$st.TxtBalance.Text = '余额 —'", "$st.TxtBalance.Text = (T 'balance') + (T 'dash')", 'i18n balance dash', 1)
replaceAll("'峰谷 ' + (Peak-Text $st)", "(T 'peakPrefix') + (Peak-Text $st)", 'i18n peak prefix', 1)
replaceAll("+ ' · 菜单'", "+ (T 'menu')", 'i18n menu title', 2)
replaceAll("+ ' · ⚡ 电竞菜单'", "+ (T 'esportsMenu')", 'i18n esports menu title', 1)
replaceAll("$lbl2.Text = '文本框大小'", "$lbl2.Text = (T 'textScale')", 'i18n text scale', 1)
replaceAll("$esportsText = '电竞：关'", "$esportsText = (T 'esportsOff')", 'i18n esports off', 1)
replaceAll("$esportsText = '电竞：开'", "$esportsText = (T 'esportsOn')", 'i18n esports on', 1)
replaceAll("$sender.Child.Text = '电竞：开'", "$sender.Child.Text = (T 'esportsOn')", 'i18n esports on click', 1)
replaceAll("$sender.Child.Text = '电竞：关'", "$sender.Child.Text = (T 'esportsOff')", 'i18n esports off click', 1)
replaceAll("$particlesText = '粒子：开'", "$particlesText = (T 'particlesOn')", 'i18n particles on', 1)
replaceAll("$particlesText = '粒子：关'", "$particlesText = (T 'particlesOff')", 'i18n particles off', 1)
replaceAll("$sender.Child.Text = '粒子：开'", "$sender.Child.Text = (T 'particlesOn')", 'i18n particles on click', 1)
replaceAll("$sender.Child.Text = '粒子：关'", "$sender.Child.Text = (T 'particlesOff')", 'i18n particles off click', 1)
replaceAll("New-RoundButton '音效设置'", "New-RoundButton (T 'soundSet')", 'i18n sound button', 1)
replaceAll("$title.Text = '音效设置'", "$title.Text = (T 'soundSet')", 'i18n sound title', 1)
replaceAll("New-RoundButton '碎碎念设置'", "New-RoundButton (T 'mutterSet')", 'i18n mutter button', 1)
replaceAll("$title.Text = '碎碎念设置 · '", "$title.Text = (T 'mutterSet') + ' · '", 'i18n mutter title', 1)
replaceAll("New-RoundButton '关闭菜单'", "New-RoundButton (T 'closeMenu')", 'i18n close menu', 1)
replaceAll("New-RoundButton '语音（即将推出）'", "New-RoundButton (T 'voiceSoon')", 'i18n voice', 1)
replaceAll("New-RoundButton '表情包（即将推出）'", "New-RoundButton (T 'stickerSoon')", 'i18n stickers', 1)
replaceAll("'等待时间 ' + [string]([int][double]$st.Prefs.mutterWait) + ' 秒'", "(T 'wait') + [string]([int][double]$st.Prefs.mutterWait) + (T 'seconds')", 'i18n wait label', 1)
replaceAll("'等待时间 ' + [string]([int]$sender.Value) + ' 秒'", "(T 'wait') + [string]([int]$sender.Value) + (T 'seconds')", 'i18n wait label 2', 1)
replaceAll("$formText = '状态1'", "$formText = (T 'form1')", 'i18n form1', 1)
replaceAll("$formText = '状态2'", "$formText = (T 'form2')", 'i18n form2', 1)

// ── 11.96 信息卡片背景：每只 AI娘可用自己的专属背景（由主程序下发 cfg.bg 绝对路径）──
replaceOnce(
  'function Apply-PetLayout($st) {',
  [
    'function Apply-PetBg($st) {',
    '  try {',
    '    if ($null -eq $st.InfoBorder) { return }',
    '    $path = [string]$st.Cfg.bg',
    '    if ($st.BgApplied -eq $path) { return }',
    '    $st.BgApplied = $path',
    '    if ($path -and (Test-Path -LiteralPath $path)) {',
    '      $bmp = New-Object System.Windows.Media.Imaging.BitmapImage',
    '      $bmp.BeginInit()',
    "      $bmp.CacheOption = [System.Windows.Media.Imaging.BitmapCacheOption]::OnLoad",
    '      $bmp.UriSource = (New-Object System.Uri($path))',
    '      $bmp.EndInit()',
    '      $br = New-Object System.Windows.Media.ImageBrush',
    '      $br.ImageSource = $bmp',
    '      $br.Stretch = [System.Windows.Media.Stretch]::UniformToFill',
    '      $st.InfoBorder.Background = $br',
    '    } else {',
    "      $st.InfoBorder.Background = (New-Brush '#fffdf7' 0.97)",
    '    }',
    '  } catch {}',
    '}',
    '',
    'function Apply-PetLayout($st) {',
  ].join('\n'),
  'pet bg helper',
)
replaceOnce(
  '    if ($null -eq $st.TxtBalance) { return }\n    $data = Fetch-PetData $st',
  '    if ($null -eq $st.TxtBalance) { return }\n    Apply-PetBg $st\n    $data = Fetch-PetData $st',
  'pet bg call',
)

// ── 11.98 调试用：设置 AIHUB_PERF_AUTO=1 时启动后自动打开性能监控窗口 ─────
const PERF_HOOK = [
  '  Update-PetInfo $st',
  '  Reset-MutterTimer $st',
  '  # 启动时亮一次信息卡：让用户一眼确认「已经起来了」（独立版；不依赖系统通知）',
  '  try { Show-Info $st 8 } catch {}',
  '  try {',
  "    if ($env:AIHUB_PERF_AUTO -eq '1') {",
  '      $perfTimer = New-Object System.Windows.Threading.DispatcherTimer',
  '      $perfTimer.Interval = [TimeSpan]::FromSeconds(3)',
  '      $perfTimer.Tag = $st',
  '      $perfTimer.add_Tick({ param($t1, $t2) try { $t1.Stop(); Open-Performance $t1.Tag } catch { Add-Content -LiteralPath ($env:TEMP + \'\\aihub-perf-error.log\') -Value ($_.Exception.Message + " | " + $_.ScriptStackTrace) -Encoding UTF8 } })',
  '      $perfTimer.Start()',
  '      $st.PerfAutoTimer = $perfTimer',
  '    }',
  '  } catch {}',
  '  # 调试：AIHUB_DEBUG_OPEN=mutter 时直接打开碎碎念设置（验收用）',
  '  try {',
  "    if ($env:AIHUB_DEBUG_OPEN -eq 'mutter') {",
  '      $dbgMu = New-Object System.Windows.Threading.DispatcherTimer',
  '      $dbgMu.Interval = [TimeSpan]::FromSeconds(2)',
  '      $dbgMu.Tag = $st',
  '      $dbgMu.add_Tick({ param($s2, $e2) try { $s2.Stop(); Open-MutterMenu $s2.Tag } catch {} })',
  '      $dbgMu.Start()',
  '    }',
  '  } catch {}',
  '  # 调试：AIHUB_DEBUG_OPEN=sound 时直接打开音效设置（验收用）',
  '  try {',
  "    if ($env:AIHUB_DEBUG_OPEN -eq 'sound') {",
  '      $dbgSound = New-Object System.Windows.Threading.DispatcherTimer',
  '      $dbgSound.Interval = [TimeSpan]::FromSeconds(2)',
  '      $dbgSound.Tag = $st',
  '      $dbgSound.add_Tick({ param($s2, $e2) try { $s2.Stop(); Open-SoundMenu $s2.Tag } catch {} })',
  '      $dbgSound.Start()',
  '    }',
  '  } catch {}',
  '  return $st',
].join('\n')
replaceOnce(
  '  Update-PetInfo $st\n  Reset-MutterTimer $st\n  return $st',
  PERF_HOOK,
  'perf auto open hook',
)

// 验收用：AIHUB_DEBUG_OPEN=menu 时直接弹出菜单（截图检查用）
replaceOnce(
  '  # 调试：AIHUB_DEBUG_OPEN=sound 时直接打开音效设置（验收用）',
  [
    '  # 调试：AIHUB_DEBUG_OPEN=menu 时直接打开菜单（验收用）',
    '  try {',
    "    if ($env:AIHUB_DEBUG_OPEN -eq 'menu') {",
    '      $dbgMenu = New-Object System.Windows.Threading.DispatcherTimer',
    '      $dbgMenu.Interval = [TimeSpan]::FromSeconds(2)',
    '      $dbgMenu.Tag = $st',
    "      $dbgMenu.add_Tick({ param($s2, $e2) try { $s2.Stop(); Open-Menu $s2.Tag } catch { Add-Content -LiteralPath (Join-Path $env:TEMP 'menu-err.log') -Value ('menu-open: ' + $_.Exception.Message + ' @ ' + $_.ScriptStackTrace) -Encoding UTF8 } })",
    '      $dbgMenu.Start()',
    '    }',
    '  } catch {}',
    '',
    '  # 调试：AIHUB_DEBUG_OPEN=sound 时直接打开音效设置（验收用）',
  ].join('\n'),
  'menu debug hook',
)

// ── 11.992 音效设置里加「音效片段」选择（D1/D2/Ya1/Ya2/其它 wav） ─────────
replaceOnce(
  '    [void]$stack.Children.Add($presetRow)',
  [
    '    [void]$stack.Children.Add($presetRow)',
    '',
    '    # 音效片段：列出该 AI娘 assets 里的所有 mp3 / wav，点一下试听并保存',
    '    $sndLabel = New-Object System.Windows.Controls.TextBlock',
    "    $sndLabel.Text = (T 'soundPick')",
    '    $sndLabel.FontSize = 12',
    "    $sndLabel.Foreground = New-Brush '#4b4660' 1",
    '    $sndLabel.Margin = New-Object System.Windows.Thickness(0, 12, 0, 4)',
    '    [void]$stack.Children.Add($sndLabel)',
    '    $sndDir = ""',
    '    try { $sndDir = [System.IO.Path]::GetDirectoryName([string]$st.Cfg.sound1) } catch {}',
    '    $sndFiles = @()',
    '    if ($sndDir -and (Test-Path -LiteralPath $sndDir)) {',
    '      $sndFiles = @(Get-ChildItem -LiteralPath $sndDir -File | Where-Object { $_.Extension -match "^\\.(mp3|wav)$" } | Sort-Object Name)',
    '    }',
    '    $curPick = [string]$st.Prefs.soundPick',
    '    $curName = ""',
    '    foreach ($sf in $sndFiles) { if ($curPick -eq $sf.FullName) { $curName = [System.IO.Path]::GetFileNameWithoutExtension($sf.Name) } }',
    '    if (-not $curName) { $curName = "默认" }',
    '    # 当前音效明确写一行出来，点按钮即时刷新（之前只靠底色，看不出来）',
    '    $sndNow = New-Object System.Windows.Controls.TextBlock',
    '    $sndNow.FontSize = 12',
    '    $sndNow.Text = "当前音效：" + $curName',
    "    $sndNow.Foreground = New-Brush '#1f6fd0' 1",
    '    $sndNow.Margin = New-Object System.Windows.Thickness(0, 0, 0, 6)',
    '    [void]$stack.Children.Add($sndNow)',
    '    $sndRow = New-Object System.Windows.Controls.WrapPanel',
    '    $sndBtns = New-Object System.Collections.ArrayList',
    '    # 选中态：蓝底白字 + ✓；其余：浅灰底深色字（只吃参数，事件里也能调）',
    '    $sndPaint = {',
    '      param($list, $now, $pick)',
    '      foreach ($bi in $list) {',
    '        try {',
    '          if ([string]$bi.path -eq [string]$pick) {',
    "            $bi.btn.Background = New-Brush '#2f6fd0' 1",
    '            $bi.btn.Child.Foreground = [System.Windows.Media.Brushes]::White',
    '            $bi.btn.Child.Text = ([char]0x2713) + " " + [string]$bi.short',
    '            $now.Text = "当前音效：" + [string]$bi.label',
    "            $now.Foreground = New-Brush '#1f6fd0' 1",
    '          } else {',
    "            $bi.btn.Background = New-Brush '#eef0f7' 1",
    "            $bi.btn.Child.Foreground = New-Brush '#2a2140' 1",
    '            $bi.btn.Child.Text = [string]$bi.short',
    '          }',
    '        } catch {}',
    '      }',
    '    }',
    '    foreach ($sf in $sndFiles) {',
    '      $label = [System.IO.Path]::GetFileNameWithoutExtension($sf.Name)',
    '      $short = $label',
    '      if ($short.Length -gt 12) { $short = $short.Substring(0, 11) + "…" }',
    '      $pb2 = New-RoundButton $short "#eef0f7" "#2a2140" 24 8',
    '      $pb2.Width = 96',
    '      $pb2.Margin = New-Object System.Windows.Thickness(0, 0, 6, 6)',
    '      [void]$sndBtns.Add(@{ btn = $pb2; path = $sf.FullName; label = $label; short = $short })',
    '      $pb2.Tag = @{ st = $st; path = $sf.FullName; list = $sndBtns; now = $sndNow; paint = $sndPaint }',
    '      $pb2.add_MouseLeftButtonUp({',
    '        param($sender, $e)',
    '        try {',
    '          $tg2 = $sender.Tag',
    '          $tg2.st.Prefs.soundPick = [string]$tg2.path',
    '          Save-Prefs',
    '          Play-Sound $tg2.st ([string]$tg2.path)',
    '          & $tg2.paint $tg2.list $tg2.now ([string]$tg2.path)',
    '          $e.Handled = $true',
    '        } catch {}',
    '      })',
    '      [void]$sndRow.Children.Add($pb2)',
    '    }',
    '    [void]$stack.Children.Add($sndRow)',
    '    try { & $sndPaint $sndBtns $sndNow $curPick } catch {}',
  ].join('\n'),
  'sound picker (选中高亮 + 当前音效提示)',
)

// Play-Sound：优先用用户选的片段
replaceOnce(
  'function Play-Sound($st, [string]$path, [double]$volOverride = -1) {',
  'function Play-Sound($st, [string]$path, [double]$volOverride = -1) {\n' +
  '  try {\n' +
  '    $pick = ""\n' +
  '    if ($st -and $st.Prefs) { $pick = [string]$st.Prefs.soundPick }\n' +
  '    if ($pick -and (Test-Path -LiteralPath $pick)) { $path = $pick }\n' +
  '  } catch {}',
  'play-sound pick',
)

// ── 11.994 菜单加「最小化到状态栏」（收到托盘图标，点图标恢复）──────────────
replaceOnce(
  'function Open-SoundMenu($st) {',
  [
    'function Minimize-ToTray($st) {',
    '  try {',
    '    Add-Type -AssemblyName System.Windows.Forms, System.Drawing -ErrorAction SilentlyContinue',
    '    if ($st.MenuWin) { $st.MenuWin.Close(); $st.MenuWin = $null }',
    '    $st.Win.Hide()',
    '    if (-not $st.TrayIcon) {',
    '      $ni = New-Object System.Windows.Forms.NotifyIcon',
    '      $ico = $null',
    '      try {',
    '        $img = [System.Drawing.Image]::FromFile([string]$st.Cfg.img1)',
    '        $ico = [System.Drawing.Icon]::FromHandle($img.GetHicon())',
    '      } catch {}',
    '      if ($ico) { $ni.Icon = $ico } else { $ni.Icon = [System.Drawing.SystemIcons]::Application }',
    '      $ni.Text = [string]$st.Cfg.name',
    '      $ni.Visible = $true',
    '      $ni.Tag = $st',
    '      $ni.add_MouseClick({ param($s, $e) try { $s2 = $s.Tag; $s.Visible = $false; $s2.Win.Show(); $s2.Win.Activate() } catch {} })',
    '      $st.TrayIcon = $ni',
    '    } else {',
    '      $st.TrayIcon.Visible = $true',
    '    }',
    '  } catch {}',
    '}',
    '',
    'function Open-SoundMenu($st) {',
  ].join('\n'),
  'minimize to tray fn',
)

replaceOnce(
  "    $btnClose = New-RoundButton (T 'closeMenu') '#eef0f7' '#2a2140' 28 10",
  [
    "    $btnTray = New-RoundButton (T 'minTray') '#eef0f7' '#2a2140' 28 10",
    '    $btnTray.Tag = $st',
    '    $btnTray.add_MouseLeftButtonUp({ param($sender, $e) try { Minimize-ToTray $sender.Tag; $e.Handled = $true } catch {} })',
    '    [void]$stack.Children.Add($btnTray)',
    "    $btnClose = New-RoundButton (T 'closeMenu') '#eef0f7' '#2a2140' 28 10",
  ].join('\n'),
  'menu minimize button',
)

// 菜单按钮列表里也加进去（高亮/布局逻辑要认它）
replaceOnce(
  'foreach ($mb in @($btnForm, $btnEsports, $btnParticles, $btnBook, $btnSound, $btnMutterSet, $btnVoice, $btnLang, $btnMutter, $btnClose)) {',
  'foreach ($mb in @($btnForm, $btnEsports, $btnParticles, $btnBook, $btnSound, $btnMutterSet, $btnBg, $btnVoice, $btnLang, $btnMutter, $btnTray, $btnClose)) {',
  'menu button list',
)

// ── 12. 注释行与残留的 DSH 会话函数 ─────────────────────────────────────────
replaceOnce(
  '# v0.4.0: 统一透明桌面显示 + 常驻信息框（名字/余额/峰谷/今日消耗）+ 桌面菜单（大小/文本框/形态/记账/音效）',
  '# 常驻信息框只显示：名字 / 余额 / 峰谷（今日消耗与本次消耗属于 DSH 会话数据，独立版没有）；菜单：大小 / 文本框 / 形态 / 音效 / 碎碎念 / 性能监控',
  'header changelog line',
)
{
  const start = s.indexOf('function Ensure-Session(')
  if (start >= 0) {
    const lines = s.slice(start).split('\n')
    let depth = 0, endLine = -1
    for (let i = 0; i < lines.length; i++) {
      for (const ch of lines[i]) { if (ch === '{') depth++; else if (ch === '}') depth-- }
      if (depth === 0 && lines[i].startsWith('}')) { endLine = i; break }
    }
    if (endLine > 0) {
      const len = lines.slice(0, endLine + 1).join('\n').length
      s = s.slice(0, start) + s.slice(start + len + 1)
      applied.push('drop Ensure-Session (DSH auth)')
    }
  }
}

// ── 14. 性能监控窗：整段由模板注入（唯一真源 templates/perf-window.ps1）──────
{
  const tplPath = path.join(path.dirname(new URL(import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, '$1')), 'templates', 'perf-window.ps1')
  let tpl = fs.readFileSync(tplPath, 'utf8').replace(/^\uFEFF/, '').replace(/\r\n/g, '\n')
  tpl = tpl.replace(/\s+$/, '') + '\n'
  const startMarker = 'function Load-HardwareInfo($st) {'
  const endMarker = 'function Open-Menu($st) {'
  const i = s.indexOf(startMarker)
  must(i >= 0, 'perf window (start)')
  const j = s.indexOf(endMarker, i)
  must(j > i, 'perf window (end)')
  s = s.slice(0, i) + tpl + '\n' + s.slice(j)
  applied.push('perf window template')
}

// ── 13. 兜底：不允许残留 DSH 字样（除注释里的说明） ────────────────────────
const leftovers = []
for (const bad of ['今日消耗', '本次消耗', '记账', 'authUrl', '仍然在 DSH', 'DSH 内']) {
  if (s.includes(bad)) leftovers.push(bad)
}

const out = crlf ? s.replace(/\n/g, '\r\n') : s
if (process.argv.includes('--check')) {
  const cur = fs.existsSync(OUT) ? fs.readFileSync(OUT, 'utf8') : ''
  if (cur !== out) { console.error('desktop-pet.ps1 需要重新生成：node build.mjs'); process.exit(1) }
  console.log('check ok；补丁 ' + applied.length + ' 项')
} else {
  fs.writeFileSync(OUT, out)
  console.log('生成 desktop-pet.ps1：补丁 ' + applied.length + ' 项，' + out.split('\n').length + ' 行')
  for (const a of applied) console.log('  ✓ ' + a)
  if (leftovers.length) console.log('⚠ 仍出现关键字（可能是别处文案）：' + leftovers.join(' / '))
}
