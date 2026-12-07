$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
function Crop($src, $x, $y, $w, $h, $out) {
  $img = [System.Drawing.Image]::FromFile((Resolve-Path $src))
  $bmp = New-Object System.Drawing.Bitmap($w, $h)
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.DrawImage($img, (New-Object System.Drawing.Rectangle(0,0,$w,$h)), (New-Object System.Drawing.Rectangle($x,$y,$w,$h)), [System.Drawing.GraphicsUnit]::Pixel)
  $bmp.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
  $g.Dispose(); $bmp.Dispose(); $img.Dispose()
  Write-Output ('ok ' + $out)
}
Crop 'art_promo/_raw/kp1.png' 6 30 1072 210 'art_promo/shots/02-kingdom-panel.png'
Crop 'art_promo/_raw/shot02.png' 932 300 698 762 'art_promo/shots/07-ledger-audit.png'
Crop 'art_promo/_raw/set1.png' 756 480 800 520 'art_promo/shots/06-compat.png'
