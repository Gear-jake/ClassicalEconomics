Add-Type -AssemblyName System.Drawing
$img = [System.Drawing.Image]::FromFile((Resolve-Path 'art_promo/_raw/set1.png'))
$bmp = New-Object System.Drawing.Bitmap(800, 600)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.DrawImage($img, (New-Object System.Drawing.Rectangle(0,0,800,600)), (New-Object System.Drawing.Rectangle(758,452,800,600)), [System.Drawing.GraphicsUnit]::Pixel)
$bmp.Save('art_promo/shots/06-compat.png', [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $bmp.Dispose(); $img.Dispose()
Write-Output 'ok'
