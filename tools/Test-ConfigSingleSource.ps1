param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# -----------------------------------------------------------------------------
# [W3.1 single source of config] 2026-10-17
#
# Goal (refactor outline v3.0): adding one config key touches ONE place. The old `5 places` were:
#   1) default_config.json   2) Models/UnrestConfig.cs fields + defaults
#   3) the per-line group.TryGetValue(...) parsing in Services/ConfigCallbacks.cs
#   4) ui/locales/ keys in 6 languages   5) the gate table
#
# Step 3 is collapsed into ONE switch inside SyncFromModConfig:
#   foreach (var kvp in group) { var v = kvp.Value; switch (kvp.Key) { case "key": ... } }
# Order must hold: presets first, then per-key overrides (a hand-edited config.json wins).
#
# 2026-12-08: every setting moved into NML and the config grew to two groups
# (economy_general + economy_advanced, 34 items), so the trip is now nested:
#   foreach (var group in AllGroups(cfg))
#   foreach (var kvp in group) { if (_sessionOverrides.Contains(kvp.Key)) continue; switch (kvp.Key) ... }
# The switch is still the single parse point for every scalar key; only the iteration is nested.
# Audit trail of the guard: a hand-written TryGetValue is only allowed for the special keys
# (presets / strings / multi-field linkage) listed in $SpecialKeys.
#
# Keep the UTF-8 BOM and keep comments in English. Without a BOM PowerShell 5.1 decodes the file
# as ANSI and the tail byte of a CJK comment can swallow the following newline/quote, which turns
# a later statement into comment text and makes this gate die with a parser error (seen twice).
# -----------------------------------------------------------------------------
$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)

function Read-T([string]$rel) {
    $p = Join-Path $Root $rel
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { return $null }
    return [System.IO.File]::ReadAllText($p, $utf8)
}

$cb = Read-T 'Services\ConfigCallbacks.cs'
$unrest = Read-T 'Models\UnrestConfig.cs'
if ([string]::IsNullOrWhiteSpace($cb) -or [string]::IsNullOrWhiteSpace($unrest)) {
    Write-Host 'CONFIG_SINGLE_SOURCE_RED: missing ConfigCallbacks.cs / UnrestConfig.cs'
    exit 1
}

# Keys that may still be parsed by hand (presets, strings, multi-field linkage).
# 2026-12-08: estates_recompute_years / market_recompute_years moved into the generated switch
# as normal cases, so they are no longer special exceptions - a hand-written parse for them now
# fails this gate on purpose (the switch is the single parse point).
$SpecialKeys = @(
    'pace_preset', 'difficulty_preset',
    'specialty_output_base', 'specialty_scarcity_factor', 'specialty_price_max',
    'national_trade_max_per_city', 'perf_preset',
    'nation_claim_hotkey'
)

# Sentinel keys that must exist in the generated section (bool / int / float coverage + R5 keys).
# Wave1 1-D removed the treasury/royal-venture keys (9 cases), so the case floor was recalibrated.
# 2026-12-08: 145 scalar cases after the NML merge; the floor is 140 so that losing a handful of
# keys trips the gate while one legitimate removal does not.
$SentinelKeys = @('econ_rework_enabled', 'labor_wage_base', 'monopoly_rate', 'treasury_enabled', 'specialty_enabled')
$CaseFloor = 140

