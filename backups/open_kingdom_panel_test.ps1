Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class WbOpenKingdom {
 [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd,int nCmdShow);
 [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr hWnd);
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd,out uint processId);
 [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
 [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint idAttach,uint idAttachTo,bool attach);
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,int dx,int dy,uint data,int extra);
 [DllImport("user32.dll",CharSet=CharSet.Auto)] public static extern int GetWindowText(IntPtr hWnd,StringBuilder text,int maxCount);
}
"@
Add-Type -AssemblyName System.Windows.Forms;Add-Type -AssemblyName System.Drawing
$p=Get-Process -Name worldbox -ErrorAction Stop|Where-Object{$_.MainWindowHandle -ne 0}|Select-Object -First 1
$h=[IntPtr]$p.MainWindowHandle;[WbOpenKingdom]::ShowWindow($h,9)|Out-Null;$fg=[WbOpenKingdom]::GetForegroundWindow();$d=0;$ft=[WbOpenKingdom]::GetWindowThreadProcessId($fg,[ref]$d);$id=0;$gt=[WbOpenKingdom]::GetWindowThreadProcessId($h,[ref]$id);$ct=[WbOpenKingdom]::GetCurrentThreadId();[WbOpenKingdom]::AttachThreadInput($ct,$ft,$true)|Out-Null;[WbOpenKingdom]::AttachThreadInput($ct,$gt,$true)|Out-Null;[WbOpenKingdom]::BringWindowToTop($h)|Out-Null;[WbOpenKingdom]::SetForegroundWindow($h)|Out-Null;[WbOpenKingdom]::AttachThreadInput($ct,$gt,$false)|Out-Null;[WbOpenKingdom]::AttachThreadInput($ct,$ft,$false)|Out-Null
[WbOpenKingdom]::SetCursorPos(1440,412)|Out-Null;[WbOpenKingdom]::mouse_event(0x0002,0,0,0,0);[WbOpenKingdom]::mouse_event(0x0004,0,0,0,0);Start-Sleep -Milliseconds 400
$active=[WbOpenKingdom]::GetForegroundWindow();$title=New-Object System.Text.StringBuilder 256;[WbOpenKingdom]::GetWindowText($active,$title,256)|Out-Null
$root=Split-Path -Parent $PSScriptRoot;$out=Join-Path $root 'backups/worldbox_deployed_kingdom_panel_20261123.png';$screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds;$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height;$g=[System.Drawing.Graphics]::FromImage($bmp);$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size);$bmp.Save($out,[System.Drawing.Imaging.ImageFormat]::Png);$g.Dispose();$bmp.Dispose();Write-Host "CLICK=1440,412 PID=$($p.Id) TITLE=$title SCREENSHOT=$out"
