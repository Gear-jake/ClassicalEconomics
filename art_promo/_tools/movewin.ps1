$ErrorActionPreference='Stop'
Add-Type @'
using System;
using System.Runtime.InteropServices;
public class MV {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  public struct RECT { public int Left, Top, Right, Bottom; }
}
'@
[void][MV]::SetProcessDPIAware()
$p = Get-Process worldbox | Select-Object -First 1
$h = $p.MainWindowHandle
Write-Output ('hwnd=' + $h)
[void][MV]::ShowWindow($h, 9)
[void][MV]::SetWindowPos($h, [IntPtr]::Zero, 0, 0, 2558, 1438, 0x0040)
[void][MV]::SetForegroundWindow($h)
Start-Sleep -Milliseconds 1200
$r = New-Object MV+RECT
[void][MV]::GetWindowRect($h, [ref]$r)
Write-Output ('rect=' + $r.Left + ',' + $r.Top + ',' + $r.Right + ',' + $r.Bottom)
