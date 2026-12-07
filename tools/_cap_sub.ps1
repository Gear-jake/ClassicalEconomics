Add-Type -AssemblyName System.Drawing
$bmp = New-Object System.Drawing.Bitmap 2560, 1600
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen(-3, -1600, 0, 0, (New-Object System.Drawing.Size 2560, 1600))
$out = Join-Path $env:TEMP "game1.png"
$bmp.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $bmp.Dispose()
Write-Output ("OK " + $out)