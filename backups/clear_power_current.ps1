Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class WbClick { [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y); [DllImport("user32.dll")] public static extern void mouse_event(uint flags,int dx,int dy,uint data,int extra); }
"@
Add-Type -AssemblyName System.Windows.Forms;Add-Type -AssemblyName System.Drawing
[WbClick]::SetCursorPos(68,1076)|Out-Null;[WbClick]::mouse_event(0x0002,0,0,0,0);[WbClick]::mouse_event(0x0004,0,0,0,0);Start-Sleep -Milliseconds 350
$root=Split-Path -Parent $PSScriptRoot;$out=Join-Path $root 'backups/worldbox_clear_power_current_20261123.png';$screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds;$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height;$g=[System.Drawing.Graphics]::FromImage($bmp);$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size);$bmp.Save($out,[System.Drawing.Imaging.ImageFormat]::Png);$g.Dispose();$bmp.Dispose();Write-Host "Cleared active tool; $out"
