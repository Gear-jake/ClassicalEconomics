param([string]$Img,[int]$Y1=0,[int]$Y2=1080,[int]$X1=0,[int]$X2=1920,[int]$MinRun=8)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$bmp = [System.Drawing.Bitmap]::FromFile($Img)
$cols = @()
for ($x = $X1; $x -lt $X2; $x++) {
  $c = 0
  for ($y = $Y1; $y -lt $Y2; $y++) {
    $px = $bmp.GetPixel($x, $y)
    if ($px.R -gt 185 -and $px.G -gt 145 -and $px.B -lt 135 -and ($px.R - $px.B) -gt 70) { $c++ }
  }
  $cols += $c
}
$bmp.Dispose()
$inRun = $false; $start = 0; $runs = @()
for ($i = 0; $i -lt $cols.Count; $i++) {
  $on = $cols[$i] -ge 2
  if ($on -and -not $inRun) { $inRun = $true; $start = $i }
  elseif (-not $on -and $inRun) { $inRun = $false; $len = $i - $start; if ($len -ge $MinRun) { $runs += ,@(($X1+$start), $len) } }
}
if ($inRun) { $len = $cols.Count - $start; if ($len -ge $MinRun) { $runs += ,@(($X1+$start), $len) } }
foreach ($r in $runs) { Write-Output ('run x=' + $r[0] + ' len=' + $r[1] + ' center=' + ($r[0] + [int]($r[1]/2))) }
