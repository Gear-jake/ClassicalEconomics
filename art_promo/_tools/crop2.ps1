Add-Type -AssemblyName System.Drawing
function CropPart($file, $x, $y, $w, $h, $out) {
  $src = [System.Drawing.Image]::FromFile($file)
  $bmp = New-Object System.Drawing.Bitmap($w, $h)
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.DrawImage($src, (New-Object System.Drawing.Rectangle(0,0,$w,$h)), (New-Object System.Drawing.Rectangle($x,$y,$w,$h)), [System.Drawing.GraphicsUnit]::Pixel)
  $bmp.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
  $g.Dispose(); $bmp.Dispose(); $src.Dispose()
}
CropPart 'art_promo/_raw/h1.png' 1420 1140 900 260 'art_promo/_raw/h1c.png'
CropPart 'art_promo/_raw/h2.png' 1100 1140 900 260 'art_promo/_raw/h2c.png'
Write-Output 'ok'
