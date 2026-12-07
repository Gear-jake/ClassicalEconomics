$ErrorActionPreference='Stop'
Start-Process -FilePath 'D:\Program Files (x86)\Steam\steamapps\common\worldbox\worldbox.exe' -WorkingDirectory 'D:\Program Files (x86)\Steam\steamapps\common\worldbox'
$h = 0
for ($i=0; $i -lt 120; $i++) {
  Start-Sleep -Milliseconds 1000
  $p = Get-Process worldbox -ErrorAction SilentlyContinue | Select-Object -First 1
  if ($p -and $p.MainWindowHandle -ne 0) { $h = $p.MainWindowHandle; Write-Output ('window after ' + $i + 's hwnd=' + $h); break }
}
if ($h -eq 0) { Write-Output 'NO_WINDOW' } else { Write-Output 'OK' }