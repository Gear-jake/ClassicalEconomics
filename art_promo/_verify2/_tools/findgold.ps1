param([string]$Img,[int]$X1=0,[int]$Y1=0,[int]$X2=1920,[int]$Y2=1080)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$bmp = [System.Drawing.Bitmap]::FromFile($Img)
$minx = 99999; $maxx = -1; $miny = 99999; $maxy = -1; $n = 0
for ($y = $Y1; $y -lt $Y2; $y++) {
  for ($x = $X1; $x -lt $X2; $x++) {
    $px = $bmp.GetPixel($x, $y)
    if ($px.R -gt 190 -and $px.G -gt 150 -and $px.B -lt 130 -and ($px.R - $px.B) -gt 80) {
      $n++
      if ($x -lt $minx) { $minx = $x }; if ($x -gt $maxx) { $maxx = $x }
      if ($y -lt $miny) { $miny = $y }; if ($y -gt $maxy) { $maxy = $y }
    }
  }
}
$bmp.Dispose()
if ($n -gt 0) { Write-Output ('gold n=' + $n + ' bbox=' + $minx + ',' + $miny + '..' + $maxx + ',' + $maxy + ' center=' + ([int](($minx+$maxx)/2)) + ',' + ([int](($miny+$maxy)/2))) } else { Write-Output 'gold none' }
