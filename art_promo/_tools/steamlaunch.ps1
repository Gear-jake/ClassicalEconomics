$steam = 'D:\Program Files (x86)\Steam\steam.exe'
if (-not (Test-Path $steam)) { Write-Output 'NO_STEAM_EXE'; exit 2 }
$exist = Get-Process steam -ErrorAction SilentlyContinue
if (-not $exist) { Write-Output 'starting steam'; Start-Process -FilePath $steam -ArgumentList '-silent' } else { Write-Output 'steam already running' }
$ok = $false
for ($i=0; $i -lt 30; $i++) { Start-Sleep -Seconds 2; if (Get-Process steam -ErrorAction SilentlyContinue) { $ok = $true; break } }
Write-Output ('steam_present=' + $ok)
Start-Sleep -Seconds 8
$gd = 'D:\Program Files (x86)\Steam\steamapps\common\worldbox'
Start-Process -FilePath (Join-Path $gd 'worldbox.exe') -WorkingDirectory $gd
$t0 = Get-Date
$f = 'C:\Users\Administrator\AppData\LocalLow\mkarpenko\WorldBox.real\Player.log'
for ($i=0; $i -lt 15; $i++) {
  Start-Sleep -Seconds 3
  $p = Get-Process worldbox -ErrorAction SilentlyContinue
  $n = 0; if (Test-Path $f) { $n = (Get-Content $f | Measure-Object -Line).Lines }
  $st = 'DEAD'; if ($p) { $st = 'ALIVE' }
  Write-Output ('t=' + (($i+1)*3) + 's ' + $st + ' log=' + $n)
}
