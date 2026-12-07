param([int]$CX=2560, [int]$CY=1440, [int]$X=-3, [int]$Y=-1600)
$ErrorActionPreference='Stop'
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public class Pl2 {
 [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
 [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
 [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
 [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
 [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
 [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
 [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
}
'@
[void][Pl2]::SetProcessDpiAwarenessContext([IntPtr](-4))
$p = Get-Process worldbox | Select-Object -First 1
$h = $p.MainWindowHandle
$r0 = New-Object Pl2+RECT; [void][Pl2]::GetWindowRect($h, [ref]$r0)
$c0 = New-Object Pl2+RECT; [void][Pl2]::GetClientRect($h, [ref]$c0)
$bw = ($r0.Right - $r0.Left) - $c0.Right
$bh = ($r0.Bottom - $r0.Top) - $c0.Bottom
$ow = $CX + $bw; $oh = $CY + $bh
[void][Pl2]::SetWindowPos($h, [IntPtr]::Zero, $X, $Y, $ow, $oh, 0x0004)
Start-Sleep -Milliseconds 1500
$r = New-Object Pl2+RECT; [void][Pl2]::GetWindowRect($h, [ref]$r)
$c = New-Object Pl2+RECT; [void][Pl2]::GetClientRect($h, [ref]$c)
$pt = New-Object Pl2+POINT; [void][Pl2]::ClientToScreen($h, [ref]$pt)
Write-Output ('border=' + $bw + 'x' + $bh + ' win=' + $r.Left + ',' + $r.Top + ',' + $r.Right + ',' + $r.Bottom + ' client=' + $c.Right + 'x' + $c.Bottom + ' origin=' + $pt.X + ',' + $pt.Y)
