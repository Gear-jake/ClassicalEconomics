Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class WbTabC {
 [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr v);
 [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h,int n);
 [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h,out uint p);
 [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
 [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a,uint b,bool c);
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,int dx,int dy,uint d,int e);
}
"@
[WbTabC]::SetThreadDpiAwarenessContext([IntPtr](-4))|Out-Null
Add-Type -AssemblyName System.Windows.Forms;Add-Type -AssemblyName System.Drawing
$p=Get-Process -Name worldbox -ErrorAction Stop|Where-Object{$_.MainWindowHandle -ne 0}|Select-Object -First 1
$h=[IntPtr]$p.MainWindowHandle;[WbTabC]::ShowWindow($h,9)|Out-Null
$fg=[WbTabC]::GetForegroundWindow();$d=0;$ft=[WbTabC]::GetWindowThreadProcessId($fg,[ref]$d);$id=0;$gt=[WbTabC]::GetWindowThreadProcessId($h,[ref]$id);$ct=[WbTabC]::GetCurrentThreadId()
[WbTabC]::AttachThreadInput($ct,$ft,$true)|Out-Null;[WbTabC]::AttachThreadInput($ct,$gt,$true)|Out-Null
[WbTabC]::BringWindowToTop($h)|Out-Null;[WbTabC]::SetForegroundWindow($h)|Out-Null
[WbTabC]::AttachThreadInput($ct,$gt,$false)|Out-Null;[WbTabC]::AttachThreadInput($ct,$ft,$false)|Out-Null
[WbTabC]::SetCursorPos(1240,1130)|Out-Null
[WbTabC]::mouse_event(0x0002,0,0,0,0);[WbTabC]::mouse_event(0x0004,0,0,0,0)
Start-Sleep -Milliseconds 600
[WbTabC]::SetCursorPos(932,1152)|Out-Null
[WbTabC]::mouse_event(0x0002,0,0,0,0);[WbTabC]::mouse_event(0x0004,0,0,0,0)
Start-Sleep -Milliseconds 600
$root=Split-Path -Parent $PSScriptRoot;$out=Join-Path $root 'backups/worldbox_powers2_20261124.png'
$screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds;$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height
$g=[System.Drawing.Graphics]::FromImage($bmp);$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size)
$bmp.Save($out,[System.Drawing.Imaging.ImageFormat]::Png);$g.Dispose();$bmp.Dispose();Write-Host "SHOT=$out"
