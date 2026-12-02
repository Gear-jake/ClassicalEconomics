
Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public class F {
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
}
"@
$h=[F]::GetForegroundWindow(); $sb=New-Object System.Text.StringBuilder 256; [F]::GetWindowText($h,$sb,256) | Out-Null
Write-Output $sb.ToString()
