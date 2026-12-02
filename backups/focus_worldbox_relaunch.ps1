Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class WbFocusApi {
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd,int nCmdShow);
  [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd,out uint processId);
  [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint idAttach,uint idAttachTo,bool attach);
  [DllImport("user32.dll",CharSet=CharSet.Auto)] public static extern int GetWindowText(IntPtr hWnd,StringBuilder text,int maxCount);
}
"@
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$p=Get-Process -Name worldbox -ErrorAction Stop | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
if($null -eq $p){Write-Host 'NO_GAME_WINDOW';exit 2}
$hwnd=[IntPtr]$p.MainWindowHandle
[WbFocusApi]::ShowWindow($hwnd,9)|Out-Null
$fg=[WbFocusApi]::GetForegroundWindow();$x=0;$fgTid=[WbFocusApi]::GetWindowThreadProcessId($fg,[ref]$x);$pid2=0;$gameTid=[WbFocusApi]::GetWindowThreadProcessId($hwnd,[ref]$pid2);$cur=[WbFocusApi]::GetCurrentThreadId()
[WbFocusApi]::AttachThreadInput($cur,$fgTid,$true)|Out-Null;[WbFocusApi]::AttachThreadInput($cur,$gameTid,$true)|Out-Null
[WbFocusApi]::BringWindowToTop($hwnd)|Out-Null;[WbFocusApi]::SetForegroundWindow($hwnd)|Out-Null
[WbFocusApi]::AttachThreadInput($cur,$gameTid,$false)|Out-Null;[WbFocusApi]::AttachThreadInput($cur,$fgTid,$false)|Out-Null
Start-Sleep -Milliseconds 500
$active=[WbFocusApi]::GetForegroundWindow();$title=New-Object System.Text.StringBuilder 256;[WbFocusApi]::GetWindowText($active,$title,256)|Out-Null
if(-not $title.ToString().Contains('WorldBox')){Write-Host "NOT_FOREGROUND: $title";exit 3}
$root=Split-Path -Parent $PSScriptRoot;$out=Join-Path $root 'backups/worldbox_relaunch_foreground_20261123.png';$screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height;$g=[System.Drawing.Graphics]::FromImage($bmp);$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size);$bmp.Save($out,[System.Drawing.Imaging.ImageFormat]::Png);$g.Dispose();$bmp.Dispose()
Write-Host "PID=$($p.Id) TITLE=$title SCREENSHOT=$out"
