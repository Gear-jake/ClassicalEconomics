
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public struct RECT { public int Left, Top, Right, Bottom; }
public class K {
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
  [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint f, int e);
  public static IntPtr Find(string t) { IntPtr f = IntPtr.Zero; EnumWindows((h,l) => { var sb = new StringBuilder(256); GetWindowText(h, sb, 256); if (sb.ToString() == t) { f = h; return false; } return true; }, IntPtr.Zero); return f; }
}
"@
$h = [K]::Find("WorldBox")
[K]::SetForegroundWindow($h) | Out-Null
Start-Sleep -Milliseconds 400
[K]::keybd_event(0x1B, 0, 0, 0); Start-Sleep -Milliseconds 80; [K]::keybd_event(0x1B, 0, 2, 0)
Start-Sleep -Milliseconds 1200
$r = New-Object RECT; [K]::GetWindowRect($h, [ref]$r) | Out-Null
$w = $r.Right - $r.Left; $hh = $r.Bottom - $r.Top
$bmp = New-Object System.Drawing.Bitmap $w, $hh
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($r.Left, $r.Top, 0, 0, (New-Object System.Drawing.Size $w, $hh))
$bmp.Save("C:\Users\Public\_menu.png", [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $bmp.Dispose()
Write-Output "MENU_SHOT"
