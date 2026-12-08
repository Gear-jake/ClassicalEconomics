param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# -----------------------------------------------------------------------------
# Gate: optional map army name plate (user 2026-10-20: army name + troop count must be
# optional and default ON).
#
# This gate owns only the toggle. The Transpiler/Prefix rendering contract still belongs to
# tools\Test-ArmyMapLabel.ps1 (it asserts property-exists + goes-through-UiPrefs).
#
# Locked invariants (each backed by a mutation that really turns RED):
#  1) Default ON: the UiPrefs field is `= true` AND the DTO initialiser is `= true`.
#     Newtonsoft does not assign missing JSON keys, so an old ui_prefs.json (4 keys) lands on
#     the DTO initialiser; a false initialiser silently flips the default to OFF.
#  2) Read/write pair: Load() must assign `ArmyMapLabel = dto.ArmyMapLabel;`, Save() must write
#     it back (this file has missed each side once before: ControlMapOn).
#  3) The toggle is a property: the getter reads UiPrefs and the setter persists immediately,
#     so a click takes effect both ways and survives a restart.
#  4) No install-time gating in the Transpiler: Harmony installs once, so gating there would
#     keep names hidden forever on the saved-off -> launch -> turn-on path.
#  5) Both runtime gates stay: IsOnPrefix (off => vanilla developer-mode gate applies) and
#     ArmyLabel (off => plain numbers only).
#  6) The settings window exposes it (the optional entry the user asked for): 6 locale keys,
#     each carrying a {0} placeholder.
#  7) 2026-12-08 rule reversal: it MUST now live in the NML config. Every setting was merged into
#     NML, so the old `army_map_label must never be a config item` rule is void; the new
#     assertion is `if it is listed, it must be really wired` (Id in economy_advanced + callback).
#
# Hard lesson (hit twice in this repo): keep the UTF-8 BOM after editing a .ps1
# (tools\Fix-Ps1Bom.ps1; tools\Test-Ps1Bom.ps1 guards it). Without a BOM PowerShell 5.1
# decodes the file as ANSI, the tail byte of a CJK comment swallows the next newline, and the
# assertion on the following line becomes part of the comment - the mutation then becomes a
# silent no-op ("mutation did not turn RED"). Comments are English for the same reason.
# -----------------------------------------------------------------------------
$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false, $true)

function Read-T([string]$rel) {
    $p = Join-Path $Root $rel
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { return $null }
    return [System.IO.File]::ReadAllText($p, $utf8)
}

$prefs = Read-T 'Services\UiPrefs.cs'
$reg   = Read-T 'Core\Military\ArmyRegistry.cs'
$patch = Read-T 'Core\Patches\PatchArmyLabel.cs'
$annual = Read-T 'Core\Treasury\AnnualEconomy.cs'
$set   = Read-T 'UI\SettingsWindow.cs'
$cfg   = Read-T 'default_config.json'

foreach ($pair in @(@('Services\UiPrefs.cs', $prefs), @('Core\Military\ArmyRegistry.cs', $reg),
                    @('Core\Patches\PatchArmyLabel.cs', $patch), @('UI\SettingsWindow.cs', $set),
                    @('default_config.json', $cfg))) {
    if ([string]::IsNullOrWhiteSpace($pair[1])) { Write-Host "TOGGLE_RED: missing $($pair[0])"; exit 1 }
}

