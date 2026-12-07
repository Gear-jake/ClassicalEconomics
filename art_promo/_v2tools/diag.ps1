$ErrorActionPreference='Stop'
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
public class FG {
  [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern void SwitchToThisWindow(IntPtr h, bool alt);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, IntPtr pid);
  [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a, uint b, bool attach);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowTextW(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern uint SendInput(uint n, INPUT[] i, int sz);
  [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
  [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
  [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
  [StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
  [StructLayout(LayoutKind.Explicit)] public struct INPUTUNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
  [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; public INPUTUNION u; }
  public static string Title(IntPtr h) { StringBuilder sb = new StringBuilder(512); GetWindowTextW(h, sb, 512); return sb.ToString(); }
  public static void Down() { INPUT[] a = new INPUT[1]; a[0].type = 0; a[0].u.mi.dwFlags = 2; SendInput(1, a, Marshal.SizeOf(typeof(INPUT))); }
  public static void Up() { INPUT[] a = new INPUT[1]; a[0].type = 0; a[0].u.mi.dwFlags = 4; SendInput(1, a, Marshal.SizeOf(typeof(INPUT))); }
  public static void Key(ushort vk, bool up) { INPUT[] a = new INPUT[1]; a[0].type = 1; a[0].u.ki.wVk = vk; a[0].u.ki.dwFlags = up ? (uint)2 : 0u; SendInput(1, a, Marshal.SizeOf(typeof(INPUT))); }
}
'@
[void][FG]::SetProcessDpiAwarenessContext([IntPtr](-4))
$p = Get-Process worldbox | Select-Object -First 1
$h = $p.MainWindowHandle
Write-Output ('game_hwnd=' + $h + ' title=' + [FG]::Title($h))
Write-Output ('fg_before=' + [FG]::GetForegroundWindow() + ' [' + [FG]::Title([FG]::GetForegroundWindow()) + ']')
[void][FG]::SwitchToThisWindow($h, $true)
Start-Sleep -Milliseconds 500
Write-Output ('fg_after_switch=' + [FG]::GetForegroundWindow() + ' [' + [FG]::Title([FG]::GetForegroundWindow()) + ']')
# keyboard test: ESC
[FG]::Key(27, $false); Start-Sleep -Milliseconds 80; [FG]::Key(27, $true)
Start-Sleep -Milliseconds 700
Write-Output ('fg_after_esc=' + [FG]::GetForegroundWindow() + ' [' + [FG]::Title([FG]::GetForegroundWindow()) + ']')
Start-Sleep -Milliseconds 200
Write-Output 'DONE'
