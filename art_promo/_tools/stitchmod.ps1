Add-Type -AssemblyName System.Drawing
$dst = New-Object System.Drawing.Bitmap(1500, 480)
$g = [System.Drawing.Graphics]::FromImage($dst)
$s1 = [System.Drawing.Image]::FromFile('art_promo/_raw/P2.png')
$g.DrawImage($s1, (New-Object System.Drawing.Rectangle(0,0,1500,160)), (New-Object System.Drawing.Rectangle(400,1250,1500,160)), [System.Drawing.GraphicsUnit]::Pixel)
$s2 = [System.Drawing.Image]::FromFile('art_promo/_raw/Pmod.png')
$g.DrawImage($s2, (New-Object System.Drawing.Rectangle(0,165,1500,300)), (New-Object System.Drawing.Rectangle(300,1120,1500,300)), [System.Drawing.GraphicsUnit]::Pixel)
$dst.Save('art_promo/_raw/modtab.png', [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $dst.Dispose(); $s1.Dispose(); $s2.Dispose()
Write-Output 'ok'
