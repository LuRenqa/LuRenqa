# ============================================================================
# 把「安装包目录」编译成单文件 EXE（不依赖 Inno/NSIS，用系统自带 csc）
# ----------------------------------------------------------------------------
# 产物：<repo>\dist\AI娘集中营-安装程序.exe（默认同时复制到桌面）
# 原理：把「安装.ps1 + payload\」打成一个 zip 作为 Win32 资源塞进 C# 启动器；
#       双击后解压到 %TEMP%\AI娘集中营-setup-xxxx\，再拉起安装界面（简/繁/英、选路径、快捷方式）。
# 用法：powershell -ExecutionPolicy Bypass -File build-exe.ps1 [-PortableDir <dir>] [-OutFile <exe>] [-NoDesktop]
# ============================================================================
param(
  [string]$PortableDir = '',
  [string]$OutFile = '',
  [switch]$NoDesktop
)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$repo = Split-Path -Parent (Split-Path -Parent $here)
if (-not $PortableDir) { $PortableDir = Join-Path (Split-Path -Parent $here) 'dist\F0.0.1-alpha' }
if (-not $OutFile) { $OutFile = Join-Path (Split-Path -Parent $here) 'dist\AI娘集中营F0-安装程序.exe' }
if (-not (Test-Path -LiteralPath $PortableDir)) { throw ('找不到便携目录：' + $PortableDir + '（先运行 pack.ps1）') }

