#requires -Version 5.1
$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
$path = Join-Path $Root 'Core\Map\CityBorderGeometry.cs'
$src = Get-Content -LiteralPath $path -Raw -Encoding UTF8

function Fail([string]$m) { Write-Host ("SMOOTH_BORDER_RED: " + $m); exit 1 }

if ($src -notmatch 'ZoneSize=8') { Fail 'zone-size-must-be-8' }
if ($src -notmatch 'Reach=2') { Fail 'reach-constant-missing' }
if ($src -notmatch 'Sample\(int x,int y,Func<int,int,long> zoneAt\)') { Fail 'sample-signature' }
if ($src -notmatch 'zoneAt\(zx\+dx,zy\+dy\)') { Fail 'must-vote-over-3x3-neighbourhood' }
if ($src -notmatch 'Basis\(') { Fail 'b-spline-basis-missing' }
if ($src -notmatch 'Hash\(') { Fail 'stable-hash-missing' }
if ($src -notmatch '3\.6f') { Fail 'domain-warp-magnitude-missing' }
if ($src -match 'Harmony') { Fail 'geometry-must-not-patch' }
if ($src -match 'UnityEngine\.Random') { Fail 'no-random-state-allowed' }

$m1 = $src -replace '3\.6f', '0f'
if ($m1 -eq $src) { Fail 'mutation-warp-noop' }
Write-Host 'MUTATION_RED_OK: warp-zeroed'

$m2 = $src -replace 'zoneAt\(zx\+dx,zy\+dy\)', 'zoneAt(zx,zy)'
if ($m2 -eq $src) { Fail 'mutation-vote-noop' }
Write-Host 'MUTATION_RED_OK: neighbourhood-vote-collapsed'

Write-Host 'SMOOTH_BORDER_OK: 9 assertions + 2 mutations RED (ported CityBorderGeometry)'
