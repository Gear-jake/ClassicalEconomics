Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class WbSpawn {
 [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr v);
 [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h,int n);
 [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h,out uint p);
 [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
 [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a,uint b,bool c);
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,int dx,int dy,uint d,int e);
}
"@
[WbSpawn]::SetThreadDpiAwarenessContext([IntPtr](-4))|Out-Null
Add-Type -AssemblyName System.Windows.Forms
$p=Get-Process -Name worldbox -ErrorAction Stop|Where-Object{$_.MainWindowHandle -ne 0}|Select-Object -First 1
$h=[IntPtr]$p.MainWindowHandle;[WbSpawn]::ShowWindow($h,9)|Out-Null
$fg=[WbSpawn]::GetForegroundWindow();$d=0;$ft=[WbSpawn]::GetWindowThreadProcessId($fg,[ref]$d);$id=0;$gt=[WbSpawn]::GetWindowThreadProcessId($h,[ref]$id);$ct=[WbSpawn]::GetCurrentThreadId()
[WbSpawn]::AttachThreadInput($ct,$ft,$true)|Out-Null;[WbSpawn]::AttachThreadInput($ct,$gt,$true)|Out-Null
[WbSpawn]::BringWindowToTop($h)|Out-Null;[WbSpawn]::SetForegroundWindow($h)|Out-Null
[WbSpawn]::AttachThreadInput($ct,$gt,$false)|Out-Null;[WbSpawn]::AttachThreadInput($ct,$ft,$false)|Out-Null
function Click($x,$y){ [WbSpawn]::SetCursorPos($x,$y)|Out-Null; [WbSpawn]::mouse_event(0x0002,0,0,0,0); [WbSpawn]::mouse_event(0x0004,0,0,0,0); Start-Sleep -Milliseconds 260 }
# 1) 选"人类"能力
Click 660 1205
Start-Sleep -Milliseconds 400
# 2) 在地图陆地连点三处
Click 1120 700
Click 1180 760
Click 1060 820
Start-Sleep -Milliseconds 400
Write-Host 'spawned'
