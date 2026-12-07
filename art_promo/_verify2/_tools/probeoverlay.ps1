$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public class Pp { [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r); [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p); [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr c); [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; } [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; } }
'@
try { [void][Pp]::SetProcessDpiAwarenessContext([IntPtr](-4)) } catch {}
$p = Get-Process worldbox | Select-Object -First 1
$h = $p.MainWindowHandle
$c = New-Object Pp+RECT; [void][Pp]::GetClientRect($h, [ref]$c)
$pt = New-Object Pp+POINT; [void][Pp]::ClientToScreen($h, [ref]$pt)
$bmp = New-Object System.Drawing.Bitmap($c.Right, $c.Bottom, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($pt.X, $pt.Y, 0, 0, (New-Object System.Drawing.Size($c.Right, $c.Bottom)), [System.Drawing.CopyPixelOperation]::SourceCopy)
$bright = 0
for ($y = 20; $y -lt 300; $y += 2) { for ($x = 20; $x -lt 900; $x += 2) { $px = $bmp.GetPixel($x, $y); if ($px.R -gt 180 -and $px.G -gt 180 -and $px.B -gt 180) { $bright++ } } }
$g.Dispose(); $bmp.Dispose()
Write-Output ('brightPixels=' + $bright)
