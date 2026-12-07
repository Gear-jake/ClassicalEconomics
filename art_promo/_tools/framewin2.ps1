$ErrorActionPreference='Stop'
Add-Type @'
using System;
using System.Runtime.InteropServices;
public class WS3 {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern IntPtr SetWindowLong(IntPtr h, int idx, IntPtr val);
  [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int idx);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  public struct RECT { public int Left, Top, Right, Bottom; }
}
'@
[void][WS3]::SetProcessDPIAware()
$p = Get-Process worldbox -ErrorAction Stop | Select-Object -First 1
$h = $p.MainWindowHandle
Write-Output ('hwnd=' + $h)
[void][WS3]::ShowWindow($h, 9)
$style = [WS3]::GetWindowLong($h, -16)
$newStyle = (($style -band (-bnot 0x00C00000)) -band (-bnot 0x00040000)) -band (-bnot 0x00080000)
[void][WS3]::SetWindowLong($h, -16, [IntPtr]$newStyle)
[void][WS3]::SetWindowPos($h, [IntPtr]::Zero, 0, 0, 2560, 1440, 0x0040 -bor 0x0020)
[void][WS3]::SetForegroundWindow($h)
Start-Sleep -Milliseconds 1500
$r = New-Object WS3+RECT
[void][WS3]::GetWindowRect($h, [ref]$r)
Write-Output ('rect=' + $r.Left + ',' + $r.Top + ',' + $r.Right + ',' + $r.Bottom)
