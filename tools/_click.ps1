Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public class M {
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, uint dx, uint dy, uint d, IntPtr e);
}
"@
[M]::SetCursorPos(47, -1120) | Out-Null
Start-Sleep -Milliseconds 120
[M]::mouse_event(0x0002,0,0,0,[IntPtr]::Zero)
Start-Sleep -Milliseconds 60
[M]::mouse_event(0x0004,0,0,0,[IntPtr]::Zero)
Start-Sleep -Milliseconds 400
Add-Type -AssemblyName System.Drawing
$bmp = New-Object System.Drawing.Bitmap 2560, 1600
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen(-3, -1600, 0, 0, (New-Object System.Drawing.Size 2560, 1600))
$out = Join-Path $env:TEMP "game2.png"
$bmp.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $bmp.Dispose()
Write-Output ("OK " + $out)