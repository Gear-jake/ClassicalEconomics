Add-Type -AssemblyName System.Drawing
$src = [System.Drawing.Image]::FromFile('art_promo/_raw/z1.png')
$bmp = New-Object System.Drawing.Bitmap(2400, 400)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.DrawImage($src, (New-Object System.Drawing.Rectangle(0,0,2400,400)), (New-Object System.Drawing.Rectangle(80,1030,2400,400)), [System.Drawing.GraphicsUnit]::Pixel)
$bmp.Save('art_promo/_raw/z1c.png', [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $bmp.Dispose(); $src.Dispose()
Write-Output 'ok'
