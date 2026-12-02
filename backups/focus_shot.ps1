Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class Foc {
 [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr v);
 [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h,int n);
 [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h,out uint p);
 [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
 [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a,uint b,bool c);
 [DllImport("user32.dll",CharSet=CharSet.Auto)] public static extern int GetWindowText(IntPtr h,System.Text.StringBuilder t,int m);
}
"@
[Foc]::SetThreadDpiAwarenessContext([IntPtr](-4))|Out-Null
Add-Type -AssemblyName System.Windows.Forms;Add-Type -AssemblyName System.Drawing
$p=Get-Process -Name worldbox -ErrorAction Stop|Where-Object{$_.MainWindowHandle -ne 0}|Select-Object -First 1
$h=[IntPtr]$p.MainWindowHandle
[Foc]::ShowWindow($h,9)|Out-Null
$fg=[Foc]::GetForegroundWindow();$d=0;$ft=[Foc]::GetWindowThreadProcessId($fg,[ref]$d);$id=0;$gt=[Foc]::GetWindowThreadProcessId($h,[ref]$id);$ct=[Foc]::GetCurrentThreadId()
[Foc]::AttachThreadInput($ct,$ft,$true)|Out-Null;[Foc]::AttachThreadInput($ct,$gt,$true)|Out-Null
[Foc]::BringWindowToTop($h)|Out-Null;[Foc]::SetForegroundWindow($h)|Out-Null
[Foc]::AttachThreadInput($ct,$gt,$false)|Out-Null;[Foc]::AttachThreadInput($ct,$ft,$false)|Out-Null
Start-Sleep -Milliseconds 1200
$active=[Foc]::GetForegroundWindow();$title=New-Object System.Text.StringBuilder 256;[Foc]::GetWindowText($active,$title,256)|Out-Null
Write-Host ("FOREGROUND=" + $title)
$root=Split-Path -Parent $PSScriptRoot
$screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height
$g=[System.Drawing.Graphics]::FromImage($bmp);$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size)
$bmp.Save((Join-Path $root 'backups/shot_focus_20261126.png'),[System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose();$bmp.Dispose()
