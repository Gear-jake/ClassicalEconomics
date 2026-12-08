param([int]$X=0, [int]$Y=0, [switch]$NoClick)
$ErrorActionPreference='Stop'
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices; using System.Threading;
public class MR {
  [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern uint SendInput(uint n, INPUT[] i, int sz);
  [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
  [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
  [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
  [StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
  [StructLayout(LayoutKind.Explicit)] public struct INPUTUNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
  [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; public INPUTUNION u; }
  public static void Flag(uint f, uint d) { INPUT[] a = new INPUT[1]; a[0].type = 0; a[0].u.mi.dwFlags = f; a[0].u.mi.mouseData = d; SendInput(1, a, Marshal.SizeOf(typeof(INPUT))); }
}
'@
[void][MR]::SetProcessDpiAwarenessContext([IntPtr](-4))
$p = Get-Process worldbox | Select-Object -First 1
$h = $p.MainWindowHandle
[void][MR]::SetForegroundWindow($h)
Start-Sleep -Milliseconds 300
$pt = New-Object MR+POINT; [void][MR]::ClientToScreen($h, [ref]$pt)
$c = New-Object MR+RECT; [void][MR]::GetClientRect($h, [ref]$c)
Write-Output ('origin=' + $pt.X + ',' + $pt.Y + ' client=' + $c.Right + 'x' + $c.Bottom)
# 清掉可能卡住的按键
[MR]::Flag(0x0004, 0); Start-Sleep -Milliseconds 60
[MR]::Flag(0x0010, 0); Start-Sleep -Milliseconds 60
[MR]::Flag(0x0004, 0); Start-Sleep -Milliseconds 120
if (-not $NoClick) {
  [void][MR]::SetCursorPos($pt.X + $X, $pt.Y + $Y)
  Start-Sleep -Milliseconds 200
  [MR]::Flag(0x0002, 0); Start-Sleep -Milliseconds 120
  [MR]::Flag(0x0004, 0); Start-Sleep -Milliseconds 150
  Write-Output ('clicked ' + $X + ',' + $Y)
}
Write-Output 'RESET-DONE'
