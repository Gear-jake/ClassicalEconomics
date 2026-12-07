param([string]$out='shot.png')
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public class CapX {
 [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
 [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
 [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
 [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
 [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
}
'@
[void][CapX]::SetProcessDPIAware()
$p = Get-Process worldbox -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $p) { Write-Output 'NOGAME'; exit 3 }
$h = $p.MainWindowHandle
$c = New-Object CapX+RECT; [void][CapX]::GetClientRect($h, [ref]$c)
$pt = New-Object CapX+POINT; [void][CapX]::ClientToScreen($h, [ref]$pt)
$w = $c.Right; $hh = $c.Bottom
$bmp = New-Object System.Drawing.Bitmap($w, $hh, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($pt.X, $pt.Y, 0, 0, (New-Object System.Drawing.Size($w, $hh)), [System.Drawing.CopyPixelOperation]::SourceCopy)
$dir = Split-Path -Parent $out
if ($dir -and -not (Test-Path $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
$bmp.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $bmp.Dispose()
Write-Output ('shot ' + $out + ' client=' + $w + 'x' + $hh + ' origin=' + $pt.X + ',' + $pt.Y)