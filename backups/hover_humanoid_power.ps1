Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class WbHoverHumanoid {
 [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr value);
 [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd,int nCmdShow);
 [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr hWnd);
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd,out uint processId);
 [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
 [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a,uint b,bool attach);
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
}
"@
[WbHoverHumanoid]::SetThreadDpiAwarenessContext([IntPtr](-4))|Out-Null
Add-Type -AssemblyName System.Windows.Forms;Add-Type -AssemblyName System.Drawing
$p=Get-Process -Name worldbox -ErrorAction Stop|Where-Object{$_.MainWindowHandle -ne 0}|Select-Object -First 1;$h=[IntPtr]$p.MainWindowHandle;[WbHoverHumanoid]::ShowWindow($h,9)|Out-Null;$fg=[WbHoverHumanoid]::GetForegroundWindow();$d=0;$ft=[WbHoverHumanoid]::GetWindowThreadProcessId($fg,[ref]$d);$id=0;$gt=[WbHoverHumanoid]::GetWindowThreadProcessId($h,[ref]$id);$ct=[WbHoverHumanoid]::GetCurrentThreadId();[WbHoverHumanoid]::AttachThreadInput($ct,$ft,$true)|Out-Null;[WbHoverHumanoid]::AttachThreadInput($ct,$gt,$true)|Out-Null;[WbHoverHumanoid]::BringWindowToTop($h)|Out-Null;[WbHoverHumanoid]::SetForegroundWindow($h)|Out-Null;[WbHoverHumanoid]::AttachThreadInput($ct,$gt,$false)|Out-Null;[WbHoverHumanoid]::AttachThreadInput($ct,$ft,$false)|Out-Null
[WbHoverHumanoid]::SetCursorPos(402,1217)|Out-Null;Start-Sleep -Milliseconds 800
$root=Split-Path -Parent $PSScriptRoot;$out=Join-Path $root 'backups/worldbox_humanoid_hover_20261123.png';$screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds;$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height;$g=[System.Drawing.Graphics]::FromImage($bmp);$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size);$bmp.Save($out,[System.Drawing.Imaging.ImageFormat]::Png);$g.Dispose();$bmp.Dispose();Write-Host "Hover at 402,1217; $out"
