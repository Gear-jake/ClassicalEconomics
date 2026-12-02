Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class WbScan {
 [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr v);
 [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h,int n);
 [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h,out uint p);
 [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
 [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a,uint b,bool c);
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
}
"@
[WbScan]::SetThreadDpiAwarenessContext([IntPtr](-4))|Out-Null
Add-Type -AssemblyName System.Windows.Forms;Add-Type -AssemblyName System.Drawing
$p=Get-Process -Name worldbox -ErrorAction Stop|Where-Object{$_.MainWindowHandle -ne 0}|Select-Object -First 1
$h=[IntPtr]$p.MainWindowHandle;[WbScan]::ShowWindow($h,9)|Out-Null
$fg=[WbScan]::GetForegroundWindow();$d=0;$ft=[WbScan]::GetWindowThreadProcessId($fg,[ref]$d);$id=0;$gt=[WbScan]::GetWindowThreadProcessId($h,[ref]$id);$ct=[WbScan]::GetCurrentThreadId()
[WbScan]::AttachThreadInput($ct,$ft,$true)|Out-Null;[WbScan]::AttachThreadInput($ct,$gt,$true)|Out-Null
[WbScan]::BringWindowToTop($h)|Out-Null;[WbScan]::SetForegroundWindow($h)|Out-Null
[WbScan]::AttachThreadInput($ct,$gt,$false)|Out-Null;[WbScan]::AttachThreadInput($ct,$ft,$false)|Out-Null
$root=Split-Path -Parent $PSScriptRoot
$xs=@(478,546,617,690,762,835)
$i=0
foreach($x in $xs){
  [WbScan]::SetCursorPos($x,1130)|Out-Null
  Start-Sleep -Milliseconds 350
  [WbScan]::SetCursorPos($x,738)|Out-Null
  Start-Sleep -Milliseconds 750
  $bmp=New-Object System.Drawing.Bitmap 520,210
  $g=[System.Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen((New-Object System.Drawing.Point ([Math]::Max(0,$x-160)),680),(New-Object System.Drawing.Point 0,0),(New-Object System.Drawing.Size 520,210))
  $g.Dispose()
  $bmp.Save((Join-Path $root ("backups/scan_icon_$i.png")),[System.Drawing.Imaging.ImageFormat]::Png)
  $bmp.Dispose()
  $i++
}
Write-Host "SCANNED $i"
