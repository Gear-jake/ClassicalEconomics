Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class WbToolClickApi {
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd,int nCmdShow);
  [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd,out uint processId);
  [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint idAttach,uint idAttachTo,bool attach);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint flags,int dx,int dy,uint data,int extra);
  [DllImport("user32.dll",CharSet=CharSet.Auto)] public static extern int GetWindowText(IntPtr hWnd,StringBuilder text,int maxCount);
}
"@
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$p=Get-Process -Name worldbox -ErrorAction Stop|Where-Object{$_.MainWindowHandle -ne 0}|Select-Object -First 1
if($null -eq $p){Write-Host 'NO_GAME_WINDOW';exit 2}
$h=[IntPtr]$p.MainWindowHandle;[WbToolClickApi]::ShowWindow($h,9)|Out-Null;$fg=[WbToolClickApi]::GetForegroundWindow();$d=0;$ft=[WbToolClickApi]::GetWindowThreadProcessId($fg,[ref]$d);$pid2=0;$gt=[WbToolClickApi]::GetWindowThreadProcessId($h,[ref]$pid2);$ct=[WbToolClickApi]::GetCurrentThreadId();[WbToolClickApi]::AttachThreadInput($ct,$ft,$true)|Out-Null;[WbToolClickApi]::AttachThreadInput($ct,$gt,$true)|Out-Null;[WbToolClickApi]::BringWindowToTop($h)|Out-Null;[WbToolClickApi]::SetForegroundWindow($h)|Out-Null;[WbToolClickApi]::AttachThreadInput($ct,$gt,$false)|Out-Null;[WbToolClickApi]::AttachThreadInput($ct,$ft,$false)|Out-Null
[WbToolClickApi]::SetCursorPos(1046,1138)|Out-Null
[WbToolClickApi]::mouse_event(0x0002,0,0,0,0);[WbToolClickApi]::mouse_event(0x0004,0,0,0,0)
Start-Sleep -Milliseconds 500
$active=[WbToolClickApi]::GetForegroundWindow();$title=New-Object System.Text.StringBuilder 256;[WbToolClickApi]::GetWindowText($active,$title,256)|Out-Null
if(-not $title.ToString().Contains('WorldBox')){Write-Host "NOT_GAME_FOREGROUND: $title";exit 3}
$root=Split-Path -Parent $PSScriptRoot;$out=Join-Path $root 'backups/worldbox_creature_category_20261123.png';$screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds;$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height;$g=[System.Drawing.Graphics]::FromImage($bmp);$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size);$bmp.Save($out,[System.Drawing.Imaging.ImageFormat]::Png);$g.Dispose();$bmp.Dispose();Write-Host "CLICK=1046,1138 PID=$($p.Id) SCREENSHOT=$out"
