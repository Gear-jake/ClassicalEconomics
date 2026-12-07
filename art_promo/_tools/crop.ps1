Add-Type -AssemblyName System.Drawing
$src = [System.Drawing.Image]::FromFile('art_promo/_raw/s6.png')
$rect = New-Object System.Drawing.Rectangle(520, 1090, 1500, 160)
$out = New-Object System.Drawing.Bitmap(1500, 160)
$g = [System.Drawing.Graphics]::FromImage($out)
$g.DrawImage($src, (New-Object System.Drawing.Rectangle(0,0,1500,160)), $rect, [System.Drawing.GraphicsUnit]::Pixel)
$g.Dispose()
$big = New-Object System.Drawing.Bitmap(3000, 320)
$g2 = [System.Drawing.Graphics]::FromImage($big)
$g2.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
$g2.DrawImage($out, 0, 0, 3000, 320)
$big.Save('art_promo/_raw/crop-bar.png', [System.Drawing.Imaging.ImageFormat]::Png)
$g2.Dispose(); $big.Dispose(); $out.Dispose(); $src.Dispose()
Write-Output 'cropped'
