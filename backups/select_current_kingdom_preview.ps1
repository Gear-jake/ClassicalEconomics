Add-Type -TypeDefinition @"
using System;using System.Runtime.InteropServices;
public static class WbSelectPreview {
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
[WbSelectPreview]::SetThreadDpiAwarenessContext([IntPtr](-4))|Out-Null
Add-Type -AssemblyName System.Windows.Forms;Add-Type -AssemblyName System.Drawing
$p=Get-Process -Name worldbox -ErrorAction Stop|Where-Object{$_.MainWindowHandle -ne 0}|Select-Object -First 1;$h=[IntPtr]$p.MainWindowHandle;[WbSelectPreview]::ShowWindow($h,9)|Out-Null;$fg=[WbSelectPreview]::GetForegroundWindow();$d=0;$ft=[WbSelectPreview]::GetWindowThreadProcessId($fg,[ref]$d);$id=0;$gt=[WbSelectPreview]::GetWindowThreadProcessId($h,[ref]$id);$ct=[WbSelectPreview]::GetCurrentThreadId();[WbSelectPreview]::AttachThreadInput($ct,$ft,$true)|Out-Null;[WbSelectPreview]::AttachThreadInput($ct,$gt,$true)|Out-Null;[WbSelectPreview]::BringWindowToTop($h)|Out-Null;[WbSelectPreview]::SetForegroundWindow($h)|Out-Null;[WbSelectPreview]::AttachThreadInput($ct,$gt,$false)|Out-Null;[WbSelectPreview]::AttachThreadInput($ct,$ft,$false)|Out-Null
[WbSelectPreview]::SetCursorPos(1310,280)|Out-Null;[WbSelectPreview]::mouse_event(0x0002,0,0,0,0);[WbSelectPreview]::mouse_event(0x0004,0,0,0,0);Start-Sleep -Milliseconds 450
$root=Split-Path -Parent $PSScriptRoot;$out=Join-Path $root 'backups/worldbox_selected_kingdom_preview_20261123.png';$screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds;$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height;$g=[System.Drawing.Graphics]::FromImage($bmp);$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size);$bmp.Save($out,[System.Drawing.Imaging.ImageFormat]::Png);$g.Dispose();$bmp.Dispose();Write-Host "Selected 牧国; $out"
