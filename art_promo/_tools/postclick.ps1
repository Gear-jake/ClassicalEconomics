$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public class PM {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern IntPtr SetActiveWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
  public static IntPtr XY(int x, int y) { return (IntPtr)((y << 16) | (x & 0xFFFF)); }
}
'@
[void][PM]::SetProcessDPIAware()
$p = Get-Process worldbox | Select-Object -First 1
$h = $p.MainWindowHandle
[void][PM]::SetForegroundWindow($h)
$x = [int]$args[0]; $y = [int]$args[1]
$lp = [PM]::XY($x, $y)
[void][PM]::PostMessage($h, 0x0200, [IntPtr]::Zero, $lp)
Start-Sleep -Milliseconds 60
[void][PM]::PostMessage($h, 0x0201, [IntPtr]1, $lp)
Start-Sleep -Milliseconds 140
[void][PM]::PostMessage($h, 0x0202, [IntPtr]::Zero, $lp)
Start-Sleep -Milliseconds 120
Write-Output ('posted ' + $x + ',' + $y)
