Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class WbPrev {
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
[WbPrev]::SetThreadDpiAwarenessContext([IntPtr](-4))|Out-Null
Add-Type -AssemblyName System.Windows.Forms;Add-Type -AssemblyName System.Drawing
$p=Get-Process -Name worldbox -ErrorAction Stop|Where-Object{$_.MainWindowHandle -ne 0}|Select-Object -First 1
$h=[IntPtr]$p.MainWindowHandle;[WbPrev]::ShowWindow($h,9)|Out-Null
$fg=[WbPrev]::GetForegroundWindow();$d=0;$ft=[WbPrev]::GetWindowThreadProcessId($fg,[ref]$d);$id=0;$gt=[WbPrev]::GetWindowThreadProcessId($h,[ref]$id);$ct=[WbPrev]::GetCurrentThreadId()
[WbPrev]::AttachThreadInput($ct,$ft,$true)|Out-Null;[WbPrev]::AttachThreadInput($ct,$gt,$true)|Out-Null
[WbPrev]::BringWindowToTop($h)|Out-Null;[WbPrev]::SetForegroundWindow($h)|Out-Null
[WbPrev]::AttachThreadInput($ct,$gt,$false)|Out-Null;[WbPrev]::AttachThreadInput($ct,$ft,$false)|Out-Null
Start-Sleep -Milliseconds 400
# 关掉联盟卡
[WbPrev]::SetCursorPos(213,787)|Out-Null
[WbPrev]::mouse_event(0x0002,0,0,0,0);[WbPrev]::mouse_event(0x0004,0,0,0,0)
Start-Sleep -Milliseconds 700
# 打开王国面板（无选中时走预览入口）
[WbPrev]::SetCursorPos(2470,462)|Out-Null
[WbPrev]::mouse_event(0x0002,0,0,0,0);[WbPrev]::mouse_event(0x0004,0,0,0,0)
Start-Sleep -Milliseconds 1400
$root=Split-Path -Parent $PSScriptRoot
$out=Join-Path $root 'backups/worldbox_preview_round2_20261125.png'
$screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height
$g=[System.Drawing.Graphics]::FromImage($bmp);$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size)
$bmp.Save($out,[System.Drawing.Imaging.ImageFormat]::Png);$g.Dispose();$bmp.Dispose()
Write-Host "SHOT=$out"
