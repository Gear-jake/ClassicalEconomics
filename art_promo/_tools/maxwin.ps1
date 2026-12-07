Add-Type @'
using System;
using System.Runtime.InteropServices;
public class MX {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
  public struct RECT { public int Left, Top, Right, Bottom; }
}
'@
[void][MX]::SetProcessDPIAware()
$p = Get-Process worldbox | Select-Object -First 1
$h = $p.MainWindowHandle
[void][MX]::ShowWindow($h, 3)
Start-Sleep -Milliseconds 1500
[void][MX]::SetForegroundWindow($h)
$r = New-Object MX+RECT; [void][MX]::GetWindowRect($h, [ref]$r)
$c = New-Object MX+RECT; [void][MX]::GetClientRect($h, [ref]$c)
Write-Output ('win=' + $r.Left + ',' + $r.Top + ',' + $r.Right + ',' + $r.Bottom + ' client=' + $c.Right + 'x' + $c.Bottom)
