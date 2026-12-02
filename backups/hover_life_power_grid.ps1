Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class WbHoverGrid {
 [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr value);
 [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd,int nCmdShow);
 [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr hWnd);
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd,out uint processId);
 [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
 [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a,uint b,bool attach);
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
}
"@
Add-Type -AssemblyName System.Windows.Forms;Add-Type -AssemblyName System.Drawing
[WbHoverGrid]::SetThreadDpiAwarenessContext([IntPtr](-4))|Out-Null
$p=Get-Process -Name worldbox -ErrorAction Stop|Where-Object{$_.MainWindowHandle -ne 0}|Select-Object -First 1;if($null -eq $p){Write-Host 'NO_WINDOW';exit 2}
$h=[IntPtr]$p.MainWindowHandle;[WbHoverGrid]::ShowWindow($h,9)|Out-Null;$fg=[WbHoverGrid]::GetForegroundWindow();$d=0;$ft=[WbHoverGrid]::GetWindowThreadProcessId($fg,[ref]$d);$id=0;$gt=[WbHoverGrid]::GetWindowThreadProcessId($h,[ref]$id);$ct=[WbHoverGrid]::GetCurrentThreadId();[WbHoverGrid]::AttachThreadInput($ct,$ft,$true)|Out-Null;[WbHoverGrid]::AttachThreadInput($ct,$gt,$true)|Out-Null;[WbHoverGrid]::BringWindowToTop($h)|Out-Null;[WbHoverGrid]::SetForegroundWindow($h)|Out-Null;[WbHoverGrid]::AttachThreadInput($ct,$gt,$false)|Out-Null;[WbHoverGrid]::AttachThreadInput($ct,$ft,$false)|Out-Null
$xs=@(285,405,525,645,765,885,1005,1125,1245,1365,1485,1605,1725,1845,1965,2085,2205,2325,2445);$tw=280;$th=190;$cols=4;$rows=[Math]::Ceiling($xs.Length/$cols);$sheet=New-Object System.Drawing.Bitmap ($cols*$tw),($rows*$th);$sg=[System.Drawing.Graphics]::FromImage($sheet);$font=New-Object System.Drawing.Font('Arial',12,[System.Drawing.FontStyle]::Bold);$brush=[System.Drawing.Brushes]::White
for($i=0;$i -lt $xs.Length;$i++){
 $x=$xs[$i];[WbHoverGrid]::SetCursorPos($x,1218)|Out-Null;Start-Sleep -Milliseconds 480
 $screen=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds;$bmp=New-Object System.Drawing.Bitmap $screen.Width,$screen.Height;$g=[System.Drawing.Graphics]::FromImage($bmp);$g.CopyFromScreen($screen.Location,[System.Drawing.Point]::Empty,$screen.Size)
 $left=[Math]::Max(0,[Math]::Min($screen.Width-$tw,$x-120));$top=[Math]::Max(0,$screen.Height-$th)
 $dstX=($i%$cols)*$tw;$dstY=[Math]::Floor($i/$cols)*$th
 $sg.DrawImage($bmp,$dstX,$dstY,$left,$top,$tw,$th,[System.Drawing.GraphicsUnit]::Pixel);$sg.DrawString("x=$x",$font,$brush,$dstX+4,$dstY+4)
 $g.Dispose();$bmp.Dispose()
}
$root=Split-Path -Parent $PSScriptRoot;$out=Join-Path $root 'backups/worldbox_life_power_tooltips_20261123.png';$sheet.Save($out,[System.Drawing.Imaging.ImageFormat]::Png);$sg.Dispose();$sheet.Dispose();Write-Host "Tooltip contact sheet: $out"
