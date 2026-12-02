Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class WbZoom {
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
[WbZoom]::SetThreadDpiAwarenessContext([IntPtr](-4))|Out-Null
Add-Type -AssemblyName System.Windows.Forms;Add-Type -AssemblyName System.Drawing
$p=Get-Process -Name worldbox -ErrorAction Stop|Where-Object{$_.MainWindowHandle -ne 0}|Select-Object -First 1
$h=[IntPtr]$p.MainWindowHandle;[WbZoom]::ShowWindow($h,9)|Out-Null
$fg=[WbZoom]::GetForegroundWindow();$d=0;$ft=[WbZoom]::GetWindowThreadProcessId($fg,[ref]$d);$id=0;$gt=[WbZoom]::GetWindowThreadProcessId($h,[ref]$id);$ct=[WbZoom]::GetCurrentThreadId()
[WbZoom]::AttachThreadInput($ct,$ft,$true)|Out-Null;[WbZoom]::AttachThreadInput($ct,$gt,$true)|Out-Null
[WbZoom]::BringWindowToTop($h)|Out-Null;[WbZoom]::SetForegroundWindow($h)|Out-Null
[WbZoom]::AttachThreadInput($ct,$gt,$false)|Out-Null;[WbZoom]::AttachThreadInput($ct,$ft,$false)|Out-Null
Start-Sleep -Milliseconds 400
[System.Windows.Forms.SendKeys]::SendWait('{ESC}')
Start-Sleep -Milliseconds 600
[WbZoom]::SetCursorPos(1280,720)|Out-Null
for ($i=0; $i -lt 7; $i++) { [WbZoom]::mouse_event(0x0800,0,0,0x00780000,0); Start-Sleep -Milliseconds 120 }
Start-Sleep -Milliseconds 900
$root=Split-Path -Parent $PSScriptRoot
$out=Join-Path $root 'backups/worldbox_world_view_20261125.png'
$screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height
$g=[System.Drawing.Graphics]::FromImage($bmp);$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size)
$bmp.Save($out,[System.Drawing.Imaging.ImageFormat]::Png);$g.Dispose();$bmp.Dispose()
Write-Host "SHOT=$out"
