Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class WbQuit {
 [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr v);
 [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h,int n);
 [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h,out uint p);
 [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
 [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a,uint b,bool c);
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,int dx,int dy,uint d2,int e);
}
"@
[WbQuit]::SetThreadDpiAwarenessContext([IntPtr](-4))|Out-Null
Add-Type -AssemblyName System.Windows.Forms
$p=Get-Process -Name worldbox -ErrorAction Stop|Where-Object{$_.MainWindowHandle -ne 0}|Select-Object -First 1
$h=[IntPtr]$p.MainWindowHandle;[WbQuit]::ShowWindow($h,9)|Out-Null
$fg=[WbQuit]::GetForegroundWindow();$d=0;$ft=[WbQuit]::GetWindowThreadProcessId($fg,[ref]$d);$id=0;$gt=[WbQuit]::GetWindowThreadProcessId($h,[ref]$id);$ct=[WbQuit]::GetCurrentThreadId()
[WbQuit]::AttachThreadInput($ct,$ft,$true)|Out-Null;[WbQuit]::AttachThreadInput($ct,$gt,$true)|Out-Null
[WbQuit]::BringWindowToTop($h)|Out-Null;[WbQuit]::SetForegroundWindow($h)|Out-Null
[WbQuit]::AttachThreadInput($ct,$gt,$false)|Out-Null;[WbQuit]::AttachThreadInput($ct,$ft,$false)|Out-Null
function Click($x,$y){ [WbQuit]::SetCursorPos($x,$y)|Out-Null; [WbQuit]::mouse_event(0x0002,0,0,0,0); [WbQuit]::mouse_event(0x0004,0,0,0,0); Start-Sleep -Milliseconds 500 }
[System.Windows.Forms.SendKeys]::SendWait('{ESC}');Start-Sleep -Milliseconds 900
Click 1280 995
Start-Sleep -Milliseconds 700
Click 1101 1150
Start-Sleep -Milliseconds 1200
Write-Host 'quit-sequence-sent'
