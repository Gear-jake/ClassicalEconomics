$ErrorActionPreference='Stop'
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices; using System.Text;
public class Fc {
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
 [DllImport("user32.dll")] public static extern bool GetCursorInfo(ref CURSORINFO ci);
 [DllImport("user32.dll")] public static extern int GetSystemMetrics(int i);
 [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
 [StructLayout(LayoutKind.Sequential)] public struct CURSORINFO { public int cbSize; public int flags; public IntPtr hCursor; public POINT pt; }
}
'@
function T($h) { $sb = New-Object System.Text.StringBuilder 512; [void][Fc]::GetWindowText($h, $sb, 512); return ('0x' + $h.ToString('X') + ' [' + $sb.ToString() + ']') }
$p = Get-Process worldbox | Select-Object -First 1
$g = $p.MainWindowHandle
$fg = [Fc]::GetForegroundWindow()
Write-Output ('game=' + (T $g))
Write-Output ('fgBefore=' + (T $fg))
$ci = New-Object Fc+CURSORINFO; $ci.cbSize = [System.Runtime.InteropServices.Marshal]::SizeOf($ci); [void][Fc]::GetCursorInfo([ref]$ci)
Write-Output ('cursor=' + $ci.pt.X + ',' + $ci.pt.Y + ' flags=' + $ci.flags)
Write-Output ('virt=' + [Fc]::GetSystemMetrics(76) + ',' + [Fc]::GetSystemMetrics(77) + ' ' + [Fc]::GetSystemMetrics(78) + 'x' + [Fc]::GetSystemMetrics(79))
$ok = [Fc]::SetForegroundWindow($g)
Start-Sleep -Milliseconds 300
$fg2 = [Fc]::GetForegroundWindow()
Write-Output ('setFg=' + $ok + ' fgAfter=' + (T $fg2))