Add-Type -AssemblyName System.Drawing
$files = @('art_promo/_raw/hA.png','art_promo/_raw/hB.png','art_promo/_raw/hC.png')
$w = 1400; $h = 240
$dst = New-Object System.Drawing.Bitmap($w, ($h*3))
$g = [System.Drawing.Graphics]::FromImage($dst)
$i = 0
foreach ($f in $files) {
  $src = [System.Drawing.Image]::FromFile((Resolve-Path $f))
  $g.DrawImage($src, (New-Object System.Drawing.Rectangle(0, ($i*$h), $w, $h)), (New-Object System.Drawing.Rectangle(500, 900, $w, $h)), [System.Drawing.GraphicsUnit]::Pixel)
  $src.Dispose(); $i++
}
$dst.Save('art_promo/_raw/tips.png', [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $dst.Dispose()
Write-Output 'ok'
