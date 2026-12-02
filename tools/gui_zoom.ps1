
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public struct RECT { public int Left, Top, Right, Bottom; }
public class Z {
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
  [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, uint dx, uint dy, int d, int e);
  public static IntPtr Find(string t) { IntPtr f = IntPtr.Zero; EnumWindows((h,l) => { var sb = new StringBuilder(256); GetWindowText(h, sb, 256); if (sb.ToString() == t) { f = h; return false; } return true; }, IntPtr.Zero); return f; }
}
"@
$h = [Z]::Find("WorldBox")
$r = New-Object RECT
[Z]::GetWindowRect($h, [ref]$r) | Out-Null
[Z]::SetForegroundWindow($h) | Out-Null
Start-Sleep -Milliseconds 400
[Z]::SetCursorPos($r.Left + 1190, $r.Top + 640) | Out-Null
Start-Sleep -Milliseconds 200
for ($i=0; $i -lt 5; $i++) { [Z]::mouse_event(0x0800, 0, 0, 120, 0); Start-Sleep -Milliseconds 250 }
Start-Sleep -Milliseconds 1200
$w = $r.Right - $r.Left; $hh = $r.Bottom - $r.Top
$bmp = New-Object System.Drawing.Bitmap $w, $hh
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($r.Left, $r.Top, 0, 0, (New-Object System.Drawing.Size $w, $hh))
$bmp.Save("C:\Users\Public\_zoom.png", [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $bmp.Dispose()
Write-Output "ZOOMED"
