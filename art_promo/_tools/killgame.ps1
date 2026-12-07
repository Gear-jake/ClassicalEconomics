Get-Process worldbox -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 1500
$w = Get-Process worldbox -ErrorAction SilentlyContinue
if ($w) { Write-Output ('still=' + ($w | ForEach-Object { $_.Id }) -join ',') } else { Write-Output 'worldbox-stopped' }
