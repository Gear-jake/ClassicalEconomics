Add-Type -AssemblyName System.Drawing
$items = @(@('M3',960),@('M4',1070),@('M5',1195),@('M9',1665))
$dst = New-Object System.Drawing.Bitmap(1400, 640)
$g = [System.Drawing.Graphics]::FromImage($dst)
$g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
$i = 0
foreach ($it in $items) {
  $f = $it[0]; $cx = [int]$it[1] - 560
  if ($cx -lt 0) { $cx = 0 }
  $src = [System.Drawing.Image]::FromFile("art_promo/_raw/$f.png")
  $crop = New-Object System.Drawing.Bitmap(1400, 158)
  $cg = [System.Drawing.Graphics]::FromImage($crop)
  $cg.DrawImage($src, (New-Object System.Drawing.Rectangle(0,0,1400,158)), (New-Object System.Drawing.Rectangle($cx, 1250, 1400, 158)), [System.Drawing.GraphicsUnit]::Pixel)
  $cg.Dispose()
  $g.DrawImage($crop, (New-Object System.Drawing.Rectangle(0, ($i*160), 1400, 158)))
  $crop.Dispose(); $src.Dispose(); $i++
}
$dst.Save('art_promo/_raw/tips2.png', [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $dst.Dispose()
Write-Output 'ok'
