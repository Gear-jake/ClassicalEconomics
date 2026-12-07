Add-Type -AssemblyName System.Drawing
$items = @(@('N6',1310),@('N7',1470),@('N8',1590))
$dst = New-Object System.Drawing.Bitmap(1400, 480)
$g = [System.Drawing.Graphics]::FromImage($dst)
$i = 0
foreach ($it in $items) {
  $f = $it[0]; $cx = [int]$it[1] - 560; if ($cx -lt 0) { $cx = 0 }
  $src = [System.Drawing.Image]::FromFile("art_promo/_raw/$f.png")
  $crop = New-Object System.Drawing.Bitmap(1400, 158)
  $cg = [System.Drawing.Graphics]::FromImage($crop)
  $cg.DrawImage($src, (New-Object System.Drawing.Rectangle(0,0,1400,158)), (New-Object System.Drawing.Rectangle($cx, 1250, 1400, 158)), [System.Drawing.GraphicsUnit]::Pixel)
  $cg.Dispose()
  $g.DrawImage($crop, (New-Object System.Drawing.Rectangle(0, ($i*160), 1400, 158)))
  $crop.Dispose(); $src.Dispose(); $i++
}
$dst.Save('art_promo/_raw/tips3.png', [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $dst.Dispose()
Write-Output 'ok'
