Add-Type -AssemblyName System.Drawing
$files = @('L3','L4','L5','L9')
$dst = New-Object System.Drawing.Bitmap(1100, 460)
$g = [System.Drawing.Graphics]::FromImage($dst)
$i = 0
foreach ($f in $files) {
  $src = [System.Drawing.Image]::FromFile("art_promo/_raw/$f.png")
  $g.DrawImage($src, (New-Object System.Drawing.Rectangle(0, ($i*115), 1100, 115)), (New-Object System.Drawing.Rectangle(560, 1010, 1100, 115)), [System.Drawing.GraphicsUnit]::Pixel)
  $src.Dispose(); $i++
}
$dst.Save('art_promo/_raw/labels.png', [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $dst.Dispose()
Write-Output 'ok'
