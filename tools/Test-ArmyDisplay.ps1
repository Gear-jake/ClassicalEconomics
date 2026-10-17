param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 【军队：数量 + 名称】2026-10-18
#
# 需求原话（两轮）：
#   ① 「可以加一下经济新生的军队显示数字和军队名（城市+军）吗」
#   ② 纠正：「我说的不是军队编号，而是像 0.22dlc 那样显示军队**数量和名称**」
#   ⇒ 面板要显示 **兵力数量**（不是"第 N 军"的编号）+ **军队名 = 城市名 + 军**。
#
# 契约：
#   A. 命名（唯一写路径）：军队名 → `<城市名>军`（无城退化 `<王国名>军`），
#      置 `data.custom_name = true`（原版 generateName 见之即返回），幂等。
#   B. 数量（只读）：`StrengthOf = countMelee() + countRange()`；面板按"名字 + 数量"显示。
#      **禁止**再出现编号（`_ordinal` / `OrdinalOf` / "第 N 军"文案）。
#   C. 门控 `EconReworkEnabled && NationPlayEnabled`；关掉 ⇒ 一个写调用都不做。
#   D. 面板：城市面板「驻军」= `名字 · N 人` + `近战 a · 远程 b` + 队长；
#      王国面板 = `军队 N 支 · 共 M 人：名字（x 人） · …`。面板只读。
#   E. 六语言：数量占位符必须在文案里（`{1}`），王国行要有 3 个占位符。
# ─────────────────────────────────────────────────────────────────────────────

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)

function Read-T([string]$rel) {
    $p = Join-Path $Root $rel
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { return $null }
    return [System.IO.File]::ReadAllText($p, $utf8)
}

$reg = Read-T 'Core\Military\ArmyRegistry.cs'
$annual = Read-T 'Core\Treasury\AnnualEconomy.cs'
$kit = Read-T 'UI\CityPanelKit.cs'
$cityPanel = Read-T 'UI\CitySidePanel.cs'
$kingPanel = Read-T 'UI\KingdomSidePanel.cs'
$nationSave = Read-T 'Core\NationSave.cs'
foreach ($pair in @(@('ArmyRegistry.cs', $reg), @('AnnualEconomy.cs', $annual), @('CityPanelKit.cs', $kit),
                    @('CitySidePanel.cs', $cityPanel), @('KingdomSidePanel.cs', $kingPanel), @('NationSave.cs', $nationSave))) {
    if ([string]::IsNullOrWhiteSpace($pair[1])) { Write-Host "ARMY_RED: missing $($pair[0])"; exit 1 }
}

