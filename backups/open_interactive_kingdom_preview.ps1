Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class WbPreviewOpen {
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
[WbPreviewOpen]::SetThreadDpiAwarenessContext([IntPtr](-4))|Out-Null
Add-Type -AssemblyName System.Windows.Forms;Add-Type -AssemblyName System.Drawing
$p=Get-Process -Name worldbox -ErrorAction Stop|Where-Object{$_.MainWindowHandle -ne 0}|Select-Object -First 1;$h=[IntPtr]$p.MainWindowHandle;[WbPreviewOpen]::ShowWindow($h,9)|Out-Null;$fg=[WbPreviewOpen]::GetForegroundWindow();$d=0;$ft=[WbPreviewOpen]::GetWindowThreadProcessId($fg,[ref]$d);$id=0;$gt=[WbPreviewOpen]::GetWindowThreadProcessId($h,[ref]$id);$ct=[WbPreviewOpen]::GetCurrentThreadId();[WbPreviewOpen]::AttachThreadInput($ct,$ft,$true)|Out-Null;[WbPreviewOpen]::AttachThreadInput($ct,$gt,$true)|Out-Null;[WbPreviewOpen]::BringWindowToTop($h)|Out-Null;[WbPreviewOpen]::SetForegroundWindow($h)|Out-Null;[WbPreviewOpen]::AttachThreadInput($ct,$gt,$false)|Out-Null;[WbPreviewOpen]::AttachThreadInput($ct,$ft,$false)|Out-Null
[WbPreviewOpen]::SetCursorPos(2490,770)|Out-Null;[WbPreviewOpen]::mouse_event(0x0002,0,0,0,0);[WbPreviewOpen]::mouse_event(0x0004,0,0,0,0);Start-Sleep -Milliseconds 450
$root=Split-Path -Parent $PSScriptRoot;$out=Join-Path $root 'backups/worldbox_interactive_preview_open_20261123.png';$screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds;$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height;$g=[System.Drawing.Graphics]::FromImage($bmp);$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size);$bmp.Save($out,[System.Drawing.Imaging.ImageFormat]::Png);$g.Dispose();$bmp.Dispose();Write-Host "Clicked KingdomPanel sidebar; $out"
