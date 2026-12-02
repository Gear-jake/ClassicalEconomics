Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class Shot1 {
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
[Shot1]::SetThreadDpiAwarenessContext([IntPtr](-4))|Out-Null
Add-Type -AssemblyName System.Windows.Forms;Add-Type -AssemblyName System.Drawing
$p=Get-Process -Name worldbox -ErrorAction Stop|Where-Object{$_.MainWindowHandle -ne 0}|Select-Object -First 1
$h=[IntPtr]$p.MainWindowHandle;[Shot1]::ShowWindow($h,9)|Out-Null
$fg=[Shot1]::GetForegroundWindow();$d=0;$ft=[Shot1]::GetWindowThreadProcessId($fg,[ref]$d);$id=0;$gt=[Shot1]::GetWindowThreadProcessId($h,[ref]$id);$ct=[Shot1]::GetCurrentThreadId()
[Shot1]::AttachThreadInput($ct,$ft,$true)|Out-Null;[Shot1]::AttachThreadInput($ct,$gt,$true)|Out-Null
[Shot1]::BringWindowToTop($h)|Out-Null;[Shot1]::SetForegroundWindow($h)|Out-Null
[Shot1]::AttachThreadInput($ct,$gt,$false)|Out-Null;[Shot1]::AttachThreadInput($ct,$ft,$false)|Out-Null
Start-Sleep -Milliseconds 600
$root=Split-Path -Parent $PSScriptRoot
$screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height
$g=[System.Drawing.Graphics]::FromImage($bmp);$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size)
$bmp.Save((Join-Path $root 'backups/shot_world_20261126.png'),[System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose();$bmp.Dispose()
Write-Host 'ok'
