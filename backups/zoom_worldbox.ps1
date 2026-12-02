Add-Type -TypeDefinition @"
using System.Runtime.InteropServices;
public static class WorldBoxInput {
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint flags, int dx, int dy, uint data, int extra);
}
"@
[WorldBoxInput]::SetCursorPos(1280, 720) | Out-Null
for ($i = 0; $i -lt 4; $i++) { [WorldBoxInput]::mouse_event(0x0800, 0, 0, 120, 0); Start-Sleep -Milliseconds 150 }
Write-Host 'Zoomed map view only; no world save action sent.'
