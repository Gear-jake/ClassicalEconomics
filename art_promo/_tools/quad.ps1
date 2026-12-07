Add-Type -AssemblyName System.Drawing
$names = @('f2','f3','f9','f10')
$dst = New-Object System.Drawing.Bitmap(1440, 810)
$g = [System.Drawing.Graphics]::FromImage($dst)
$pos = @(@(0,0),@(720,0),@(0,405),@(720,405))
$i = 0
foreach ($n in $names) {
  $src = [System.Drawing.Image]::FromFile("art_promo/_raw/$n.png")
  $g.DrawImage($src, (New-Object System.Drawing.Rectangle($pos[$i][0], $pos[$i][1], 720, 405)), (New-Object System.Drawing.Rectangle(920, 520, 1440, 810)), [System.Drawing.GraphicsUnit]::Pixel)
  $src.Dispose(); $i++
}
$dst.Save('art_promo/_raw/dbg.png', [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $dst.Dispose()
Write-Output 'ok'
