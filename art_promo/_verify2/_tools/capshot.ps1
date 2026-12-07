param([string]$Out='shot.png')
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public class CapY {
 [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
 [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
 [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr c);
 [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
 [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
}
'@
try { [void][CapY]::SetProcessDpiAwarenessContext([IntPtr](-4)) } catch {}
$p = Get-Process worldbox -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $p) { Write-Output 'NOGAME'; exit 3 }
$h = $p.MainWindowHandle
$c = New-Object CapY+RECT; [void][CapY]::GetClientRect($h, [ref]$c)
$pt = New-Object CapY+POINT; [void][CapY]::ClientToScreen($h, [ref]$pt)
$w = $c.Right; $hh = $c.Bottom
$bmp = New-Object System.Drawing.Bitmap($w, $hh, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($pt.X, $pt.Y, 0, 0, (New-Object System.Drawing.Size($w, $hh)), [System.Drawing.CopyPixelOperation]::SourceCopy)
$tmp = Join-Path $env:TEMP ('cap_' + [System.Guid]::NewGuid().ToString('N').Substring(0,8) + '.png')
$bmp.Save($tmp, [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $bmp.Dispose()
$dir = Split-Path -Parent $Out
if ($dir -and -not (Test-Path $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
[System.IO.File]::Copy($tmp, $Out, $true)
Remove-Item $tmp -Force -ErrorAction SilentlyContinue
$len = (Get-Item $Out).Length
Write-Output ('shot=' + $Out + ' client=' + $w + 'x' + $hh + ' origin=' + $pt.X + ',' + $pt.Y + ' bytes=' + $len)
