Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class WbTwo {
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
[WbTwo]::SetThreadDpiAwarenessContext([IntPtr](-4))|Out-Null
Add-Type -AssemblyName System.Windows.Forms;Add-Type -AssemblyName System.Drawing
$p=Get-Process -Name worldbox -ErrorAction Stop|Where-Object{$_.MainWindowHandle -ne 0}|Select-Object -First 1
$h=[IntPtr]$p.MainWindowHandle;[WbTwo]::ShowWindow($h,9)|Out-Null
$fg=[WbTwo]::GetForegroundWindow();$d=0;$ft=[WbTwo]::GetWindowThreadProcessId($fg,[ref]$d);$id=0;$gt=[WbTwo]::GetWindowThreadProcessId($h,[ref]$id);$ct=[WbTwo]::GetCurrentThreadId()
[WbTwo]::AttachThreadInput($ct,$ft,$true)|Out-Null;[WbTwo]::AttachThreadInput($ct,$gt,$true)|Out-Null
[WbTwo]::BringWindowToTop($h)|Out-Null;[WbTwo]::SetForegroundWindow($h)|Out-Null
[WbTwo]::AttachThreadInput($ct,$gt,$false)|Out-Null;[WbTwo]::AttachThreadInput($ct,$ft,$false)|Out-Null
Start-Sleep -Milliseconds 600
[WbTwo]::SetCursorPos(2470,462)|Out-Null
[WbTwo]::mouse_event(0x0002,0,0,0,0);[WbTwo]::mouse_event(0x0004,0,0,0,0)
Start-Sleep -Milliseconds 1800
$root=Split-Path -Parent $PSScriptRoot
$screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height
$g=[System.Drawing.Graphics]::FromImage($bmp);$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size)
$bmp.Save((Join-Path $root 'backups/worldbox_open_state_20261126.png'),[System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose();$bmp.Dispose()
Write-Host "SHOT-OPEN=$root"