function Get-Violation {
    param([string]$Cb, [string]$Unrest)

    if ($Cb -notmatch 'W3\.1 配置单一来源') { return 'single-source-block-marker-missing' }
    if ($Cb -notmatch 'foreach \(var kvp in group\)') { return 'single-source-loop-missing' }
    if ($Cb -notmatch 'switch \(kvp\.Key\)') { return 'single-source-switch-missing' }

    # Order: the difficulty preset must land before the scalar keys.
    $iPreset = $Cb.IndexOf('ApplyDifficultyPreset(u, ParseInt(dpv.TextVal')
    $iBlock = $Cb.IndexOf('W3.1 配置单一来源')
    if ($iPreset -lt 0) { return 'difficulty-preset-call-missing' }
    if ($iBlock -lt 0) { return 'single-source-block-marker-missing' }
    if ($iPreset -gt $iBlock) { return 'preset-must-be-applied-before-scalar-keys' }

    # Case count and uniqueness.
    $cases = [regex]::Matches($Cb, '(?m)^\s*case "(?<k>[a-z0-9_]+)": u\.(?<f>[A-Za-z0-9_]+) =')
    if ($cases.Count -lt $CaseFloor) { return "scalar-case-count-too-low: $($cases.Count)" }
    $dup = $cases | ForEach-Object { $_.Groups['k'].Value } | Group-Object | Where-Object { $_.Count -gt 1 } | Select-Object -First 1
    if ($dup) { return "duplicate-case-key: $($dup.Name)" }

    # Every case must assign a field that is really declared in UnrestConfig.
    foreach ($m in $cases) {
        $f = $m.Groups['f'].Value
        if (-not [regex]::IsMatch($Unrest, 'public\s+[A-Za-z0-9_<>\.\[\]]+\s+' + [regex]::Escape($f) + '\s*(=|;)')) {
            return "case-field-not-declared: $f"
        }
    }

    # Sentinel keys present.
    foreach ($k in $SentinelKeys) {
        if ($Cb -notmatch ('case "' + [regex]::Escape($k) + '"')) { return "sentinel-case-missing: $k" }
    }

    # Hand-written TryGetValue is only allowed for the special keys.
    # 2026-12-08 two groups: the outer loop owns the name `group`, so the general-group dictionary
    # is now called `gen`. Both prefixes are accepted here; accepting only `group.` would silently
    # disable this check on the new code.
    $hand = [regex]::Matches($Cb, '(?:group|gen)\.TryGetValue\("(?<k>[a-z0-9_]+)"')
    foreach ($m in $hand) {
        $k = $m.Groups['k'].Value
        if ($SpecialKeys -notcontains $k) { return "hand-written-parse-not-allowed: $k" }
    }
    return ''
}

$v = Get-Violation $cb $unrest
if ($v -ne '') { Write-Host "CONFIG_SINGLE_SOURCE_RED: $v"; exit 1 }

$caseCount = ([regex]::Matches($cb, '(?m)^\s*case "[a-z0-9_]+": u\.[A-Za-z0-9_]+ =')).Count
$handCount = ([regex]::Matches($cb, '(?:group|gen)\.TryGetValue\("[a-z0-9_]+"')).Count
Write-Host "CONFIG_SINGLE_SOURCE_GREEN: $caseCount scalar keys collapse into one switch; only $handCount hand-written parse(s) (special keys only); preset before per-key; every case field really declared"

$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$Cb2, [string]$Unrest2)
    $vv = Get-Violation $Cb2 $Unrest2
    if ($vv -eq '') {
        Write-Host "CONFIG_SINGLE_SOURCE_RED: mutation '$Name' did not turn RED"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $vv"
}

Test-Mutation 'block-marker-removed'   ($cb -replace 'W3\.1 配置单一来源', 'removed marker') $unrest
Test-Mutation 'switch-removed'         ($cb -replace 'switch \(kvp\.Key\)', 'switch (kvp.Value)') $unrest
Test-Mutation 'sentinel-case-removed'  ($cb -replace '(?m)^\s*case "labor_wage_base":.*$', '') $unrest
Test-Mutation 'field-renamed-to-ghost' ($cb -replace '(?m)^(\s*case "labor_wage_base": u\.)LaborWageBase', '${1}NoSuchFieldXyz') $unrest
Test-Mutation 'duplicate-case-key'     ($cb -replace '(?m)^(\s*case "treasury_enabled":)', ('                    case "labor_wage_base": u.LaborWageBase = 1f; break;' + "`r`n" + '$1')) $unrest
$mOrder = $cb -replace '(?m)^(\s*)public static void SyncFromModConfig\(\)', ('$1public static void SyncFromModConfig()' + "`r`n" + '$1    // W3.1 配置单一来源 (deliberately moved ahead of the preset to simulate a bad order)')
Test-Mutation 'block-before-preset'    $mOrder $unrest
$mHand = $cb -replace '(?m)^(\s*var u = UnrestConfig\.Instance;)', ('                if (group.TryGetValue("brand_new_key", out var bnk)) u.LaborWageBase = 1f;' + "`r`n" + '$1')
Test-Mutation 'new-hand-written-key'   $mHand $unrest
# Wave1 1-D: royal_venture_share is gone; monopoly_rate plays the same role in this mutation.
Test-Mutation 'case-field-undeclared'  ($cb -replace '(?m)^(\s*case "monopoly_rate": u\.)MonopolyRate', '${1}GhostField') $unrest

Write-Host ("CONFIG_SINGLE_SOURCE_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
