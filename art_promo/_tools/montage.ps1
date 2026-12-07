Add-Type -AssemblyName System.Drawing
$cands = @(@('mod2',1080,440),@('Pmod',1080,440),@('c2',1080,440))
$dst = New-Object System.Drawing.Bitmap(900, 660)
$g = [System.Drawing.Graphics]::FromImage($dst)
$i = 0
foreach ($c in $cands) {
  $f = "art_promo/_raw/$($c[0]).png"
  if (Test-Path $f) {
    $src = [System.Drawing.Image]::FromFile((Resolve-Path $f))
    $g.DrawImage($src, (New-Object System.Drawing.Rectangle(0, ($i*220), 900, 220)), (New-Object System.Drawing.Rectangle([int]$c[1], [int]$c[2], 700, 171)), [System.Drawing.GraphicsUnit]::Pixel)
    $src.Dispose()
  }
  $i++
}
$dst.Save('art_promo/_raw/cands.png', [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $dst.Dispose()
Write-Output 'ok'
