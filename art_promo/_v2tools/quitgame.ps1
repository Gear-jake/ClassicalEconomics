$ErrorActionPreference='Stop'
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public class Wq { [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l); }
'@
$p = Get-Process worldbox -ErrorAction SilentlyContinue | Select-Object -First 1
if ($p) {
  $h = $p.MainWindowHandle
  [void][Wq]::PostMessage($h, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero)
  Write-Output ('WM_CLOSE sent to ' + $h)
  for ($i=0; $i -lt 40; $i++) { Start-Sleep -Milliseconds 500; if (-not (Get-Process worldbox -ErrorAction SilentlyContinue)) { Write-Output ('exited after ' + ($i*0.5) + 's'); break } }
  if (Get-Process worldbox -ErrorAction SilentlyContinue) { Write-Output 'STILL_RUNNING' } else { Write-Output 'EXITED' }
} else { Write-Output 'NOGAME' }