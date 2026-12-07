param([string]$out='shot.png', [int]$W=2560, [int]$H=1440, [int]$offX=0, [int]$offY=0)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public class SH {
  [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
  [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
  [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
}
'@
[void][SH]::SetProcessDpiAwarenessContext([IntPtr](-4))
$p = Get-Process worldbox -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $p) { Write-Output 'NOGAME'; exit 3 }
$h = $p.MainWindowHandle
$c = New-Object SH+RECT; [void][SH]::GetClientRect($h, [ref]$c)
$pt = New-Object SH+POINT; [void][SH]::ClientToScreen($h, [ref]$pt)
$cw = $c.Right; $ch = $c.Bottom
$bmp = New-Object System.Drawing.Bitmap($cw, $ch, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($pt.X, $pt.Y, 0, 0, (New-Object System.Drawing.Size($cw, $ch)), [System.Drawing.CopyPixelOperation]::SourceCopy)
$g.Dispose()
$dir = Split-Path -Parent $out
if ($dir -and -not (Test-Path $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
if ($W -gt 0 -and ($W -lt $cw -or $H -lt $ch)) {
  $rect = New-Object System.Drawing.Rectangle($offX, $offY, $W, $H)
  $crop = $bmp.Clone($rect, $bmp.PixelFormat)
  $crop.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
  $crop.Dispose()
  Write-Output ('shot ' + $out + ' ' + $W + 'x' + $H + ' from client ' + $cw + 'x' + $ch)
} else {
  $bmp.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
  Write-Output ('shot ' + $out + ' ' + $cw + 'x' + $ch)
}
$bmp.Dispose()
