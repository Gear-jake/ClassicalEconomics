Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class Shot2 {
 [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr v);
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,int dx,int dy,uint d2,int e);
}
"@
[Shot2]::SetThreadDpiAwarenessContext([IntPtr](-4))|Out-Null
Add-Type -AssemblyName System.Drawing
[Shot2]::SetCursorPos(1640,290)|Out-Null
[Shot2]::mouse_event(0x0002,0,0,0,0);[Shot2]::mouse_event(0x0004,0,0,0,0)
Start-Sleep -Milliseconds 1800
$root=Split-Path -Parent $PSScriptRoot
$screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height
$g=[System.Drawing.Graphics]::FromImage($bmp);$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size)
$bmp.Save((Join-Path $root 'backups/shot_panel_20261126.png'),[System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose();$bmp.Dispose()
Write-Host 'ok'
