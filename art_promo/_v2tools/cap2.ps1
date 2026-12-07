param([string]$out='shot.png', [string]$mode='print', [int]$rx=0, [int]$ry=0, [int]$rw=0, [int]$rh=0)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public class Cap2X {
  [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
  [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
  [DllImport("user32.dll")] public static extern int GetSystemMetrics(int i);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
  [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
}
'@
[void][Cap2X]::SetProcessDpiAwarenessContext([IntPtr](-4))
$p = Get-Process worldbox -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $p) { Write-Output 'NOGAME'; exit 3 }
$h = $p.MainWindowHandle
$w = New-Object Cap2X+RECT; [void][Cap2X]::GetWindowRect($h, [ref]$w)
$c = New-Object Cap2X+RECT; [void][Cap2X]::GetClientRect($h, [ref]$c)
$pt = New-Object Cap2X+POINT; [void][Cap2X]::ClientToScreen($h, [ref]$pt)
$cw = $c.Right; $ch = $c.Bottom
Write-Output ('win=' + $w.Left + ',' + $w.Top + ',' + $w.Right + ',' + $w.Bottom + ' client=' + $cw + 'x' + $ch + ' origin=' + $pt.X + ',' + $pt.Y + ' hwnd=' + $h)
if ($rw -gt 0 -and $rh -gt 0) {
  $sx = $rx; $sy = $ry; $sw = $rw; $sh = $rh
} else {
  $sx = $pt.X; $sy = $pt.Y; $sw = $cw; $sh = $ch
}
$bmp = New-Object System.Drawing.Bitmap($sw, $sh, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
if ($mode -eq 'print') {
  $hdc = $g.GetHdc()
  [void][Cap2X]::PrintWindow($h, $hdc, 2)
  $g.ReleaseHdc($hdc)
} else {
  $g.CopyFromScreen($sx, $sy, 0, 0, (New-Object System.Drawing.Size($sw, $sh)), [System.Drawing.CopyPixelOperation]::SourceCopy)
}
$dir = Split-Path -Parent $out
if ($dir -and -not (Test-Path $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
$bmp.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $bmp.Dispose()
Write-Output ('saved ' + $out + ' ' + $sw + 'x' + $sh + ' at ' + $sx + ',' + $sy + ' mode=' + $mode)
