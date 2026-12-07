$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public class MK {
  [StructLayout(LayoutKind.Sequential)] public struct MOUSEKEYS {
    public uint cbSize, dwFlags, iMaxSpeed, iTimeToMaxSpeed, iCtrlSpeed, dwReserved1, dwReserved2;
  }
  [DllImport("user32.dll", SetLastError=true)] public static extern bool SystemParametersInfo(uint act, uint p, ref MOUSEKEYS mk, uint win);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern uint SendInput(uint n, INPUT[] inputs, int size);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  public const uint MK_ON = 0x00000001;
  [StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
  [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; public KEYBDINPUT ki; public ulong pad1; public ulong pad2; }
  public static void Key(ushort vk, bool up) {
    INPUT[] a = new INPUT[1];
    a[0].type = 1; a[0].ki.wVk = vk; a[0].ki.dwFlags = up ? 2u : 0u;
    SendInput(1, a, Marshal.SizeOf(typeof(INPUT)));
  }
}
'@
[void][MK]::SetProcessDPIAware()
$m = New-Object MK+MOUSEKEYS
$m.cbSize = [System.Runtime.InteropServices.Marshal]::SizeOf($m)
$m.dwFlags = 0x00000001 -bor 0x00000002 -bor 0x00000004 -bor 0x00000008 -bor 0x00000010 -bor 0x00000020
$ok = [MK]::SystemParametersInfo(0x0037, 0, [ref]$m, 0x0001)
Write-Output ('SPI_SETMOUSEKEYS=' + $ok)
$p = Get-Process worldbox | Select-Object -First 1
[void][MK]::SetForegroundWindow($p.MainWindowHandle)
Start-Sleep -Milliseconds 300
[void][MK]::SetCursorPos(217, 1255)
Start-Sleep -Milliseconds 400
[MK]::Key(0x65, $false); Start-Sleep -Milliseconds 120; [MK]::Key(0x65, $true)
Start-Sleep -Milliseconds 800
$bmp = New-Object System.Drawing.Bitmap(2560,1440)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen(0,0,0,0,(New-Object System.Drawing.Size(2560,1440)))
$bmp.Save('art_promo/_raw/mk1.png', [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $bmp.Dispose()
Write-Output 'done'
