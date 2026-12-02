Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class WbFocusHoverApi {
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd,int nCmdShow);
  [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd,out uint processId);
  [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint idAttach,uint idAttachTo,bool attach);
  [DllImport("user32.dll",CharSet=CharSet.Auto)] public static extern int GetWindowText(IntPtr hWnd,StringBuilder text,int maxCount);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
}
"@
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$p=Get-Process -Name worldbox -ErrorAction Stop | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
if($null -eq $p){Write-Host 'NO_GAME_WINDOW';exit 2}
$h=[IntPtr]$p.MainWindowHandle;[WbFocusHoverApi]::ShowWindow($h,9)|Out-Null
$fg=[WbFocusHoverApi]::GetForegroundWindow();$dummy=0;$ft=[WbFocusHoverApi]::GetWindowThreadProcessId($fg,[ref]$dummy);$gp=0;$gt=[WbFocusHoverApi]::GetWindowThreadProcessId($h,[ref]$gp);$ct=[WbFocusHoverApi]::GetCurrentThreadId()
[WbFocusHoverApi]::AttachThreadInput($ct,$ft,$true)|Out-Null;[WbFocusHoverApi]::AttachThreadInput($ct,$gt,$true)|Out-Null
[WbFocusHoverApi]::BringWindowToTop($h)|Out-Null;[WbFocusHoverApi]::SetForegroundWindow($h)|Out-Null
[WbFocusHoverApi]::AttachThreadInput($ct,$gt,$false)|Out-Null;[WbFocusHoverApi]::AttachThreadInput($ct,$ft,$false)|Out-Null
[WbFocusHoverApi]::SetCursorPos(1046,1128)|Out-Null
Start-Sleep -Milliseconds 800
$active=[WbFocusHoverApi]::GetForegroundWindow();$title=New-Object System.Text.StringBuilder 256;[WbFocusHoverApi]::GetWindowText($active,$title,256)|Out-Null
if(-not $title.ToString().Contains('WorldBox')){Write-Host "NOT_GAME_FOREGROUND: $title";exit 3}
$root=Split-Path -Parent $PSScriptRoot;$out=Join-Path $root 'backups/worldbox_toolbar_hover_1046_20261123.png';$screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height;$g=[System.Drawing.Graphics]::FromImage($bmp);$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size);$bmp.Save($out,[System.Drawing.Imaging.ImageFormat]::Png);$g.Dispose();$bmp.Dispose()
Write-Host "PID=$($p.Id) HOVER=1046,1128 TITLE=$title SCREENSHOT=$out"
