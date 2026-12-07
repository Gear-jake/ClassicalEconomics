$p = Get-Process worldbox -ErrorAction SilentlyContinue
if ($p) { Write-Output ('ALIVE pid=' + $p.Id) } else { Write-Output 'DEAD' }
$f = 'C:\Users\Administrator\AppData\LocalLow\mkarpenko\WorldBox.real\Player.log'
if (Test-Path $f) { $n = (Get-Content $f | Measure-Object -Line).Lines; Write-Output ('loglines=' + $n) }