$LangFiles = @('ch.json', 'zh_tw.json', 'en.json', 'ja.json', 'ru.json', 'de.json')
$langs = @{}
foreach ($lf in $LangFiles) { $langs[$lf] = Read-T ('Locales\' + $lf) }

function Strip-Comments([string]$s) {
    if ([string]::IsNullOrEmpty($s)) { return '' }
    $t = [regex]::Replace($s, '(?s)/\*.*?\*/', '')
    $t = [regex]::Replace($t, '(?m)//.*$', '')
    return $t
}

function Get-Violation {
    param([string]$Prefs, [string]$Reg, [string]$Patch, [string]$Set, [string]$Cfg, [hashtable]$Langs)

    # 1) default on
    if ($Prefs -notmatch 'internal static bool ArmyMapLabel = true;') { return 'pref-default-must-be-true' }
    if ($Prefs -notmatch 'public bool ArmyMapLabel \{ get; set; \} = true;') { return 'dto-default-must-be-true' }

    # 2) read/write pair
    if ($Prefs -notmatch 'ArmyMapLabel = dto\.ArmyMapLabel;') { return 'load-must-read-the-key' }
    if ($Prefs -notmatch 'ArmyMapLabel = ArmyMapLabel,') { return 'save-must-write-the-key' }

    # 3) the toggle is a property: getter reads UiPrefs, setter persists
    if ($Reg -notmatch 'internal static bool MapLabelEnabled\s*\{') { return 'toggle-must-be-a-property' }
    # The getter must REALLY return the pref: matching 'UiPrefs.ArmyMapLabel' alone is not enough
    # because the setter contains the same text, so `return true` in the getter would slip through
    # (that is exactly how this hole was found). Pin the return statement itself.
    if ($Reg -notmatch 'return EconomyMod\.Services\.UiPrefs\.ArmyMapLabel;') { return 'toggle-getter-must-return-the-pref' }
    if ($Reg -notmatch 'EconomyMod\.Services\.UiPrefs\.ArmyMapLabel = value;') { return 'toggle-setter-must-write-the-pref' }
    if ($Reg -notmatch 'UiPrefs\.Save\(\)') { return 'toggle-must-persist-on-set' }
    if ($Reg -notmatch 'internal static bool MapLabelActive\(\) => MapLabelEnabled && Enabled\(\);') { return 'map-label-active-must-combine-toggle-and-gate' }

    # 4) no install-time gating in the Transpiler (Harmony installs once)
    if ($Patch -match 'if \(!Core\.Military\.ArmyRegistry\.MapLabelActive\(\)\) return list;') { return 'transpiler-must-not-gate-at-install-time' }

    # 5) both runtime gates must stay (IsOnPrefix + ArmyLabel)
    $gateCount = ([regex]::Matches($Patch, 'if \(!Core\.Military\.ArmyRegistry\.MapLabelActive\(\)\)')).Count
    if ($gateCount -lt 2) { return ('runtime-gates-must-stay:' + $gateCount) }

    # 6) settings window exposure + 6 locales
    # Pin the quoted key: a bare substring would let "settings_armylabel_typo" pass (that is how
    # the settings-row mutation slipped through once).
    if ($Set -notmatch '"settings_armylabel"') { return 'settings-window-must-expose-the-toggle' }
    if ($Set -notmatch 'Core\.Military\.ArmyRegistry\.MapLabelEnabled = !Core\.Military\.ArmyRegistry\.MapLabelEnabled;') { return 'settings-window-toggle-must-flip-the-property' }
    foreach ($lf in @('ch.json', 'zh_tw.json', 'en.json', 'ja.json', 'ru.json', 'de.json')) {
        $body = $Langs[$lf]
        if ([string]::IsNullOrWhiteSpace($body)) { return ('locale-missing:' + $lf) }
        if ($body -notmatch '"settings_armylabel"\s*:\s*"[^"]*\{0\}') { return ('locale-key-missing-or-no-placeholder:' + $lf) }
    }

    # 7) 2026-12-08 rule reversal: army_map_label MUST be in the NML economy_advanced group.
    #    The old `settings surface <= 10 items / army label must not be in NML` rule was replaced
    #    by the user request to merge every setting into NML. The new criterion is not `do not add`
    #    but `if you add it, it must be wired`: Id inside the advanced group + matching callback.
    if ($Cfg -notmatch '"Id"\s*:\s*"army_map_label"') { return 'advanced-group-must-expose-army_map_label' }
    if ($Cfg -notmatch '"Callback"\s*:\s*"EconomyConfigCallbacks:OnArmyMapLabelChanged"') { return 'army-map-label-callback-must-be-OnArmyMapLabelChanged' }

    # 2026-10-26: ArmyLabel runs per army per frame, so it must be cached per army (two string
    # allocations per frame with many armies during a big uprising otherwise).
    if ($Patch -notmatch '_labelCache\.TryGetValue\(key, out hit\)') { return 'label-must-be-cached-per-army' }
    if ($Patch -notmatch 'hit\.Count == n && hit\.Name == name') { return 'label-cache-must-invalidate-on-count-or-name' }
    if ($Patch -notmatch 'internal const int LabelCacheMax = 512;') { return 'label-cache-must-be-bounded' }
    if ($Patch -notmatch 'internal static void ClearWorldReferences\(\)') { return 'label-cache-must-be-clearable' }
    if ($Annual -notmatch 'PatchArmyLabel\.ClearWorldReferences\(\);') { return 'label-cache-must-be-cleared-on-world-exit' }
    return ''
}

$v = Get-Violation (Strip-Comments $prefs) (Strip-Comments $reg) (Strip-Comments $patch) (Strip-Comments $set) $cfg $langs
if ($v -ne '') { Write-Host "TOGGLE_RED: $v"; exit 1 }
Write-Host 'ARMY_LABEL_TOGGLE_GREEN: optional map army name plate, default ON (DTO initialiser true so an old file without the key is still ON) + read/write pair + property persists on set + no install-time Transpiler gate (both directions live) + two runtime gates + settings window and 6 locale entries + wired into the NML economy_advanced group (the old do-not-add rule is void)'

$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$Prefs2, [string]$Reg2, [string]$Patch2, [string]$Set2, [string]$Cfg2, [hashtable]$Langs2)
    $vv = Get-Violation (Strip-Comments $Prefs2) (Strip-Comments $Reg2) (Strip-Comments $Patch2) (Strip-Comments $Set2) $Cfg2 $Langs2
    if ($vv -eq '') {
        Write-Host "TOGGLE_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $vv"
}

$langsNoKey = @{}
foreach ($lf in $LangFiles) { $langsNoKey[$lf] = ($langs[$lf] -replace '"settings_armylabel"\s*:[^\r\n]*', '') }

# An old file without the key falls back to the DTO initialiser: an initialiser of false means
# `default off`, which contradicts the user requirement.
Test-Mutation -Name 'dto-default-dropped' -Prefs2 ($prefs.Replace('public bool ArmyMapLabel { get; set; } = true;', 'public bool ArmyMapLabel { get; set; }')) -Reg2 $reg -Patch2 $patch -Set2 $set -Cfg2 $cfg -Langs2 $langs
Test-Mutation -Name 'field-default-false' -Prefs2 ($prefs.Replace('internal static bool ArmyMapLabel = true;', 'internal static bool ArmyMapLabel = false;')) -Reg2 $reg -Patch2 $patch -Set2 $set -Cfg2 $cfg -Langs2 $langs
Test-Mutation -Name 'load-does-not-read' -Prefs2 ($prefs.Replace('ArmyMapLabel = dto.ArmyMapLabel;', '')) -Reg2 $reg -Patch2 $patch -Set2 $set -Cfg2 $cfg -Langs2 $langs
Test-Mutation -Name 'save-does-not-write' -Prefs2 ($prefs.Replace('ArmyMapLabel = ArmyMapLabel,', '')) -Reg2 $reg -Patch2 $patch -Set2 $set -Cfg2 $cfg -Langs2 $langs
Test-Mutation -Name 'getter-ignores-pref' -Prefs2 $prefs -Reg2 ($reg.Replace('return EconomyMod.Services.UiPrefs.ArmyMapLabel;', 'return true;')) -Patch2 $patch -Set2 $set -Cfg2 $cfg -Langs2 $langs
Test-Mutation -Name 'setter-does-not-save' -Prefs2 $prefs -Reg2 ($reg.Replace('EconomyMod.Services.UiPrefs.Save();', '')) -Patch2 $patch -Set2 $set -Cfg2 $cfg -Langs2 $langs
Test-Mutation -Name 'install-time-gate-back' -Prefs2 $prefs -Reg2 $reg -Patch2 ($patch.Replace('MethodInfo toStr = typeof(int).GetMethod("ToString", Type.EmptyTypes);', 'if (!Core.Military.ArmyRegistry.MapLabelActive()) return list; MethodInfo toStr = typeof(int).GetMethod("ToString", Type.EmptyTypes);')) -Set2 $set -Cfg2 $cfg -Langs2 $langs
Test-Mutation -Name 'runtime-gate-dropped' -Prefs2 $prefs -Reg2 $reg -Patch2 ($patch.Replace('if (!Core.Military.ArmyRegistry.MapLabelActive()) return true;', 'if (false) return true;')) -Set2 $set -Cfg2 $cfg -Langs2 $langs
Test-Mutation -Name 'settings-row-missing' -Prefs2 $prefs -Reg2 $reg -Patch2 $patch -Set2 ($set.Replace('settings_armylabel', 'settings_armylabel_typo')) -Cfg2 $cfg -Langs2 $langs
Test-Mutation -Name 'locale-key-missing' -Prefs2 $prefs -Reg2 $reg -Patch2 $patch -Set2 $set -Cfg2 $cfg -Langs2 $langsNoKey
Test-Mutation -Name 'army-map-label-item-removed' -Prefs2 $prefs -Reg2 $reg -Patch2 $patch -Set2 $set -Cfg2 ($cfg -replace '"Id":\s*"army_map_label"', '"Id": "army_map_label_gone"') -Langs2 $langs

Test-Mutation -Name 'label-cache-dropped' -Prefs2 $prefs -Reg2 $reg -Patch2 ($patch.Replace('_labelCache.TryGetValue(key, out hit)', 'false')) -Set2 $set -Cfg2 $cfg -Langs2 $langs
Test-Mutation -Name 'label-cache-not-invalidated' -Prefs2 $prefs -Reg2 $reg -Patch2 ($patch.Replace('hit.Count == n && hit.Name == name', 'hit.Count == n')) -Set2 $set -Cfg2 $cfg -Langs2 $langs
Test-Mutation -Name 'label-cache-unbounded' -Prefs2 $prefs -Reg2 $reg -Patch2 ($patch.Replace('internal const int LabelCacheMax = 512;', 'internal const int LabelCacheMaxX = 512;')) -Set2 $set -Cfg2 $cfg -Langs2 $langs
Test-Mutation -Name 'label-cache-not-clearable' -Prefs2 $prefs -Reg2 $reg -Patch2 ($patch.Replace('internal static void ClearWorldReferences()', 'internal static void ClearWorldReferencesX()')) -Set2 $set -Cfg2 $cfg -Langs2 $langs
Write-Host ("ARMY_LABEL_TOGGLE_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
