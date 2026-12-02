Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class WbInput {
 [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd,int nCmdShow);
 [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr hWnd);
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd,out uint processId);
 [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
 [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint idAttach,uint idAttachTo,bool attach);
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,int dx,int dy,uint data,int extra);
}
"@
Add-Type -AssemblyName System.Windows.Forms;Add-Type -AssemblyName System.Drawing
$p=Get-Process -Name worldbox -ErrorAction Stop|Where-Object{$_.MainWindowHandle -ne 0}|Select-Object -First 1;if($null -eq $p){Write-Host 'NO_GAME_WINDOW';exit 2}
$h=[IntPtr]$p.MainWindowHandle;[WbInput]::ShowWindow($h,9)|Out-Null;$fg=[WbInput]::GetForegroundWindow();$d=0;$ft=[WbInput]::GetWindowThreadProcessId($fg,[ref]$d);$id=0;$gt=[WbInput]::GetWindowThreadProcessId($h,[ref]$id);$ct=[WbInput]::GetCurrentThreadId();[WbInput]::AttachThreadInput($ct,$ft,$true)|Out-Null;[WbInput]::AttachThreadInput($ct,$gt,$true)|Out-Null;[WbInput]::BringWindowToTop($h)|Out-Null;[WbInput]::SetForegroundWindow($h)|Out-Null;[WbInput]::AttachThreadInput($ct,$gt,$false)|Out-Null;[WbInput]::AttachThreadInput($ct,$ft,$false)|Out-Null
[WbInput]::SetCursorPos(68,1072)|Out-Null;[WbInput]::mouse_event(0x0002,0,0,0,0);[WbInput]::mouse_event(0x0004,0,0,0,0);Start-Sleep -Milliseconds 400
$root=Split-Path -Parent $PSScriptRoot;$out=Join-Path $root 'backups/worldbox_clear_power_tool_20261123.png';$screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds;$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height;$g=[System.Drawing.Graphics]::FromImage($bmp);$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size);$bmp.Save($out,[System.Drawing.Imaging.ImageFormat]::Png);$g.Dispose();$bmp.Dispose();Write-Host "Cancelled power panel. Screenshot=$out"
