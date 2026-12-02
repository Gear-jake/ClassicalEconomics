Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent $PSScriptRoot
$src = Join-Path $root 'backups/worldbox_after_deploy_20261123.png'
$out = Join-Path $root 'backups/worldbox_toolbar_crop_20261123.png'
$img = [System.Drawing.Bitmap]::FromFile($src)
$rect = New-Object System.Drawing.Rectangle(0, 1040, $img.Width, 112)
$crop = $img.Clone($rect, $img.PixelFormat)
$crop.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
$img.Dispose(); $crop.Dispose()
Write-Host "CROP=$out"
