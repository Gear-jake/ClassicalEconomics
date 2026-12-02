Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class WbSel2 {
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
[WbSel2]::SetThreadDpiAwarenessContext([IntPtr](-4))|Out-Null
Add-Type -AssemblyName System.Windows.Forms;Add-Type -AssemblyName System.Drawing
$p=Get-Process -Name worldbox -ErrorAction Stop|Where-Object{$_.MainWindowHandle -ne 0}|Select-Object -First 1
$h=[IntPtr]$p.MainWindowHandle;[WbSel2]::ShowWindow($h,9)|Out-Null
$fg=[WbSel2]::GetForegroundWindow();$d=0;$ft=[WbSel2]::GetWindowThreadProcessId($fg,[ref]$d);$id=0;$gt=[WbSel2]::GetWindowThreadProcessId($h,[ref]$id);$ct=[WbSel2]::GetCurrentThreadId()
[WbSel2]::AttachThreadInput($ct,$ft,$true)|Out-Null;[WbSel2]::AttachThreadInput($ct,$gt,$true)|Out-Null
[WbSel2]::BringWindowToTop($h)|Out-Null;[WbSel2]::SetForegroundWindow($h)|Out-Null
[WbSel2]::AttachThreadInput($ct,$gt,$false)|Out-Null;[WbSel2]::AttachThreadInput($ct,$ft,$false)|Out-Null
Start-Sleep -Milliseconds 400
[WbSel2]::SetCursorPos(2470,400)|Out-Null
[WbSel2]::mouse_event(0x0002,0,0,0,0);[WbSel2]::mouse_event(0x0004,0,0,0,0)
Start-Sleep -Milliseconds 1200
$root=Split-Path -Parent $PSScriptRoot
$out=Join-Path $root 'backups/worldbox_select_nation_list_20261125.png'
$screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height
$g=[System.Drawing.Graphics]::FromImage($bmp);$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size)
$bmp.Save($out,[System.Drawing.Imaging.ImageFormat]::Png);$g.Dispose();$bmp.Dispose()
Write-Host "SHOT=$out"