$LangFiles = @('ch.json', 'zh_tw.json', 'en.json', 'ja.json', 'ru.json', 'de.json')
$langs = @{}
foreach ($lf in $LangFiles) { $langs[$lf] = Read-T ('Locales\' + $lf) }

function Strip-Comments([string]$s) {
    $s = [regex]::Replace($s, '(?s)/\*.*?\*/', '')
    return ($s -replace '(?m)//.*$', '')
}

function Get-LocValue([string]$Body, [string]$Key) {
    $m = [regex]::Match($Body, '"' + [regex]::Escape($Key) + '"\s*:\s*"([^"]*)"')
    if (-not $m.Success) { return $null }
    return $m.Groups[1].Value
}

function Get-Violation {
    param([string]$Reg, [string]$Annual, [string]$Kit, [string]$CityPanel, [string]$KingPanel, [string]$NationSave, [hashtable]$Langs)

    # ── C. 门控 ──
    if ($Reg -notmatch '(?s)internal static bool Enabled\(\)\s*\{[^}]*EconReworkEnabled[^}]*NationPlayEnabled') {
        return 'army-feature-must-be-gated-by-econ+nationplay'
    }
    if ($Reg -notmatch 'if \(!Enabled\(\)\) return 0;') { return 'runyear-must-bail-when-disabled' }

    # ── A. 命名 ──
    if ($Reg -notmatch 'internal static string DesiredName\(Army a, string suffix\)') { return 'desired-name-missing' }
    if ($Reg -notmatch 'return cn \+ suffix;') { return 'name-must-be-city-plus-suffix' }
    if ($Reg -notmatch 'return kn \+ suffix;') { return 'name-must-fall-back-to-kingdom' }
    if ($Reg -notmatch 'a\.setName\(want\);') { return 'rename-call-missing' }
    if ($Reg -notmatch 'a\.data\.custom_name = true;') { return 'custom-name-must-be-locked' }
    if ($Reg -notmatch 'if \(string\.Equals\(a\.data\.name, want, StringComparison\.Ordinal\)\) continue;') {
        return 'rename-must-be-idempotent'
    }

    # ── B. 数量：必须存在，且**不许**再有编号 ──
    if ($Reg -notmatch '(?s)internal static int StrengthOf\(Army a\)\s*\{(?:(?!internal static).){0,500}?countMelee\(\)(?:(?!internal static).){0,300}?countRange\(\)') {
        return 'strength-must-be-melee-plus-range'
    }
    if ($Reg -match '_ordinal|OrdinalOf') { return 'army-must-not-display-an-ordinal' }
    if ($Reg -match '第\s*\{0\}\s*军') { return 'army-must-not-display-an-ordinal' }
    if ($Kit -match 'OrdinalOf') { return 'panel-must-not-display-an-ordinal' }

    # ── 列表过滤 + 清缓存 + 只读纪律 ──
    if ($Reg -notmatch 'if \(a\.data\.id_city != cityId\) continue;') { return 'city-filter-missing' }
    if ($Reg -notmatch 'if \(a\.data\.id_kingdom != kingdomId\) continue;') { return 'kingdom-filter-missing' }
    if ($Reg -notmatch '(?s)internal static void ClearWorldReferences\(\)\s*\{[^}]*_buffer\.Clear\(\)') {
        return 'army-caches-must-be-cleared'
    }
    foreach ($m in [regex]::Matches($Reg, '\.set\(|\.add\(|addMoney|\.set\w+\(')) {
        if ($m.Value -ne '.setName(') { return "army-registry-must-only-write-names: $($m.Value)" }
    }

    # ── D. 年度阶段 + 面板（数量必须进面板） ──
    if ($Annual -notmatch 'Core\.Military\.ArmyRegistry\.RunYear\(\)') { return 'annual-pipeline-must-run-army-stage' }
    if ($Annual -notmatch 'PerfCounters\.EndSub\("ArmyNaming"') { return 'army-stage-must-be-timed' }
    if ($Annual -notmatch 'Core\.Military\.ArmyRegistry\.ClearWorldReferences\(\);') { return 'reset-must-clear-army-caches' }
    if ($NationSave -notmatch 'Core\.Military\.ArmyRegistry\.RunYear\(\)') { return 'world-ready-must-name-armies-immediately' }
    if ($Kit -notmatch 'internal static void BuildArmies\(City city, PanelText into\)') { return 'city-panel-army-builder-missing' }
    if ($Kit -notmatch 'internal static void BuildKingdomArmies\(long kingdomId, PanelText into\)') { return 'kingdom-army-builder-missing' }
    if ($Kit -notmatch 'Core\.Military\.ArmyRegistry\.CollectCity\(city\.data\.id, _armies\)') { return 'city-builder-must-collect-city-armies' }
    if ($Kit -notmatch 'Core\.Military\.ArmyRegistry\.CollectKingdom\(kingdomId, _armies\)') { return 'kingdom-builder-must-collect-kingdom-armies' }
    if ($Kit -notmatch 'UIHelpers\.Lf\("panel_army_row_fmt", label,\s*Core\.Military\.ArmyRegistry\.StrengthOf\(a\)\)') {
        return 'city-panel-must-show-troop-count'
    }
    if ($Kit -notmatch 'UIHelpers\.Lf\("panel_army_detail_fmt"') { return 'city-panel-must-show-melee-range-detail' }
    if ($Kit -notmatch '(?s)int totalTroops = 0;\s*for[^}]*totalTroops \+= Core\.Military\.ArmyRegistry\.StrengthOf') {
        return 'kingdom-line-must-sum-troops'
    }
    if ($Kit -notmatch 'UIHelpers\.Lf\("kingdom_army_fmt", _armies\.Count, totalTroops') { return 'kingdom-line-must-print-armies-and-troops' }
    if ($Kit -notmatch 'UIHelpers\.Lf\("army_label_fmt"') { return 'kingdom-roster-must-use-name-count-format' }
    if ($CityPanel -notmatch 'CityPanelKit\.BuildArmies\(city, _panelText\)') { return 'city-panel-not-wired' }
    if ($KingPanel -notmatch 'CityPanelKit\.BuildKingdomArmies\(kid, _panelText\)') { return 'kingdom-panel-not-wired' }
    foreach ($fn in @('BuildArmies', 'BuildKingdomArmies')) {
        $i = $Kit.IndexOf("internal static void $fn(")
        if ($i -lt 0) { return "$fn-missing" }
        $seg = $Kit.Substring($i, [Math]::Min(2200, $Kit.Length - $i))
        if ($seg -match 'setName\(|custom_name\s*=|\.data\.set\(') { return "$fn-must-be-read-only" }
    }

    # ── E. 六语言：数量占位符必须在文案里 ──
    foreach ($lf in $LangFiles) {
        $body = $Langs[$lf]
        if ([string]::IsNullOrWhiteSpace($body)) { return "locale-missing: $lf" }
        foreach ($k in @('army_suffix', 'army_unnamed', 'panel_army_head', 'panel_army_none',
                         'panel_army_row_fmt', 'panel_army_detail_fmt', 'panel_army_captain_fmt',
                         'kingdom_army_fmt', 'kingdom_army_none', 'army_label_fmt')) {
            if ($null -eq (Get-LocValue $body $k)) { return "locale-key-missing: $lf/$k" }
        }
        $row = Get-LocValue $body 'panel_army_row_fmt'
        if ($row -notmatch '\{1\}') { return "locale-row-must-include-count: $lf" }
        $kl = Get-LocValue $body 'kingdom_army_fmt'
        if ($kl -notmatch '\{0\}' -or $kl -notmatch '\{1\}' -or $kl -notmatch '\{2\}') { return "locale-kingdom-line-must-have-3-placeholders: $lf" }
        $rl = Get-LocValue $body 'army_label_fmt'
        if ($rl -notmatch '\{0\}' -or $rl -notmatch '\{1\}') { return "locale-roster-must-have-name-and-count: $lf" }
        $dt = Get-LocValue $body 'panel_army_detail_fmt'
        if ($dt -notmatch '\{0\}' -or $dt -notmatch '\{1\}') { return "locale-detail-must-have-two-placeholders: $lf" }
    }
    return ''
}

$v = Get-Violation (Strip-Comments $reg) (Strip-Comments $annual) (Strip-Comments $kit) (Strip-Comments $cityPanel) (Strip-Comments $kingPanel) (Strip-Comments $nationSave) $langs
if ($v -ne '') { Write-Host "ARMY_RED: $v"; exit 1 }
Write-Host 'ARMY_GREEN: 显示"数量 + 名称"（StrengthOf = 近战+远程；无编号）+ 命名（城市名+军，custom_name 锁定，幂等）+ 门控（经济总开关+国家经营）+ 年度/读档两处生效 + 城市/王国面板只读 + 六语言数量占位符齐备'

$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$Reg2, [string]$Annual2, [string]$Kit2, [string]$CityPanel2, [string]$KingPanel2, [string]$NationSave2, [hashtable]$Langs2)
    $vv = Get-Violation (Strip-Comments $Reg2) (Strip-Comments $Annual2) (Strip-Comments $Kit2) (Strip-Comments $CityPanel2) (Strip-Comments $KingPanel2) (Strip-Comments $NationSave2) $Langs2
    if ($vv -eq '') {
        Write-Host "ARMY_RED: mutation '$Name' did not turn RED"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $vv"
}

$langsNoRow = @{}
foreach ($lf in $LangFiles) { $langsNoRow[$lf] = ($langs[$lf] -replace '"panel_army_row_fmt"\s*:\s*"[^"]*"', '"panel_army_row_fmt":  "{0} 支"') }

Test-Mutation -Name 'gate-dropped' -Reg2 ($reg -replace 'c\.EconReworkEnabled && c\.NationPlayEnabled', 'true') `
    -Annual2 $annual -Kit2 $kit -CityPanel2 $cityPanel -KingPanel2 $kingPanel -NationSave2 $nationSave -Langs2 $langs
Test-Mutation -Name 'idempotence-dropped' -Reg2 ($reg -replace 'if \(string\.Equals\(a\.data\.name, want, StringComparison\.Ordinal\)\) continue;', '') `
    -Annual2 $annual -Kit2 $kit -CityPanel2 $cityPanel -KingPanel2 $kingPanel -NationSave2 $nationSave -Langs2 $langs
Test-Mutation -Name 'custom-name-unlocked' -Reg2 ($reg -replace 'a\.data\.custom_name = true;', '') `
    -Annual2 $annual -Kit2 $kit -CityPanel2 $cityPanel -KingPanel2 $kingPanel -NationSave2 $nationSave -Langs2 $langs
Test-Mutation -Name 'strength-dropped' -Reg2 ($reg -replace 'try \{ melee = a\.countMelee\(\); \} catch \(Exception\) \{ \}', '') `
    -Annual2 $annual -Kit2 $kit -CityPanel2 $cityPanel -KingPanel2 $kingPanel -NationSave2 $nationSave -Langs2 $langs
Test-Mutation -Name 'ordinal-display-back' -Reg2 ($reg -replace 'internal static string LabelOf\(Army a\)', "internal static int OrdinalOf(Army a) { return 1; }`r`n        internal static string LabelOf(Army a)") `
    -Annual2 $annual -Kit2 $kit -CityPanel2 $cityPanel -KingPanel2 $kingPanel -NationSave2 $nationSave -Langs2 $langs
Test-Mutation -Name 'panel-count-dropped' -Reg2 $reg -Annual2 $annual `
    -Kit2 ($kit -replace 'UIHelpers\.Lf\("panel_army_row_fmt", label,\s*Core\.Military\.ArmyRegistry\.StrengthOf\(a\)\)', 'UIHelpers.Lf("panel_army_row_fmt", label, 0)') `
    -CityPanel2 $cityPanel -KingPanel2 $kingPanel -NationSave2 $nationSave -Langs2 $langs
Test-Mutation -Name 'kingdom-total-dropped' -Reg2 $reg -Annual2 $annual `
    -Kit2 ($kit -replace 'UIHelpers\.Lf\("kingdom_army_fmt", _armies\.Count, totalTroops', 'UIHelpers.Lf("kingdom_army_fmt", _armies.Count, 0') `
    -CityPanel2 $cityPanel -KingPanel2 $kingPanel -NationSave2 $nationSave -Langs2 $langs
Test-Mutation -Name 'annual-stage-dropped' -Reg2 $reg -Annual2 ($annual -replace 'Core\.Military\.ArmyRegistry\.RunYear\(\)', '') `
    -Kit2 $kit -CityPanel2 $cityPanel -KingPanel2 $kingPanel -NationSave2 $nationSave -Langs2 $langs
Test-Mutation -Name 'panel-write-added' -Reg2 $reg -Annual2 $annual `
    -Kit2 ($kit -replace '(?s)(internal static void BuildArmies\(City city, PanelText into\)\s*\{)', '${1} city.data.set("x", 1);') `
    -CityPanel2 $cityPanel -KingPanel2 $kingPanel -NationSave2 $nationSave -Langs2 $langs
Test-Mutation -Name 'kingdom-line-unwired' -Reg2 $reg -Annual2 $annual -Kit2 $kit -CityPanel2 $cityPanel `
    -KingPanel2 ($kingPanel -replace 'CityPanelKit\.BuildKingdomArmies\(kid, _panelText\);', '') -NationSave2 $nationSave -Langs2 $langs
Test-Mutation -Name 'world-ready-stage-dropped' -Reg2 $reg -Annual2 $annual -Kit2 $kit -CityPanel2 $cityPanel -KingPanel2 $kingPanel `
    -NationSave2 ($nationSave -replace 'Core\.Military\.ArmyRegistry\.RunYear\(\)', '') -Langs2 $langs
Test-Mutation -Name 'locale-count-placeholder-removed' -Reg2 $reg -Annual2 $annual -Kit2 $kit -CityPanel2 $cityPanel -KingPanel2 $kingPanel `
    -NationSave2 $nationSave -Langs2 $langsNoRow

Write-Host ("ARMY_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
