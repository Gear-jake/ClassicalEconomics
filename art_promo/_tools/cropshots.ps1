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
New-Item -ItemType Directory -Path 'art_promo/shots' -Force | Out-Null
Crop 'art_promo/_raw/lo2.png' 0 0 2560 1400 'art_promo/shots/01-overview.png'
Crop 'art_promo/_raw/kp1.png' 8 18 1080 240 'art_promo/shots/02-kingdom-panel.png'
Crop 'art_promo/_raw/shot03.png' 250 270 690 830 'art_promo/shots/03-economy.png'
Crop 'art_promo/_raw/set1.png' 760 455 780 350 'art_promo/shots/06-compat.png'
Crop 'art_promo/_raw/ev1.png' 935 275 720 450 'art_promo/shots/07-ledger-audit.png'
Crop 'art_promo/_raw/z_b.png' 0 0 2560 1400 'art_promo/shots/01b-map-zoomout.png'
