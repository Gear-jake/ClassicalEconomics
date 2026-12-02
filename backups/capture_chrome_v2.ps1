Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class WbWin {
 [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr v);
 [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h,int n);
 [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h,out uint p);
 [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
 [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a,uint b,bool c);
 [DllImport("user32.dll",CharSet=CharSet.Auto)] public static extern int GetWindowText(IntPtr h,StringBuilder t,int m);
}
"@
[WbWin]::SetThreadDpiAwarenessContext([IntPtr](-4))|Out-Null
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
# 1) 先按 Esc 关掉开始菜单（此时前台是开始菜单，不会传到游戏）
[System.Windows.Forms.SendKeys]::SendWait('{ESC}');Start-Sleep -Milliseconds 400
[System.Windows.Forms.SendKeys]::SendWait('{ESC}');Start-Sleep -Milliseconds 400
# 2) 把游戏切回前台（用 AttachThreadInput 提高成功率），不改动游戏内容
$p=Get-Process -Name worldbox -ErrorAction Stop | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
if($null -eq $p){Write-Host 'NO_GAME';exit 2}
$h=[IntPtr]$p.MainWindowHandle
[WbWin]::ShowWindow($h,9)|Out-Null
$fg=[WbWin]::GetForegroundWindow();$d=0;$ft=[WbWin]::GetWindowThreadProcessId($fg,[ref]$d);$id=0;$gt=[WbWin]::GetWindowThreadProcessId($h,[ref]$id);$ct=[WbWin]::GetCurrentThreadId()
[WbWin]::AttachThreadInput($ct,$ft,$true)|Out-Null;[WbWin]::AttachThreadInput($ct,$gt,$true)|Out-Null
[WbWin]::BringWindowToTop($h)|Out-Null;[WbWin]::SetForegroundWindow($h)|Out-Null
[WbWin]::AttachThreadInput($ct,$gt,$false)|Out-Null;[WbWin]::AttachThreadInput($ct,$ft,$false)|Out-Null
Start-Sleep -Milliseconds 700
$root=Split-Path -Parent $PSScriptRoot
$out=Join-Path $root 'backups/worldbox_chrome_v2_20261124.png'
$screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height
$g=[System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size)
$bmp.Save($out,[System.Drawing.Imaging.ImageFormat]::Png);$g.Dispose();$bmp.Dispose()
Write-Host "PID=$($p.Id) SHOT=$out"
