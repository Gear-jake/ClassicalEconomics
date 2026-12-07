$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public class LM {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, int dx, int dy, uint d, IntPtr e);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
}
'@
[void][LM]::SetProcessDPIAware()
$p = Get-Process worldbox | Select-Object -First 1
[void][LM]::SetForegroundWindow($p.MainWindowHandle)
Start-Sleep -Milliseconds 400
[void][LM]::SetCursorPos(217, 1255)
Start-Sleep -Milliseconds 300
[LM]::mouse_event(0x0001 -bor 0x8000, [int](217*65535/2559), [int](1255*65535/1439), 0, [IntPtr]::Zero)
Start-Sleep -Milliseconds 200
[LM]::mouse_event(0x0002, 0, 0, 0, [IntPtr]::Zero)
Start-Sleep -Milliseconds 180
[LM]::mouse_event(0x0004, 0, 0, 0, [IntPtr]::Zero)
Start-Sleep -Milliseconds 600
$bmp = New-Object System.Drawing.Bitmap(2560,1440)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen(0,0,0,0,(New-Object System.Drawing.Size(2560,1440)))
$bmp.Save('art_promo/_raw/lm1.png', [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $bmp.Dispose()
Write-Output 'legacy click done'
