Add-Type @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public class WI {
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  public struct RECT { public int Left, Top, Right, Bottom; }
}
'@
[void][WI]::SetProcessDPIAware()
$g = Get-Process -Name worldbox -ErrorAction SilentlyContinue
if (-not $g) { Write-Output 'worldbox NOT running'; exit 1 }
foreach ($p in $g) {
  $h = $p.MainWindowHandle
  $sb = New-Object System.Text.StringBuilder 512
  [void][WI]::GetWindowText($h, $sb, 512)
  $r = New-Object WI+RECT
  [void][WI]::GetWindowRect($h, [ref]$r)
  Write-Output ('PID=' + $p.Id + ' HWND=' + $h + ' TITLE=' + $sb.ToString() + ' RECT=' + $r.Left + ',' + $r.Top + ',' + $r.Right + ',' + $r.Bottom)
}
