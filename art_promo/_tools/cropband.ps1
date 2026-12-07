Add-Type -AssemblyName System.Drawing
$src = [System.Drawing.Image]::FromFile('art_promo/_raw/k1.png')
$bmp = New-Object System.Drawing.Bitmap(2560, 420)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.DrawImage($src, (New-Object System.Drawing.Rectangle(0,0,2560,420)), (New-Object System.Drawing.Rectangle(0,1020,2560,420)), [System.Drawing.GraphicsUnit]::Pixel)
$bmp.Save('art_promo/_raw/k1c.png', [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $bmp.Dispose(); $src.Dispose()
Write-Output 'ok'
