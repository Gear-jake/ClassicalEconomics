Add-Type -AssemblyName System.Drawing
$root=Split-Path -Parent $PSScriptRoot
$src=Join-Path $root 'backups/worldbox_relaunch_foreground_20261123.png'
$out=Join-Path $root 'backups/worldbox_toolbar_full_crop_20261123.png'
$img=[System.Drawing.Bitmap]::FromFile($src)
$rect=New-Object System.Drawing.Rectangle(700,970,1180,182)
$crop=$img.Clone($rect,$img.PixelFormat)
$crop.Save($out,[System.Drawing.Imaging.ImageFormat]::Png)
$img.Dispose();$crop.Dispose()
Write-Host "CROP=$out"
