$gd = 'D:\Program Files (x86)\Steam\steamapps\common\worldbox'
$args2 = '-screen-fullscreen 0 -screen-width 2560 -screen-height 1440'
Start-Process -FilePath (Join-Path $gd 'worldbox.exe') -WorkingDirectory $gd -ArgumentList $args2
Write-Output 'launched with args'
