Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class WbOpenK {
 [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr v);
 [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h,int n);
 [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h,out uint p);
 [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
 [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a,uint b,bool c);
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,int dx,int dy,uint d2,int e);
}
"@
[WbOpenK]::SetThreadDpiAwarenessContext([IntPtr](-4))|Out-Null
Add-Type -AssemblyName System.Windows.Forms;Add-Type -AssemblyName System.Drawing
$p=Get-Process -Name worldbox -ErrorAction Stop|Where-Object{$_.MainWindowHandle -ne 0}|Select-Object -First 1
$h=[IntPtr]$p.MainWindowHandle;[WbOpenK]::ShowWindow($h,9)|Out-Null
$fg=[WbOpenK]::GetForegroundWindow();$d=0;$ft=[WbOpenK]::GetWindowThreadProcessId($fg,[ref]$d);$id=0;$gt=[WbOpenK]::GetWindowThreadProcessId($h,[ref]$id);$ct=[WbOpenK]::GetCurrentThreadId()
[WbOpenK]::AttachThreadInput($ct,$ft,$true)|Out-Null;[WbOpenK]::AttachThreadInput($ct,$gt,$true)|Out-Null
[WbOpenK]::BringWindowToTop($h)|Out-Null;[WbOpenK]::SetForegroundWindow($h)|Out-Null
[WbOpenK]::AttachThreadInput($ct,$gt,$false)|Out-Null;[WbOpenK]::AttachThreadInput($ct,$ft,$false)|Out-Null
Start-Sleep -Milliseconds 400
[WbOpenK]::SetCursorPos(1520,470)|Out-Null
[WbOpenK]::mouse_event(0x0002,0,0,0,0);[WbOpenK]::mouse_event(0x0004,0,0,0,0)
Start-Sleep -Milliseconds 1600
$root=Split-Path -Parent $PSScriptRoot
$out=Join-Path $root 'backups/worldbox_kingdom_open_20261126.png'
$screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height
$g=[System.Drawing.Graphics]::FromImage($bmp);$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size)
$bmp.Save($out,[System.Drawing.Imaging.ImageFormat]::Png);$g.Dispose();$bmp.Dispose()
Write-Host "SHOT=$out"
