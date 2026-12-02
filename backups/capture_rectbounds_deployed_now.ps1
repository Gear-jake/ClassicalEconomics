Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class WbCaptureNow {
 [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr value);
 [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd,int nCmdShow);
 [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr hWnd);
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd,out uint processId);
 [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
 [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a,uint b,bool attach);
 [DllImport("user32.dll",CharSet=CharSet.Auto)] public static extern int GetWindowText(IntPtr hWnd,StringBuilder text,int maxCount);
}
"@
[WbCaptureNow]::SetThreadDpiAwarenessContext([IntPtr](-4))|Out-Null
Add-Type -AssemblyName System.Windows.Forms;Add-Type -AssemblyName System.Drawing
$p=Get-Process -Name worldbox -ErrorAction Stop|Where-Object{$_.MainWindowHandle -ne 0}|Select-Object -First 1;if($null -eq $p){Write-Host 'NO_GAME_WINDOW';exit 2}
$h=[IntPtr]$p.MainWindowHandle;[WbCaptureNow]::ShowWindow($h,9)|Out-Null;$fg=[WbCaptureNow]::GetForegroundWindow();$d=0;$ft=[WbCaptureNow]::GetWindowThreadProcessId($fg,[ref]$d);$id=0;$gt=[WbCaptureNow]::GetWindowThreadProcessId($h,[ref]$id);$ct=[WbCaptureNow]::GetCurrentThreadId();[WbCaptureNow]::AttachThreadInput($ct,$ft,$true)|Out-Null;[WbCaptureNow]::AttachThreadInput($ct,$gt,$true)|Out-Null;[WbCaptureNow]::BringWindowToTop($h)|Out-Null;[WbCaptureNow]::SetForegroundWindow($h)|Out-Null;[WbCaptureNow]::AttachThreadInput($ct,$gt,$false)|Out-Null;[WbCaptureNow]::AttachThreadInput($ct,$ft,$false)|Out-Null
Start-Sleep -Milliseconds 900;$active=[WbCaptureNow]::GetForegroundWindow();$title=New-Object System.Text.StringBuilder 256;[WbCaptureNow]::GetWindowText($active,$title,256)|Out-Null
if(-not $title.ToString().Contains('WorldBox')){Write-Host "NOT_GAME_FOREGROUND: $title";exit 3}
$root=Split-Path -Parent $PSScriptRoot;$out=Join-Path $root 'backups/worldbox_rectbounds_deployed_now_20261123.png';$screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds;$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height;$g=[System.Drawing.Graphics]::FromImage($bmp);$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size);$bmp.Save($out,[System.Drawing.Imaging.ImageFormat]::Png);$g.Dispose();$bmp.Dispose();Write-Host "PID=$($p.Id) TITLE=$title SCREENSHOT=$out"
