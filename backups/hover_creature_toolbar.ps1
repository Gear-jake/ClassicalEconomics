Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class WbHoverApi {
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll", CharSet=CharSet.Auto)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);
}
"@
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
[WbHoverApi]::SetCursorPos(1040, 1127) | Out-Null
Start-Sleep -Milliseconds 700
$active=[WbHoverApi]::GetForegroundWindow();$title=New-Object System.Text.StringBuilder 256
[WbHoverApi]::GetWindowText($active,$title,256)|Out-Null
if(-not $title.ToString().Contains('WorldBox')){Write-Host "NOT_GAME_FOREGROUND: $title";exit 3}
$root=Split-Path -Parent $PSScriptRoot;$out=Join-Path $root 'backups/worldbox_creature_tooltip_20261123.png'
$screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds;$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height
$g=[System.Drawing.Graphics]::FromImage($bmp);$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size)
$bmp.Save($out,[System.Drawing.Imaging.ImageFormat]::Png);$g.Dispose();$bmp.Dispose()
Write-Host "HOVER=1040,1127 TITLE=$title SCREENSHOT=$out"
