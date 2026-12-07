$gd = 'D:\Program Files (x86)\Steam\steamapps\common\worldbox'
Start-Process -FilePath (Join-Path $gd 'worldbox.exe') -WorkingDirectory $gd -ArgumentList '-screen-fullscreen 1 -screen-width 2560 -screen-height 1440'
Write-Output 'launched fullscreen'
