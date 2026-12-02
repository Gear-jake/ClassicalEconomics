
param([int]$X = 0, [int]$Y = 0)
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public struct RECT { public int Left, Top, Right, Bottom; }
public class G {
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
  [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
  [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h, int x, int y, int w, int hh, bool repaint);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, uint dx, uint dy, uint d, int e);
  public static IntPtr Find(string title) {
    IntPtr found = IntPtr.Zero;
    EnumWindows((h,l) => { var sb = new StringBuilder(256); GetWindowText(h, sb, 256); if (sb.ToString() == title) { found = h; return false; } return true; }, IntPtr.Zero);
    return found;
  }
}
"@
$h = [G]::Find("WorldBox")
if ($h -eq [IntPtr]::Zero) { Write-Output "NO_WINDOW"; exit 1 }
[G]::ShowWindow($h, 9) | Out-Null
[G]::MoveWindow($h, 40, 40, 1900, 1000, $true) | Out-Null
[G]::SetForegroundWindow($h) | Out-Null
Start-Sleep -Milliseconds 800
$r = New-Object RECT
[G]::GetWindowRect($h, [ref]$r) | Out-Null
$ax = $r.Left + $X; $ay = $r.Top + $Y
if ($X -gt 0) {
  [G]::SetCursorPos($ax, $ay) | Out-Null
  Start-Sleep -Milliseconds 200
  [G]::mouse_event(0x02,0,0,0,0); Start-Sleep -Milliseconds 80; [G]::mouse_event(0x04,0,0,0,0)
  Write-Output ("CLICKED " + $ax + "," + $ay)
  Start-Sleep -Milliseconds 2500
}
function Shot([string]$path) {
  $rr = New-Object RECT
  [G]::GetWindowRect($h, [ref]$rr) | Out-Null
  $w = $rr.Right - $rr.Left; $hh = $rr.Bottom - $rr.Top
  $bmp = New-Object System.Drawing.Bitmap $w, $hh
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen($rr.Left, $rr.Top, 0, 0, (New-Object System.Drawing.Size $w, $hh))
  $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
  $g.Dispose(); $bmp.Dispose()
}
$p1 = "C:\Users\Public\_pr1.png"
$p2 = "C:\Users\Public\_pr2.png"
Shot $p1
Start-Sleep -Milliseconds 900
Shot $p2
Write-Output ("SHOTS " + $p1 + " " + $p2)
