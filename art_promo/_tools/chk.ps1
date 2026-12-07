$s = Get-Process steam -ErrorAction SilentlyContinue
$w = Get-Process worldbox -ErrorAction SilentlyContinue
Write-Output ('steam=' + $(if ($s) {'alive pid ' + $s.Id} else {'NONE'}))
Write-Output ('worldbox=' + $(if ($w) {'alive pid ' + $w.Id} else {'NONE'}))
$f = 'C:\Users\Administrator\AppData\LocalLow\mkarpenko\WorldBox.real\Player.log'
if (Test-Path $f) { Write-Output ('loglines=' + (Get-Content $f | Measure-Object -Line).Lines); Get-Content $f -Tail 12 | ForEach-Object { Write-Output ('  ' + $_) } }
