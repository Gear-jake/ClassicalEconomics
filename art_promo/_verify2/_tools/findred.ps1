param([string]$Img)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$bmp = [System.Drawing.Bitmap]::FromFile($Img)
$w = $bmp.Width; $h = $bmp.Height
$rowCount = New-Object int[] $h
for ($y = 0; $y -lt $h; $y += 1) {
  $c = 0
  for ($x = 0; $x -lt $w; $x += 2) {
    $px = $bmp.GetPixel($x, $y)
    if ($px.R -gt 170 -and $px.G -lt 90 -and $px.B -lt 90) { $c++ }
  }
  $rowCount[$y] = $c
}
$inBand = $false; $start = 0; $bands = @()
for ($y = 0; $y -lt $h; $y++) {
  $on = $rowCount[$y] -gt 60
  if ($on -and -not $inBand) { $inBand = $true; $start = $y }
  elseif (-not $on -and $inBand) { $inBand = $false; if (($y - $start) -gt 15) { $bands += ,@($start, ($y-1)) } }
}
if ($inBand) { $bands += ,@($start, ($h-1)) }
foreach ($b in $bands) {
  $y1 = $b[0]; $y2 = $b[1]; $ym = [int](($y1+$y2)/2)
  $minx = $w; $maxx = 0
  for ($x = 0; $x -lt $w; $x += 2) {
    $px = $bmp.GetPixel($x, $ym)
    if ($px.R -gt 170 -and $px.G -lt 90 -and $px.B -lt 90) { if ($x -lt $minx) { $minx = $x }; if ($x -gt $maxx) { $maxx = $x } }
  }
  Write-Output ('band y=' + $y1 + '..' + $y2 + ' x=' + $minx + '..' + $maxx + ' center=' + ([int](($minx+$maxx)/2)) + ',' + $ym)
}
$bmp.Dispose()
