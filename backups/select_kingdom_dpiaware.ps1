Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class WbSelectApi {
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
 [DllImport("user32.dll",CharSet=CharSet.Auto)] public static extern int GetWindowText(IntPtr hWnd,StringBuilder text,int maxCount);
}
"@
[WbSelectApi]::SetThreadDpiAwarenessContext([IntPtr](-4))|Out-Null
Add-Type -AssemblyName System.Windows.Forms;Add-Type -AssemblyName System.Drawing
$p=Get-Process -Name worldbox -ErrorAction Stop|Where-Object{$_.MainWindowHandle -ne 0}|Select-Object -First 1;if($null -eq $p){Write-Host 'NO_WINDOW';exit 2}
$h=[IntPtr]$p.MainWindowHandle;[WbSelectApi]::ShowWindow($h,9)|Out-Null;$fg=[WbSelectApi]::GetForegroundWindow();$d=0;$ft=[WbSelectApi]::GetWindowThreadProcessId($fg,[ref]$d);$pid2=0;$gt=[WbSelectApi]::GetWindowThreadProcessId($h,[ref]$pid2);$ct=[WbSelectApi]::GetCurrentThreadId();[WbSelectApi]::AttachThreadInput($ct,$ft,$true)|Out-Null;[WbSelectApi]::AttachThreadInput($ct,$gt,$true)|Out-Null;[WbSelectApi]::BringWindowToTop($h)|Out-Null;[WbSelectApi]::SetForegroundWindow($h)|Out-Null;[WbSelectApi]::AttachThreadInput($ct,$gt,$false)|Out-Null;[WbSelectApi]::AttachThreadInput($ct,$ft,$false)|Out-Null
[WbSelectApi]::SetCursorPos(1390,418)|Out-Null;[WbSelectApi]::mouse_event(0x0002,0,0,0,0);[WbSelectApi]::mouse_event(0x0004,0,0,0,0);Start-Sleep -Milliseconds 450
$active=[WbSelectApi]::GetForegroundWindow();$title=New-Object System.Text.StringBuilder 256;[WbSelectApi]::GetWindowText($active,$title,256)|Out-Null
$root=Split-Path -Parent $PSScriptRoot;$out=Join-Path $root 'backups/worldbox_native_kingdom_after_rectfix_20261123.png';$screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds;$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height;$g=[System.Drawing.Graphics]::FromImage($bmp);$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size);$bmp.Save($out,[System.Drawing.Imaging.ImageFormat]::Png);$g.Dispose();$bmp.Dispose();Write-Host "CLICK=1390,418 PID=$($p.Id) TITLE=$title SCREENSHOT=$out"
