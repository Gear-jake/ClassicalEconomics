Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class WbFocusApi {
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
  [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern bool SetActiveWindow(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern IntPtr SetFocus(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
  [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool attach);
  [DllImport("user32.dll", CharSet=CharSet.Auto)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);
}
"@
$p = Get-Process -Id 26340 -ErrorAction Stop
$hwnd = [IntPtr]$p.MainWindowHandle
if ($hwnd -eq [IntPtr]::Zero) { Write-Host "NO_MAIN_WINDOW pid=$($p.Id) title=$($p.MainWindowTitle)"; exit 2 }
[WbFocusApi]::ShowWindow($hwnd, 9) | Out-Null
$fg=[WbFocusApi]::GetForegroundWindow();$dummy=0
$fgTid=[WbFocusApi]::GetWindowThreadProcessId($fg,[ref]$dummy)
$gamePid=0;$gameTid=[WbFocusApi]::GetWindowThreadProcessId($hwnd,[ref]$gamePid)
$curTid=[WbFocusApi]::GetCurrentThreadId()
[WbFocusApi]::AttachThreadInput($curTid,$fgTid,$true) | Out-Null
[WbFocusApi]::AttachThreadInput($curTid,$gameTid,$true) | Out-Null
[WbFocusApi]::BringWindowToTop($hwnd) | Out-Null
[WbFocusApi]::SetActiveWindow($hwnd) | Out-Null
[WbFocusApi]::SetForegroundWindow($hwnd) | Out-Null
[WbFocusApi]::SetFocus($hwnd) | Out-Null
[WbFocusApi]::AttachThreadInput($curTid,$gameTid,$false) | Out-Null
[WbFocusApi]::AttachThreadInput($curTid,$fgTid,$false) | Out-Null
Start-Sleep -Milliseconds 500
$active=[WbFocusApi]::GetForegroundWindow();$sb=New-Object System.Text.StringBuilder 256
[WbFocusApi]::GetWindowText($active,$sb,256) | Out-Null
Write-Host "GAME_HWND=$hwnd ACTIVE_HWND=$active ACTIVE_TITLE=$sb GAME_TITLE=$($p.MainWindowTitle)"
