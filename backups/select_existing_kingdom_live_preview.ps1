Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class WbOpenPreview {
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
 [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
}
"@
[WbOpenPreview]::SetThreadDpiAwarenessContext([IntPtr](-4))|Out-Null
Add-Type -AssemblyName System.Windows.Forms;Add-Type -AssemblyName System.Drawing
$p=Get-Process -Name worldbox -ErrorAction Stop|Where-Object{$_.MainWindowHandle -ne 0}|Select-Object -First 1;$h=[IntPtr]$p.MainWindowHandle;[WbOpenPreview]::ShowWindow($h,9)|Out-Null;$fg=[WbOpenPreview]::GetForegroundWindow();$d=0;$ft=[WbOpenPreview]::GetWindowThreadProcessId($fg,[ref]$d);$id=0;$gt=[WbOpenPreview]::GetWindowThreadProcessId($h,[ref]$id);$ct=[WbOpenPreview]::GetCurrentThreadId();[WbOpenPreview]::AttachThreadInput($ct,$ft,$true)|Out-Null;[WbOpenPreview]::AttachThreadInput($ct,$gt,$true)|Out-Null;[WbOpenPreview]::BringWindowToTop($h)|Out-Null;[WbOpenPreview]::SetForegroundWindow($h)|Out-Null;[WbOpenPreview]::AttachThreadInput($ct,$gt,$false)|Out-Null;[WbOpenPreview]::AttachThreadInput($ct,$ft,$false)|Out-Null
[System.Windows.Forms.SendKeys]::SendWait('{ESC}');Start-Sleep -Milliseconds 200
[WbOpenPreview]::SetCursorPos(1088,344)|Out-Null;[WbOpenPreview]::mouse_event(0x0002,0,0,0,0);[WbOpenPreview]::mouse_event(0x0004,0,0,0,0);Start-Sleep -Milliseconds 500
$root=Split-Path -Parent $PSScriptRoot;$out=Join-Path $root 'backups/worldbox_select_for_live_preview_20261123.png';$screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds;$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height;$g=[System.Drawing.Graphics]::FromImage($bmp);$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size);$bmp.Save($out,[System.Drawing.Imaging.ImageFormat]::Png);$g.Dispose();$bmp.Dispose();Write-Host "Selected existing Kingdom at 1088,344; $out"
