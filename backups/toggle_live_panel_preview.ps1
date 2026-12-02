Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class WbPreviewToggle {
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
[WbPreviewToggle]::SetThreadDpiAwarenessContext([IntPtr](-4))|Out-Null
Add-Type -AssemblyName System.Windows.Forms;Add-Type -AssemblyName System.Drawing
$p=Get-Process -Name worldbox -ErrorAction Stop|Where-Object{$_.MainWindowHandle -ne 0}|Select-Object -First 1;$h=[IntPtr]$p.MainWindowHandle;[WbPreviewToggle]::ShowWindow($h,9)|Out-Null;$fg=[WbPreviewToggle]::GetForegroundWindow();$d=0;$ft=[WbPreviewToggle]::GetWindowThreadProcessId($fg,[ref]$d);$id=0;$gt=[WbPreviewToggle]::GetWindowThreadProcessId($h,[ref]$id);$ct=[WbPreviewToggle]::GetCurrentThreadId();[WbPreviewToggle]::AttachThreadInput($ct,$ft,$true)|Out-Null;[WbPreviewToggle]::AttachThreadInput($ct,$gt,$true)|Out-Null;[WbPreviewToggle]::BringWindowToTop($h)|Out-Null;[WbPreviewToggle]::SetForegroundWindow($h)|Out-Null;[WbPreviewToggle]::AttachThreadInput($ct,$gt,$false)|Out-Null;[WbPreviewToggle]::AttachThreadInput($ct,$ft,$false)|Out-Null
[System.Windows.Forms.SendKeys]::SendWait('{ESC}');Start-Sleep -Milliseconds 200
[WbPreviewToggle]::SetCursorPos(2490,770)|Out-Null;[WbPreviewToggle]::mouse_event(0x0002,0,0,0,0);[WbPreviewToggle]::mouse_event(0x0004,0,0,0,0);Start-Sleep -Milliseconds 400
$root=Split-Path -Parent $PSScriptRoot;$out=Join-Path $root 'backups/worldbox_preview_toggle_20261123.png';$screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds;$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height;$g=[System.Drawing.Graphics]::FromImage($bmp);$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size);$bmp.Save($out,[System.Drawing.Imaging.ImageFormat]::Png);$g.Dispose();$bmp.Dispose();Write-Host "Toggled panel option without map click; $out"