$stage = Join-Path $env:TEMP ('hub-setup-stage-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$zip = Join-Path $env:TEMP ('hub-setup-payload-' + [Guid]::NewGuid().ToString('N').Substring(0, 8) + '.zip')
$boot = Join-Path $env:TEMP ('hub-setup-boot-' + [Guid]::NewGuid().ToString('N').Substring(0, 8) + '.cs')
$ico = Join-Path $env:TEMP ('hub-setup-icon-' + [Guid]::NewGuid().ToString('N').Substring(0, 8) + '.ico')

try {
  # 1) 组装 staging：setup.ps1（安装界面）+ payload\（程序本体）
  New-Item -ItemType Directory -Path $stage -Force | Out-Null
  $wrapper = @'
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'payload\install.ps1') @args
'@
  [System.IO.File]::WriteAllText((Join-Path $stage 'setup.ps1'), $wrapper, (New-Object System.Text.UTF8Encoding($false)))
  Copy-Item -LiteralPath $PortableDir -Destination (Join-Path $stage 'payload') -Recurse -Force
  # setup.ps1 里按 $PSScriptRoot\payload 找载荷，名字改为 ASCII 也不影响
  Add-Type -AssemblyName System.IO.Compression.FileSystem
  if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
  [System.IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $false)

  # 2) 图标：优先用 installer/app.ico（仓库维护的成品图标），没有再从卡片头像生成
  try {
    $preferredIco = Join-Path (Split-Path -Parent (Split-Path -Parent $here)) 'ai-widget-standalone\installer\app.ico'
    if (Test-Path -LiteralPath $preferredIco) { Copy-Item -LiteralPath $preferredIco -Destination $ico -Force }
    Add-Type -AssemblyName System.Drawing
    $png = Join-Path $PortableDir 'icons\mimo.png'
    if ((-not (Test-Path -LiteralPath $ico)) -and (Test-Path -LiteralPath $png)) {
      $bmp = [System.Drawing.Image]::FromFile($png)
      $icon = [System.Drawing.Icon]::FromHandle($bmp.GetHicon())
      $fs = [System.IO.File]::Create($ico)
      $icon.Save($fs)
      $fs.Close()
      $bmp.Dispose()
    }
  } catch { Write-Warning ('图标生成失败：' + $_.Exception.Message) }

  # 3) C# 启动器（C# 5 语法；只用 .NET Framework 自带程序集）
  $cs = @'
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

static class Boot
{
    [STAThread]
    static int Main(string[] args)
    {
        string tmp = Path.Combine(Path.GetTempPath(), "AI娘集中营-setup-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        try
        {
            Directory.CreateDirectory(tmp);
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream s = asm.GetManifestResourceStream("payload.zip"))
            {
                if (s == null) throw new Exception("内置载荷缺失（payload.zip）");
                using (ZipArchive zip = new ZipArchive(s, ZipArchiveMode.Read))
                {
                    foreach (ZipArchiveEntry e in zip.Entries)
                    {
                        string name = e.FullName.Replace('/', Path.DirectorySeparatorChar);
                        string dest = Path.Combine(tmp, name);
                        if (name.EndsWith(Path.DirectorySeparatorChar.ToString()) || e.Name.Length == 0)
                        {
                            Directory.CreateDirectory(dest);
                            continue;
                        }
                        string dir = Path.GetDirectoryName(dest);
                        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                        using (Stream es = e.Open())
                        using (FileStream fs = File.Create(dest))
                        {
                            byte[] buf = new byte[81920];
                            int n;
                            while ((n = es.Read(buf, 0, buf.Length)) > 0) fs.Write(buf, 0, n);
                        }
                    }
                }
            }

            string ps1 = Path.Combine(tmp, "setup.ps1");
            if (!File.Exists(ps1)) throw new Exception("解压后找不到 setup.ps1");

            StringBuilder sb = new StringBuilder();
            sb.Append("-NoProfile -ExecutionPolicy Bypass -File \"").Append(ps1).Append("\"");
            if (args != null)
            {
                foreach (string a in args)
                {
                    sb.Append(" \"");
                    sb.Append((a ?? "").Replace("\"", "\\\""));
                    sb.Append("\"");
                }
            }

            ProcessStartInfo psi = new ProcessStartInfo("powershell.exe", sb.ToString());
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WorkingDirectory = tmp;
            Process p = Process.Start(psi);
            p.WaitForExit();
            return p.ExitCode;
        }
        catch (Exception ex)
        {
            MessageBox.Show("安装程序启动失败：\r\n" + ex.Message, "AI娘集中营", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
        finally
        {
            try { Directory.Delete(tmp, true); } catch {}
        }
    }
}
'@
  $enc = New-Object System.Text.UTF8Encoding($false)
  [System.IO.File]::WriteAllText($boot, $cs, $enc)

  # 4) 编译（系统自带 csc）
  $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
  if (-not (Test-Path -LiteralPath $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
  if (-not (Test-Path -LiteralPath $csc)) { throw '找不到 csc.exe（需要 .NET Framework 4.x）' }
  if (Test-Path -LiteralPath $OutFile) { Remove-Item -LiteralPath $OutFile -Force }
  $args = @(
    '/nologo', '/target:winexe', '/optimize+',
    ('/out:' + $OutFile),
    ('/resource:' + $zip + ',payload.zip'),
    '/reference:System.Windows.Forms.dll',
    '/reference:System.IO.Compression.dll',
    $boot
  )
  if (Test-Path -LiteralPath $ico) { $args = @('/win32icon:' + $ico) + $args }
  $out = & $csc @args 2>&1
  if ($LASTEXITCODE -ne 0) { throw ('编译失败：' + ($out -join "`n")) }

  $sizeMb = [math]::Round((Get-Item -LiteralPath $OutFile).Length / 1MB, 1)
  Write-Output ('已生成单文件安装程序：' + $OutFile + '（' + $sizeMb + ' MB）')

  if (-not $NoDesktop) {
    $desk = [Environment]::GetFolderPath('Desktop')
    $dest = Join-Path $desk 'AI娘集中营F0.0.1-alpha-安装程序.exe'
    Copy-Item -LiteralPath $OutFile -Destination $dest -Force
    Write-Output ('已复制到桌面：' + $dest)
  }
}
finally {
  try { if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force } } catch {}
  try { if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force } } catch {}
  try { if (Test-Path -LiteralPath $boot) { Remove-Item -LiteralPath $boot -Force } } catch {}
  try { if (Test-Path -LiteralPath $ico) { Remove-Item -LiteralPath $ico -Force } } catch {}
}
