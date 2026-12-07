param([int]$CX=2560, [int]$CY=1440, [int]$AbsX=-11, [int]$AbsY=-1559, [int]$Samples=18, [int]$Interval=400)
$ErrorActionPreference='Stop'
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public class SzX {
 [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int cx, int cy, uint f);
 [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
 [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
 [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
 [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr c);
 [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
}
'@
try { [void][SzX]::SetProcessDpiAwarenessContext([IntPtr](-4)) } catch {}
$p = Get-Process worldbox | Select-Object -First 1
$h = $p.MainWindowHandle
$r0 = New-Object SzX+RECT; [void][SzX]::GetWindowRect($h, [ref]$r0)
$c0 = New-Object SzX+RECT; [void][SzX]::GetClientRect($h, [ref]$c0)
$bw = ($r0.Right-$r0.Left)-$c0.Right; $bh = ($r0.Bottom-$r0.Top)-$c0.Bottom
[void][SzX]::SetWindowPos($h, [IntPtr]::Zero, $AbsX, $AbsY, $CX+$bw, $CY+$bh, 0x0004)
for ($i=0; $i -lt $Samples; $i++) {
  Start-Sleep -Milliseconds $Interval
  $c = New-Object SzX+RECT; [void][SzX]::GetClientRect($h, [ref]$c)
  $w = New-Object SzX+RECT; [void][SzX]::GetWindowRect($h, [ref]$w)
  $dpi = [SzX]::GetDpiForWindow($h)
  Write-Output ('t=' + (($i+1)*$Interval) + 'ms client=' + $c.Right + 'x' + $c.Bottom + ' win=' + $w.Left + ',' + $w.Top + ',' + $w.Right + ',' + $w.Bottom + ' dpi=' + $dpi)
}