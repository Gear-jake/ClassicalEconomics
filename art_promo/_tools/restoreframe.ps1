$ErrorActionPreference='Stop'
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public class RF {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern IntPtr SetWindowLong(IntPtr h, int idx, IntPtr val);
  [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int idx);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
  [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
  public struct RECT { public int Left, Top, Right, Bottom; }
  public struct POINT { public int X, Y; }
}
'@
[void][RF]::SetProcessDPIAware()
$p = Get-Process worldbox | Select-Object -First 1
$h = $p.MainWindowHandle
$style = [RF]::GetWindowLong($h, -16)
$style = $style -bor 0x00C00000 -bor 0x00040000
[void][RF]::SetWindowLong($h, -16, [IntPtr]$style)
[void][RF]::SetWindowPos($h, [IntPtr]::Zero, 0, 0, 2560, 1440, 0x0040 -bor 0x0020)
Start-Sleep -Milliseconds 800
$r = New-Object RF+RECT
[void][RF]::GetClientRect($h, [ref]$r)
$pt = New-Object RF+POINT; $pt.X = 0; $pt.Y = 0
[void][RF]::ClientToScreen($h, [ref]$pt)
Write-Output ('client=' + $r.Right + 'x' + $r.Bottom + ' origin=' + $pt.X + ',' + $pt.Y)
