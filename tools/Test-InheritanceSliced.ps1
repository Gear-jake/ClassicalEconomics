param([string]$Root = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'

# The old sliced scan could reissue the victim's stale money after the vanilla kill.
# This entry point now checks that no frame-driven inheritance or damage attribution returns.
$engine = [IO.File]::ReadAllText((Join-Path $Root 'Core/InheritanceEngine.cs'))
$tracker = [IO.File]::ReadAllText((Join-Path $Root 'Core/DamageTracker.cs'))
$patch = [IO.File]::ReadAllText((Join-Path $Root 'Core/Patches/PatchInheritance.cs'))
function Get-Violation([string]$e, [string]$t, [string]$p) {
    if ($e -notmatch 'public static void Tick\(float deltaTime\)\s*\{\s*\}') { return 'legacy-tick-does-work' }
    if ($e -match 'units_only_alive|DamageTracker\.|TryDistributeByDamage') { return 'polling-reintroduced' }
    if ($t -match 'getHealth\(|main_attacker|AddDamage\(') { return 'damage-attribution-reintroduced' }
    if ($p -match 'IsNaturalDeath\(|attackedBy|main_attacker') { return 'kill-attribution-must-follow-vanilla' }
    return ''
}
$v = Get-Violation $engine $tracker $patch
if ($v) { Write-Host "INHERITANCE_SLICED_RED: $v"; exit 1 }
if ((Get-Violation ($engine.Replace('Tick(float deltaTime) { }', 'Tick(float deltaTime) { Scan(); }')) $tracker $patch) -ne 'legacy-tick-does-work' -or
    (Get-Violation $engine ($tracker + ' AddDamage(') $patch) -ne 'damage-attribution-reintroduced' -or
    (Get-Violation $engine $tracker ($patch + ' IsNaturalDeath(')) -ne 'kill-attribution-must-follow-vanilla') {
    Write-Host 'INHERITANCE_SLICED_RED: mutation escaped guard'
    exit 1
}
Write-Host 'INHERITANCE_SLICED_GREEN: event-driven settlement, 3 mutations rejected'
