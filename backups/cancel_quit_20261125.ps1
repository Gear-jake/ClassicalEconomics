Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class WbNo {
 [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr v);
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,int dx,int dy,uint d2,int e);
}
"@
[WbNo]::SetThreadDpiAwarenessContext([IntPtr](-4))|Out-Null
Add-Type -AssemblyName System.Drawing
Start-Sleep -Milliseconds 200
[WbNo]::SetCursorPos(1380,1130)|Out-Null
[WbNo]::mouse_event(0x0002,0,0,0,0);[WbNo]::mouse_event(0x0004,0,0,0,0)
Start-Sleep -Milliseconds 800
[WbNo]::SetCursorPos(2216,238)|Out-Null
[WbNo]::mouse_event(0x0002,0,0,0,0);[WbNo]::mouse_event(0x0004,0,0,0,0)
Start-Sleep -Milliseconds 900
$root=Split-Path -Parent $PSScriptRoot
$out=Join-Path $root 'backups/worldbox_after_cancel_20261125.png'
$screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height
$g=[System.Drawing.Graphics]::FromImage($bmp);$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size)
$bmp.Save($out,[System.Drawing.Imaging.ImageFormat]::Png);$g.Dispose();$bmp.Dispose()
Write-Host "SHOT=$out"
