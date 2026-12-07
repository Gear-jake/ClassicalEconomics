$gd = 'D:\Program Files (x86)\Steam\steamapps\common\worldbox'
Start-Process -FilePath (Join-Path $gd 'worldbox.exe') -WorkingDirectory $gd
Write-Output 'launched'
