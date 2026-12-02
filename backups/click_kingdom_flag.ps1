Add-Type -TypeDefinition @"
using System.Runtime.InteropServices;
public static class WorldBoxInput {
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint flags, int dx, int dy, uint data, int extra);
}
"@
[WorldBoxInput]::SetCursorPos(1270, 310) | Out-Null
[WorldBoxInput]::mouse_event(0x0002, 0, 0, 0, 0)
[WorldBoxInput]::mouse_event(0x0004, 0, 0, 0, 0)
Write-Host 'Clicked visible kingdom flag once; no save action sent.'
