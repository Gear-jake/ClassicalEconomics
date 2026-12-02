Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class WbSideClick {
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
[WbSideClick]::SetThreadDpiAwarenessContext([IntPtr](-4))|Out-Null
Add-Type -AssemblyName System.Windows.Forms;Add-Type -AssemblyName System.Drawing
$p=Get-Process -Name worldbox -ErrorAction Stop|Where-Object{$_.MainWindowHandle -ne 0}|Select-Object -First 1;$h=[IntPtr]$p.MainWindowHandle;[WbSideClick]::ShowWindow($h,9)|Out-Null;$fg=[WbSideClick]::GetForegroundWindow();$d=0;$ft=[WbSideClick]::GetWindowThreadProcessId($fg,[ref]$d);$id=0;$gt=[WbSideClick]::GetWindowThreadProcessId($h,[ref]$id);$ct=[WbSideClick]::GetCurrentThreadId();[WbSideClick]::AttachThreadInput($ct,$ft,$true)|Out-Null;[WbSideClick]::AttachThreadInput($ct,$gt,$true)|Out-Null;[WbSideClick]::BringWindowToTop($h)|Out-Null;[WbSideClick]::SetForegroundWindow($h)|Out-Null;[WbSideClick]::AttachThreadInput($ct,$gt,$false)|Out-Null;[WbSideClick]::AttachThreadInput($ct,$ft,$false)|Out-Null
[WbSideClick]::SetCursorPos(2490,770)|Out-Null;[WbSideClick]::mouse_event(0x0002,0,0,0,0);[WbSideClick]::mouse_event(0x0004,0,0,0,0);Start-Sleep -Milliseconds 500
$root=Split-Path -Parent $PSScriptRoot;$out=Join-Path $root 'backups/worldbox_sidebar_kingdom_toggle_20261123.png';$screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds;$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height;$g=[System.Drawing.Graphics]::FromImage($bmp);$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size);$bmp.Save($out,[System.Drawing.Imaging.ImageFormat]::Png);$g.Dispose();$bmp.Dispose();Write-Host "TOGGLE=2490,770 PID=$($p.Id) SCREENSHOT=$out"
