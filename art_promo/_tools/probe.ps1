$ErrorActionPreference = 'Continue'
Add-Type @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public class W {
  [DllImport(\"user32.dll\")] public static extern IntPtr GetForegroundWindow();
  [DllImport(\"user32.dll\")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport(\"user32.dll\", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport(\"user32.dll\")] public static extern bool SetCursorPos(int x, int y);
  [DllImport(\"user32.dll\")] public static extern bool SetProcessDPIAware();
  [DllImport(\"user32.dll\")] public static extern int GetSystemMetrics(int i);
  [DllImport(\"user32.dll\")] public static extern IntPtr FindWindow(string cls, string title);
  [DllImport(\"user32.dll\")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  public struct RECT { public int Left, Top, Right, Bottom; }
}
'@
[void][W]::SetProcessDPIAware()
Write-Output '=== OS ==='
(Get-CimInstance Win32_OperatingSystem).Caption
Write-Output '=== Screens ==='
Write-Output ('SM_CXSCREEN=' + [W]::GetSystemMetrics(0) + ' SM_CYSCREEN=' + [W]::GetSystemMetrics(1))
Add-Type -AssemblyName System.Windows.Forms
[System.Windows.Forms.Screen]::AllScreens | ForEach-Object { 'Device=' + $_.DeviceName + ' Primary=' + $_.Primary + ' Bounds=' + $_.Bounds }
Write-Output '=== Windowed processes ==='
Get-Process | Where-Object { $_.MainWindowTitle -ne '' } | ForEach-Object { [string]$_.Id + ' | ' + $_.ProcessName + ' | ' + $_.MainWindowTitle }
Write-Output '=== WorldBox ==='
$g = Get-Process -Name worldbox -ErrorAction SilentlyContinue
if ($g) { foreach ($p in $g) { 'PID=' + $p.Id + ' Title=' + $p.MainWindowTitle + ' HWND=' + $p.MainWindowHandle } } else { 'worldbox not running' }
Write-Output '=== OBS/ffmpeg/python ==='
$obs = Get-Process -Name obs64,obs -ErrorAction SilentlyContinue
if ($obs) { $obs | ForEach-Object { 'obs pid=' + $_.Id } } else { 'obs not running' }
Write-Output ('obs-exe=' + (Test-Path 'C:\Program Files\obs-studio\bin\64bit\obs64.exe'))
$ff = Get-Command ffmpeg -ErrorAction SilentlyContinue
if ($ff) { Write-Output ('ffmpeg=' + $ff.Source) } else { Write-Output 'ffmpeg NOT in PATH' }
$py = Get-Command python -ErrorAction SilentlyContinue
if ($py) { Write-Output ('python=' + $py.Source) } else { Write-Output 'python NOT in PATH' }
