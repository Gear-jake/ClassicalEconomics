Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class WbEscApi {
 [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd,int nCmdShow);
 [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr hWnd);
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd,out uint processId);
 [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
 [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint idAttach,uint idAttachTo,bool attach);
 [DllImport("user32.dll",CharSet=CharSet.Auto)] public static extern int GetWindowText(IntPtr hWnd,System.Text.StringBuilder text,int maxCount);
}
"@
Add-Type -AssemblyName System.Windows.Forms;Add-Type -AssemblyName System.Drawing
$p=Get-Process -Name worldbox -ErrorAction Stop|Where-Object{$_.MainWindowHandle -ne 0}|Select-Object -First 1;if($null -eq $p){Write-Host 'NO_GAME_WINDOW';exit 2}
$h=[IntPtr]$p.MainWindowHandle;[WbEscApi]::ShowWindow($h,9)|Out-Null;$fg=[WbEscApi]::GetForegroundWindow();$d=0;$ft=[WbEscApi]::GetWindowThreadProcessId($fg,[ref]$d);$id=0;$gt=[WbEscApi]::GetWindowThreadProcessId($h,[ref]$id);$ct=[WbEscApi]::GetCurrentThreadId();[WbEscApi]::AttachThreadInput($ct,$ft,$true)|Out-Null;[WbEscApi]::AttachThreadInput($ct,$gt,$true)|Out-Null;[WbEscApi]::BringWindowToTop($h)|Out-Null;[WbEscApi]::SetForegroundWindow($h)|Out-Null;[WbEscApi]::AttachThreadInput($ct,$gt,$false)|Out-Null;[WbEscApi]::AttachThreadInput($ct,$ft,$false)|Out-Null
[System.Windows.Forms.SendKeys]::SendWait('{ESC}');Start-Sleep -Milliseconds 350
$active=[WbEscApi]::GetForegroundWindow();$title=New-Object System.Text.StringBuilder 256;[WbEscApi]::GetWindowText($active,$title,256)|Out-Null
$root=Split-Path -Parent $PSScriptRoot;$out=Join-Path $root 'backups/worldbox_escape_20261123.png';$screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds;$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height;$g=[System.Drawing.Graphics]::FromImage($bmp);$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size);$bmp.Save($out,[System.Drawing.Imaging.ImageFormat]::Png);$g.Dispose();$bmp.Dispose();Write-Host "PID=$($p.Id) ACTIVE=$title SCREENSHOT=$out"
