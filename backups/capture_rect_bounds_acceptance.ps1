Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class WbCapAfterDeploy {
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll", CharSet=CharSet.Auto)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);
}
"@
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$p=Get-Process -Name worldbox -ErrorAction Stop | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
if($null -eq $p){Write-Host 'NO_GAME_WINDOW';exit 2}
[WbCapAfterDeploy]::SetForegroundWindow($p.MainWindowHandle) | Out-Null
Start-Sleep -Milliseconds 800
$active=[WbCapAfterDeploy]::GetForegroundWindow();$title=New-Object System.Text.StringBuilder 256
[WbCapAfterDeploy]::GetWindowText($active,$title,256) | Out-Null
if(-not $title.ToString().Contains('WorldBox')){Write-Host "NOT_GAME_FOREGROUND: $title";exit 3}
$root=Split-Path -Parent $PSScriptRoot
$out=Join-Path $root 'backups/worldbox_rect_bounds_acceptance_20261123.png'
$screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height
$g=[System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size)
$bmp.Save($out,[System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose();$bmp.Dispose()
Write-Host "PID=$($p.Id) SCREENSHOT=$out TITLE=$title"
