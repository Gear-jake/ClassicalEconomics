param([int]$CX=2560, [int]$CY=1440, [int]$AbsX=-11, [int]$AbsY=-1559)
$ErrorActionPreference='Stop'
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public class PlX {
 [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
 [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
 [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
 [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
 [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
 [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
}
'@
[void][PlX]::SetProcessDPIAware()
$p = Get-Process worldbox | Select-Object -First 1
$h = $p.MainWindowHandle
$r0 = New-Object PlX+RECT; [void][PlX]::GetWindowRect($h, [ref]$r0)
$c0 = New-Object PlX+RECT; [void][PlX]::GetClientRect($h, [ref]$c0)
$bw = ($r0.Right - $r0.Left) - $c0.Right
$bh = ($r0.Bottom - $r0.Top) - $c0.Bottom
$ow = $CX + $bw; $oh = $CY + $bh
[void][PlX]::SetWindowPos($h, [IntPtr]::Zero, $AbsX, $AbsY, $ow, $oh, 0x0004)
Start-Sleep -Milliseconds 1200
[void][PlX]::SetForegroundWindow($h)
Start-Sleep -Milliseconds 600
$r = New-Object PlX+RECT; [void][PlX]::GetWindowRect($h, [ref]$r)
$c = New-Object PlX+RECT; [void][PlX]::GetClientRect($h, [ref]$c)
$pt = New-Object PlX+POINT; [void][PlX]::ClientToScreen($h, [ref]$pt)
Write-Output ('border=' + $bw + 'x' + $bh + ' win=' + $r.Left + ',' + $r.Top + ',' + $r.Right + ',' + $r.Bottom + ' client=' + $c.Right + 'x' + $c.Bottom + ' origin=' + $pt.X + ',' + $pt.Y)