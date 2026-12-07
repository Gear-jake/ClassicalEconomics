Add-Type @'
using System;
using System.Runtime.InteropServices;
public class TM {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
}
'@
[void][TM]::SetProcessDPIAware()
$p = Get-Process worldbox | Select-Object -First 1
$h = $p.MainWindowHandle
[void][TM]::SetWindowPos($h, [IntPtr](-1), -9, -9, 2578, 1408, 0x0040 -bor 0x0002)
[void][TM]::SetForegroundWindow($h)
Start-Sleep -Milliseconds 800
Write-Output 'topmost set'
