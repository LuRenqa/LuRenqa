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

// ── 7. 菜单：删「记账」按钮 ─────────────────────────────────────────────────
cut(
  "    $btnBook = New-RoundButton '记账（余额 / 今日消耗）'",
  "    $btnSound = New-RoundButton '音效设置'",
  'drop ledger menu button',
)

// ── 8. 菜单：删「切换专属背景」按钮（DSH 页面背景） ────────────────────────
cut(
  "    $btnBg = New-RoundButton ('切换至「' + [string]$st.Cfg.name + '」专属背景')",
  "    $btnVoice = New-RoundButton '语音（即将推出）'",
  'drop wallpaper menu button',
)

// ── 9. 菜单按钮顺序表：去掉两个已删按钮 ───────────────────────────────────
replaceOnce(
  '    foreach ($mb in @($btnForm, $btnEsports, $btnParticles, $btnBook, $btnSound, $btnMutterSet, $btnBg, $btnVoice, $btnMutter, $btnClose)) {',
  '    foreach ($mb in @($btnForm, $btnEsports, $btnParticles, $btnSound, $btnMutterSet, $btnVoice, $btnMutter, $btnClose)) {',
  'menu button order',
)

// ── 10. 删掉整个记账窗口函数（含 DSH 账本说明） ─────────────────────────────
{
  const start = s.indexOf('function Open-Accounting(')
  must(start >= 0, 'Open-Accounting start')
  // 从函数名往后按行做花括号配平，找到函数结束（列 0 的 '}'）
  const lines = s.slice(start).split('\n')
  let depth = 0
  let endLine = -1
  for (let i = 0; i < lines.length; i++) {
    for (const ch of lines[i]) {
      if (ch === '{') depth++
      else if (ch === '}') depth--
    }
    if (depth === 0 && lines[i].startsWith('}')) { endLine = i; break }
  }
  must(endLine > 0, 'Open-Accounting end')
  const cutLen = lines.slice(0, endLine + 1).join('\n').length
  s = s.slice(0, start) + s.slice(start + cutLen + 1)
  applied.push('drop Open-Accounting function')
}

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
