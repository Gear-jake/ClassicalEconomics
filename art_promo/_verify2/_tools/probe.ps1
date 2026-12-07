$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public class W {
 [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
 [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
 [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
 [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
 [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
}
'@
[void][W]::SetProcessDPIAware()
foreach ($s in [System.Windows.Forms.Screen]::AllScreens) {
  Write-Output ("MON " + $s.DeviceName + " bounds=" + $s.Bounds.X + "," + $s.Bounds.Y + "," + $s.Bounds.Width + "x" + $s.Bounds.Height + " primary=" + $s.Primary)
}
$p = Get-Process worldbox -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $p) { Write-Output 'NOGAME'; exit 0 }
$h = $p.MainWindowHandle
$r = New-Object W+RECT; [void][W]::GetWindowRect($h, [ref]$r)
$c = New-Object W+RECT; [void][W]::GetClientRect($h, [ref]$c)
$pt = New-Object W+POINT; [void][W]::ClientToScreen($h, [ref]$pt)
$fg = [W]::GetForegroundWindow()
Write-Output ("GAME pid=" + $p.Id + " hwnd=" + $h + " started=" + $p.StartTime.ToString('HH:mm:ss'))
Write-Output ("WIN rect=" + $r.Left + "," + $r.Top + "," + $r.Right + "," + $r.Bottom + " size=" + ($r.Right-$r.Left) + "x" + ($r.Bottom-$r.Top))
Write-Output ("CLIENT size=" + $c.Right + "x" + $c.Bottom + " origin=" + $pt.X + "," + $pt.Y)
Write-Output ("FOREGROUND isGame=" + ($fg -eq $h) + " fg=" + $fg)
