Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class WbLab {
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
[WbLab]::SetThreadDpiAwarenessContext([IntPtr](-4))|Out-Null
Add-Type -AssemblyName System.Windows.Forms;Add-Type -AssemblyName System.Drawing
$p=Get-Process -Name worldbox -ErrorAction Stop|Where-Object{$_.MainWindowHandle -ne 0}|Select-Object -First 1
$h=[IntPtr]$p.MainWindowHandle;[WbLab]::ShowWindow($h,9)|Out-Null
$fg=[WbLab]::GetForegroundWindow();$d=0;$ft=[WbLab]::GetWindowThreadProcessId($fg,[ref]$d);$id=0;$gt=[WbLab]::GetWindowThreadProcessId($h,[ref]$id);$ct=[WbLab]::GetCurrentThreadId()
[WbLab]::AttachThreadInput($ct,$ft,$true)|Out-Null;[WbLab]::AttachThreadInput($ct,$gt,$true)|Out-Null
[WbLab]::BringWindowToTop($h)|Out-Null;[WbLab]::SetForegroundWindow($h)|Out-Null
[WbLab]::AttachThreadInput($ct,$gt,$false)|Out-Null;[WbLab]::AttachThreadInput($ct,$ft,$false)|Out-Null
Start-Sleep -Milliseconds 500
[WbLab]::SetCursorPos(1140,485)|Out-Null
[WbLab]::mouse_event(0x0002,0,0,0,0);[WbLab]::mouse_event(0x0004,0,0,0,0)
Start-Sleep -Milliseconds 1800
$root=Split-Path -Parent $PSScriptRoot
$out=Join-Path $root 'backups/worldbox_panel_label_20261126.png'
$screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height
$g=[System.Drawing.Graphics]::FromImage($bmp);$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size)
$bmp.Save($out,[System.Drawing.Imaging.ImageFormat]::Png);$g.Dispose();$bmp.Dispose()
Write-Host "SHOT=$out"
