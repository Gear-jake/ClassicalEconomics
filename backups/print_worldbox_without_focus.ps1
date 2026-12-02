Add-Type -TypeDefinition @"
using System;
using System.Drawing;
using System.Runtime.InteropServices;
public static class WbPrintWindowApi {
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left,Top,Right,Bottom; }
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd,out RECT rect);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hwnd,IntPtr hdc,uint flags);
}
"@
Add-Type -AssemblyName System.Drawing
$p=Get-Process -Name worldbox -ErrorAction Stop | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
if($null -eq $p){Write-Host 'NO_GAME_WINDOW';exit 2}
$r=New-Object WbPrintWindowApi+RECT
[WbPrintWindowApi]::GetWindowRect($p.MainWindowHandle,[ref]$r)|Out-Null
$w=$r.Right-$r.Left;$h=$r.Bottom-$r.Top
$bmp=New-Object System.Drawing.Bitmap $w,$h
$g=[System.Drawing.Graphics]::FromImage($bmp);$hdc=$g.GetHdc()
$ok=[WbPrintWindowApi]::PrintWindow($p.MainWindowHandle,$hdc,2)
$g.ReleaseHdc($hdc);$g.Dispose()
$root=Split-Path -Parent $PSScriptRoot;$out=Join-Path $root 'backups/worldbox_printwindow_after_deploy.png'
$bmp.Save($out,[System.Drawing.Imaging.ImageFormat]::Png);$bmp.Dispose()
Write-Host "PID=$($p.Id) PRINT=$ok TITLE=$($p.MainWindowTitle) SIZE=$($w)x$($h) FILE=$out"
