$ErrorActionPreference='Stop'
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public class MX2 {
  [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int cx, int cy, uint f);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
  [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
}
'@
[void][MX2]::SetProcessDpiAwarenessContext([IntPtr](-4))
$p = Get-Process worldbox | Select-Object -First 1
$h = $p.MainWindowHandle
[void][MX2]::ShowWindow($h, 9)
Start-Sleep -Milliseconds 500
[void][MX2]::SetWindowPos($h, [IntPtr]::Zero, -3, -1600, 2563, 1600, 0x0040)
Start-Sleep -Milliseconds 1500
[void][MX2]::SetForegroundWindow($h)
Start-Sleep -Milliseconds 800
$r = New-Object MX2+RECT; [void][MX2]::GetWindowRect($h, [ref]$r)
$c = New-Object MX2+RECT; [void][MX2]::GetClientRect($h, [ref]$c)
$pt = New-Object MX2+POINT; [void][MX2]::ClientToScreen($h, [ref]$pt)
'win=' + $r.Left + ',' + $r.Top + ',' + $r.Right + ',' + $r.Bottom + ' client=' + $c.Right + 'x' + $c.Bottom + ' origin=' + $pt.X + ',' + $pt.Y
