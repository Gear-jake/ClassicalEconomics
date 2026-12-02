Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class WbTabApi {
 [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr value);
 [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd,int nCmdShow);
 [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr hWnd);
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd,out uint processId);
 [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
 [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a,uint b,bool attach);
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,int dx,int dy,uint data,int extra);
}
"@
[WbTabApi]::SetThreadDpiAwarenessContext([IntPtr](-4))|Out-Null
Add-Type -AssemblyName System.Windows.Forms;Add-Type -AssemblyName System.Drawing
$p=Get-Process -Name worldbox -ErrorAction Stop|Where-Object{$_.MainWindowHandle -ne 0}|Select-Object -First 1;$h=[IntPtr]$p.MainWindowHandle;[WbTabApi]::ShowWindow($h,9)|Out-Null;$fg=[WbTabApi]::GetForegroundWindow();$d=0;$ft=[WbTabApi]::GetWindowThreadProcessId($fg,[ref]$d);$id=0;$gt=[WbTabApi]::GetWindowThreadProcessId($h,[ref]$id);$ct=[WbTabApi]::GetCurrentThreadId();[WbTabApi]::AttachThreadInput($ct,$ft,$true)|Out-Null;[WbTabApi]::AttachThreadInput($ct,$gt,$true)|Out-Null;[WbTabApi]::BringWindowToTop($h)|Out-Null;[WbTabApi]::SetForegroundWindow($h)|Out-Null;[WbTabApi]::AttachThreadInput($ct,$gt,$false)|Out-Null;[WbTabApi]::AttachThreadInput($ct,$ft,$false)|Out-Null
[WbTabApi]::SetCursorPos(905,680)|Out-Null;[WbTabApi]::mouse_event(0x0002,0,0,0,0);[WbTabApi]::mouse_event(0x0004,0,0,0,0);Start-Sleep -Milliseconds 350
$root=Split-Path -Parent $PSScriptRoot;$out=Join-Path $root 'backups/worldbox_city_tab_acceptance_20261123.png';$screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds;$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height;$g=[System.Drawing.Graphics]::FromImage($bmp);$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size);$bmp.Save($out,[System.Drawing.Imaging.ImageFormat]::Png);$g.Dispose();$bmp.Dispose();Write-Host "Clicked Cities tab; screenshot=$out"
