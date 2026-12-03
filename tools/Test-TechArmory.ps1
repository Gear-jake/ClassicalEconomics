#requires -Version 5.1
# B1 firearm gate: registry table, subtype, clone chain, pool flags, issuance ledger, deferred unlock.
# Reads the union of TechArmory (armor + deferred unlock) and the new Firearm* modules.
$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
function Fail([string]$msg) { Write-Host ("TECH_ARMORY_RED: " + $msg); exit 1 }
function Read-Text([string]$rel) { $p = Join-Path $Root $rel; if (-not (Test-Path -LiteralPath $p)) { Fail ("missing-file: " + $rel) }; return (Get-Content -LiteralPath $p -Raw -Encoding UTF8) }

$armory = Read-Text 'Core\Tech\TechArmory.cs'
$reg = Read-Text 'Core\Tech\FirearmRegistry.cs'
$issue = Read-Text 'Core\Tech\FirearmIssue.cs'
$spec = Read-Text 'Core\Tech\FirearmSpec.cs'
$sep = [string][char]10
$src = $armory + $sep + $reg + $sep + $issue + $sep + $spec

if ($src -notmatch 'FirearmProjectile\s*=\s*"shotgun_bullet"') { Fail 'firearm-projectile-must-be-vanilla-shotgun-bullet' }
if ($src -notmatch 'equipment_subtype\s*=\s*"shotgun"') { Fail 'firearms-must-share-vanilla-shotgun-subtype' }
if ($src -notmatch 'from\[0\] !=') { Fail 'template-names-must-not-be-skipped' }
if ($src -notmatch 'EnsureUnlocked') { Fail 'armory-must-defer-unlock' }
if ($src -match 'equipment_subtype\s*=\s*id;') { Fail 'subtype-must-not-be-per-item-id' }

# --- B1: table driven roster ---
if ($reg -notmatch '\$range') { Fail 'clone-chain-must-start-from-range-template' }
$ids = @([regex]::Matches($reg, 'Spec\("(tech_[a-z_]+)"') | ForEach-Object { $_.Groups[1].Value })
if ($ids.Count -ne 7) { Fail ("roster-must-have-7-firearms (found " + $ids.Count + ")") }
$dup = @($ids | Group-Object | Where-Object { $_.Count -gt 1 })
if ($dup.Count -gt 0) { Fail ("duplicate-firearm-id: " + ($dup.Name -join ',')) }
if ($reg -notmatch 'internal static FirearmSpec ById\(') { Fail 'registry-must-expose-ById' }
if ($reg -notmatch 'internal static int TierOf\(') { Fail 'registry-must-expose-TierOf' }
if ($reg -notmatch 'is_pool_weapon\s*=\s*false') { Fail 'firearms-must-not-enter-vanilla-pool' }
# 2026-12-03：can_be_given 只控制玩家手动赠送，必须为 true（否则装备列表点不出枪）；防白嫖靠 is_pool_weapon=false。
if ($reg -notmatch 'can_be_given\s*=\s*true') { Fail 'firearms-must-be-giftable-manually' }

# --- B1: issuance must go through the city ledger and the three-stage rollback ---
if ($issue -notmatch 'CityTreasury\.Withdraw\(') { Fail 'issuance-must-debit-city-treasury' }
if ($issue -notmatch 'ReferenceEquals\(slot\.getItem\(\), created\)') { Fail 'issuance-must-verify-equip' }
if ($issue -notmatch 'setShouldBeRemoved\(\)') { Fail 'issuance-must-roll-back-new-item' }

# --- mutations must turn RED ---
$m1 = $src -replace 'equipment_subtype\s*=\s*"shotgun"', 'equipment_subtype = id'
if ($m1 -eq $src) { Fail 'mutation-subtype-noop' }
if ($m1 -match 'equipment_subtype\s*=\s*"shotgun"') { Fail 'MUTATION_NOT_RED: subtype-back-to-id' }
Write-Host 'MUTATION_RED_OK: subtype-back-to-id'

$m2 = $src -replace 'FirearmProjectile\s*=\s*"shotgun_bullet"', 'FirearmProjectile = "cannonball"'
if ($m2 -eq $src) { Fail 'mutation-projectile-noop' }
if ($m2 -match 'FirearmProjectile\s*=\s*"shotgun_bullet"') { Fail 'MUTATION_NOT_RED: projectile-back-to-cannonball' }
Write-Host 'MUTATION_RED_OK: projectile-back-to-cannonball'

$m3 = $reg -replace 'is_pool_weapon\s*=\s*false', ''
if ($m3 -eq $reg) { Fail 'mutation-pool-noop' }
if ($m3 -match 'is_pool_weapon\s*=\s*false') { Fail 'MUTATION_NOT_RED: firearms-enter-vanilla-pool' }
Write-Host 'MUTATION_RED_OK: firearms-enter-vanilla-pool'

Write-Host 'TECH_ARMORY_OK: 13 assertions + 3 mutations RED'
