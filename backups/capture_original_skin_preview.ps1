Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class WbSkinCapture {
 [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr value);
 [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd,int nCmdShow);
 [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr hWnd);
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd,out uint processId);
 [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
 [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a,uint b,bool attach);
 [DllImport("user32.dll",CharSet=CharSet.Auto)] public static extern int GetWindowText(IntPtr hWnd,StringBuilder text,int maxCount);
}
"@
[WbSkinCapture]::SetThreadDpiAwarenessContext([IntPtr](-4))|Out-Null
Add-Type -AssemblyName System.Windows.Forms;Add-Type -AssemblyName System.Drawing
$p=Get-Process -Name worldbox -ErrorAction Stop|Where-Object{$_.MainWindowHandle -ne 0}|Select-Object -First 1;if($null -eq $p){Write-Host 'NO_GAME_WINDOW';exit 2}
$h=[IntPtr]$p.MainWindowHandle;[WbSkinCapture]::ShowWindow($h,9)|Out-Null;$fg=[WbSkinCapture]::GetForegroundWindow();$d=0;$ft=[WbSkinCapture]::GetWindowThreadProcessId($fg,[ref]$d);$id=0;$gt=[WbSkinCapture]::GetWindowThreadProcessId($h,[ref]$id);$ct=[WbSkinCapture]::GetCurrentThreadId();[WbSkinCapture]::AttachThreadInput($ct,$ft,$true)|Out-Null;[WbSkinCapture]::AttachThreadInput($ct,$gt,$true)|Out-Null;[WbSkinCapture]::BringWindowToTop($h)|Out-Null;[WbSkinCapture]::SetForegroundWindow($h)|Out-Null;[WbSkinCapture]::AttachThreadInput($ct,$gt,$false)|Out-Null;[WbSkinCapture]::AttachThreadInput($ct,$ft,$false)|Out-Null;Start-Sleep -Milliseconds 500
$root=Split-Path -Parent $PSScriptRoot;$out=Join-Path $root 'backups/worldbox_original_skin_preview_20261123.png';$screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds;$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height;$g=[System.Drawing.Graphics]::FromImage($bmp);$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size);$bmp.Save($out,[System.Drawing.Imaging.ImageFormat]::Png);$g.Dispose();$bmp.Dispose();Write-Host "PID=$($p.Id) SCREENSHOT=$out"
