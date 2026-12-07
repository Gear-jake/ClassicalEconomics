$paths = @('HKCU:\Software\mkarpenko\WorldBox.real','HKCU:\Software\mkarpenko\WorldBox')
foreach ($p in $paths) { if (Test-Path $p) { Write-Output ('KEY ' + $p); (Get-ItemProperty $p).PSObject.Properties | Where-Object { $_.Name -notlike 'PS*' } | ForEach-Object { Write-Output ('  ' + $_.Name + ' = ' + $_.Value) } } else { Write-Output ('MISSING ' + $p) } }
