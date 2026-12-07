Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public class CP {
  [DllImport("user32.dll", SetLastError=true)] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  public struct POINT { public int X, Y; }
}
'@
[void][CP]::SetProcessDPIAware()
$before = New-Object CP+POINT; [void][CP]::GetCursorPos([ref]$before)
$ok = [CP]::SetCursorPos(1200, 600)
$err = [System.Runtime.InteropServices.Marshal]::GetLastWin32Error()
Start-Sleep -Milliseconds 300
$after = New-Object CP+POINT; [void][CP]::GetCursorPos([ref]$after)
Write-Output ('SetCursorPos ok=' + $ok + ' lastErr=' + $err)
Write-Output ('cursor before=' + $before.X + ',' + $before.Y + ' after=' + $after.X + ',' + $after.Y)
Write-Output ('self integrity-ish: whoami /groups low? ' + ((whoami /groups | Select-String 'Mandatory Label') -join ' '))
