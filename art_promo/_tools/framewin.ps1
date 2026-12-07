$ErrorActionPreference='Stop'
Add-Type @'
using System;
using System.Runtime.InteropServices;
public class WS2 {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern IntPtr SetWindowLong(IntPtr h, int idx, IntPtr val);
  [DllImport("user32.dll")] public static extern IntPtr GetWindowLong(IntPtr h, int idx);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
}
'@
[void][WS2]::SetProcessDPIAware()
$p = Get-Process worldbox -ErrorAction Stop | Select-Object -First 1
$h = $p.MainWindowHandle
Write-Output ('hwnd=' + $h)
[void][WS2]::ShowWindow($h, 9)
$style = [WS2]::GetWindowLong($h, -16)
$newStyle = ($style -band (-bnot 0x00C00000)) -band (-bnot 0x00040000) -band (-bnot 0x00800000)
[void][WS2]::SetWindowLong($h, -16, [IntPtr]$newStyle)
[void][WS2]::SetWindowPos($h, [IntPtr]::Zero, 0, 0, 2560, 1440, 0x0040 -bor 0x0020)
[void][WS2]::SetForegroundWindow($h)
Start-Sleep -Milliseconds 1200
Write-Output 'resized'
