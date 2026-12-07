param([string]$Img,[int]$Thresh=600)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$bmp = [System.Drawing.Bitmap]::FromFile($Img)
$w = $bmp.Width; $h = $bmp.Height
$rows = @()
for ($y = 0; $y -lt $h; $y++) {
  $c = 0
  for ($x = 0; $x -lt $w; $x += 2) {
    $px = $bmp.GetPixel($x, $y)
    if ($px.R -gt 150 -and $px.G -gt 110 -and $px.B -lt 150 -and ($px.R - $px.B) -gt 40) { $c++ }
  }
  if ($c -gt $Thresh) { $rows += ('row y=' + $y + ' gold=' + $c) }
}
$cols = @()
for ($x = 0; $x -lt $w; $x += 2) {
  $c = 0
  for ($y = 0; $y -lt $h; $y += 2) {
    $px = $bmp.GetPixel($x, $y)
    if ($px.R -gt 150 -and $px.G -gt 110 -and $px.B -lt 150 -and ($px.R - $px.B) -gt 40) { $c++ }
  }
  if ($c -gt ($Thresh/3)) { $cols += ('col x=' + $x + ' gold=' + $c) }
}
$bmp.Dispose()
$rows | Select-Object -First 25 | ForEach-Object { Write-Output $_ }
Write-Output '---'
$cols | Select-Object -First 25 | ForEach-Object { Write-Output $_ }
