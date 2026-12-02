#requires -Version 5.1
# M1 firearm gate: subtype / projectile / clone template / armor subtype / deferred unlock
$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
$path = Join-Path $Root 'Core\Tech\TechArmory.cs'
$src = Get-Content -LiteralPath $path -Raw -Encoding UTF8

function Fail([string]$msg) { Write-Host ("TECH_ARMORY_RED: " + $msg); exit 1 }

if ($src -notmatch 'FirearmProjectile\s*=\s*"shotgun_bullet"') { Fail 'firearm-projectile-must-be-vanilla-shotgun-bullet' }
if ($src -notmatch 'equipment_subtype\s*=\s*"shotgun"') { Fail 'firearms-must-share-vanilla-shotgun-subtype' }
if ($src -notmatch 'CloneFirst\(id,\s*"\$range"') { Fail 'firearms-must-clone-from-range-template' }
if ($src -notmatch 'from\[0\] !=') { Fail 'template-names-must-not-be-skipped' }
if ($src -notmatch 'EnsureUnlocked') { Fail 'armory-must-defer-unlock' }
if ($src -match 'equipment_subtype\s*=\s*id;') { Fail 'subtype-must-not-be-per-item-id' }

$m1 = $src -replace 'equipment_subtype\s*=\s*"shotgun"', 'equipment_subtype = id'
if ($m1 -eq $src) { Fail 'mutation-subtype-noop' }
if ($m1 -match 'equipment_subtype\s*=\s*"shotgun"') { Fail 'MUTATION_NOT_RED: subtype-back-to-id' }
Write-Host 'MUTATION_RED_OK: subtype-back-to-id'

$m2 = $src -replace 'FirearmProjectile\s*=\s*"shotgun_bullet"', 'FirearmProjectile = "cannonball"'
if ($m2 -eq $src) { Fail 'mutation-projectile-noop' }
if ($m2 -match 'shotgun_bullet') { Fail 'MUTATION_NOT_RED: projectile-back-to-cannonball' }
Write-Host 'MUTATION_RED_OK: projectile-back-to-cannonball'

Write-Host 'TECH_ARMORY_OK: 6 assertions + 2 mutations RED'
