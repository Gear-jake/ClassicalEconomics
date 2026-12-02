Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class WbClick2 {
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
[WbClick2]::SetThreadDpiAwarenessContext([IntPtr](-4))|Out-Null
Add-Type -AssemblyName System.Windows.Forms;Add-Type -AssemblyName System.Drawing
$p=Get-Process -Name worldbox -ErrorAction Stop|Where-Object{$_.MainWindowHandle -ne 0}|Select-Object -First 1
$h=[IntPtr]$p.MainWindowHandle;[WbClick2]::ShowWindow($h,9)|Out-Null
$fg=[WbClick2]::GetForegroundWindow();$d=0;$ft=[WbClick2]::GetWindowThreadProcessId($fg,[ref]$d);$id=0;$gt=[WbClick2]::GetWindowThreadProcessId($h,[ref]$id);$ct=[WbClick2]::GetCurrentThreadId()
[WbClick2]::AttachThreadInput($ct,$ft,$true)|Out-Null;[WbClick2]::AttachThreadInput($ct,$gt,$true)|Out-Null
[WbClick2]::BringWindowToTop($h)|Out-Null;[WbClick2]::SetForegroundWindow($h)|Out-Null
[WbClick2]::AttachThreadInput($ct,$gt,$false)|Out-Null;[WbClick2]::AttachThreadInput($ct,$ft,$false)|Out-Null
[WbClick2]::SetCursorPos(2470,462)|Out-Null
[WbClick2]::mouse_event(0x0002,0,0,0,0);[WbClick2]::mouse_event(0x0004,0,0,0,0)
Start-Sleep -Milliseconds 900
$root=Split-Path -Parent $PSScriptRoot
$out=Join-Path $root 'backups/worldbox_panel_v3_20261125.png'
$screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height
$g=[System.Drawing.Graphics]::FromImage($bmp);$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size)
$bmp.Save($out,[System.Drawing.Imaging.ImageFormat]::Png);$g.Dispose();$bmp.Dispose()
Write-Host "SHOT=$out"
