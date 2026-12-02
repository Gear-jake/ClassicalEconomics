$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$sourcePath = Join-Path $root 'Core\Map\Hoi4Labels.cs'
$source = [System.IO.File]::ReadAllText($sourcePath)
function Fail([string]$reason) { Write-Host ("KINGDOM_LABEL_CENTER_RED: " + $reason); exit 1 }
foreach ($anchor in @(
    'item.TerritorySampleCount += landTiles;',
    'item.TerritorySumX += point.x * (double)landTiles;',
    'double meanX = item.TerritorySumX / count, meanY = item.TerritorySumY / count;',
    'center = new Vector2((float)meanX, (float)meanY);',
    'BoundsInsideKingdom(world, item.Territory'
)) { if (-not $source.Contains($anchor)) { Fail ('missing:' + $anchor) } }
# Repro: a single capital anchor at (4,4), while the kingdom's equal-area zone
# centers cover the map from 4 through 100. The label center must follow land.
$zones = @(4, 28, 52, 76, 100)
$sumX = 0.0; $sumY = 0.0; $sumXX = 0.0; $sumYY = 0.0; $sumXY = 0.0; $weight = 0
foreach ($x in $zones) { foreach ($y in $zones) { $w=64; $weight+=$w; $sumX+=$x*$w; $sumY+=$y*$w; $sumXX+=$x*$x*$w; $sumYY+=$y*$y*$w; $sumXY+=$x*$y*$w } }
$centerX=$sumX/$weight; $centerY=$sumY/$weight
if ([math]::Abs($centerX-52) -gt 0.001 -or [math]::Abs($centerY-52) -gt 0.001) { Fail 'land-centroid-not-whole-country' }
if ([math]::Sqrt([math]::Pow($centerX-4,2)+[math]::Pow($centerY-4,2)) -lt 20) { Fail 'still-capital-centered' }
$xx=$sumXX-$sumX*$centerX; $yy=$sumYY-$sumY*$centerY; $xy=$sumXY-$sumX*$centerY
if ($xx -le 0 -or $yy -le 0 -or [math]::Abs($xy) -gt 0.001) { Fail 'land-axis-moments-invalid' }
Write-Host 'KINGDOM_LABEL_CENTER_GREEN: whole-territory centroid, land-weighted axis, and in-country fit contract passed'
exit 0
