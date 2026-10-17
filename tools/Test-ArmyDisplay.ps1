param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 【军队编号与命名】2026-10-18（用户需求）
#
# 需求原话：「可以加一下经济新生的军队显示数字和军队名（城市+军）吗」
#   ⇒ 军队要有**编号**（第 N 军）和**军队名 = 城市名 + 军**。
#
# 实现契约：
#   A. 命名（唯一的写路径）：`ArmyRegistry.RunYear()` 把军队名改成 `<城市名>军`
#      （无城退化为 `<王国名>军`），并置 `data.custom_name = true` —— 原版
#      `Army.generateName` 见到 custom_name 就提前返回，名字不会被原版再覆盖。
#      **幂等**：名字已相同就不写。
#   B. 编号（纯只读）：同王国内按创建顺序（`data.id` 升序）编号，只用于本模组面板。
#   C. 门控：`EconReworkEnabled && NationPlayEnabled`；关掉 ⇒ 一个写调用都不做。
#   D. 面板：城市面板加"驻军"段落（编号 + 军名 + 近战/远程 + 队长）；
#      王国面板加一行"军队 N 支：…"。**面板只读**（写只发生在年度阶段里）。
#   E. 六语言都要有这 9 个键。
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

$ArmyKeys = @('army_suffix', 'army_unnamed', 'army_label_fmt', 'panel_army_head', 'panel_army_none',
              'panel_army_row_fmt', 'panel_army_captain_fmt', 'kingdom_army_fmt', 'kingdom_army_none')
$LangFiles = @('ch.json', 'zh_tw.json', 'en.json', 'ja.json', 'ru.json', 'de.json')

function Strip-Comments([string]$s) {
    $s = [regex]::Replace($s, '(?s)/\*.*?\*/', '')
    return ($s -replace '(?m)//.*$', '')
}

function Get-Violation {
    param([string]$Reg, [string]$Annual, [string]$Kit, [string]$CityPanel, [string]$KingPanel, [string]$NationSave, [hashtable]$Langs)

    # ── C. 门控 ──
    if ($Reg -notmatch '(?s)internal static bool Enabled\(\)\s*\{[^}]*EconReworkEnabled[^}]*NationPlayEnabled') {
        return 'army-feature-must-be-gated-by-econ+nationplay'
    }
    if ($Reg -notmatch 'if \(!Enabled\(\)\) return 0;') { return 'runyear-must-bail-when-disabled' }

    # ── B. 编号：按王国分组 + 按创建顺序 ──
    if ($Reg -notmatch 'group\.Sort\(CompareByCreation\)') { return 'ordinal-must-sort-by-creation-order' }
    if ($Reg -notmatch '_ordinal\[a\.data\.id\] = i \+ 1;') { return 'ordinal-assignment-missing' }
    if ($Reg -notmatch '(?s)CompareByCreation\(Army x, Army y\)\s*\{[^}]*x\.data\.id') { return 'creation-compare-must-use-data-id' }

    # ── A. 命名：城市名 + 后缀，回退王国名；custom_name 锁定；幂等 ──
    if ($Reg -notmatch 'internal static string DesiredName\(Army a, string suffix\)') { return 'desired-name-missing' }
    if ($Reg -notmatch 'return cn \+ suffix;') { return 'name-must-be-city-plus-suffix' }
    if ($Reg -notmatch 'return kn \+ suffix;') { return 'name-must-fall-back-to-kingdom' }
    if ($Reg -notmatch 'a\.setName\(want\);') { return 'rename-call-missing' }
    if ($Reg -notmatch 'a\.data\.custom_name = true;') { return 'custom-name-must-be-locked' }
    if ($Reg -notmatch 'if \(string\.Equals\(a\.data\.name, want, StringComparison\.Ordinal\)\) continue;') {
        return 'rename-must-be-idempotent'
    }

    # ── 列表：按 id_city / id_kingdom 过滤 ──
    if ($Reg -notmatch 'if \(a\.data\.id_city != cityId\) continue;') { return 'city-filter-missing' }
    if ($Reg -notmatch 'if \(a\.data\.id_kingdom != kingdomId\) continue;') { return 'kingdom-filter-missing' }
    if ($Reg -notmatch '(?s)internal static void ClearWorldReferences\(\)\s*\{[^}]*_ordinal\.Clear\(\)') {
        return 'army-caches-must-be-cleared'
    }
    # 只读纪律：ArmyRegistry 里不许出现其它写调用
    $writes = [regex]::Matches($Reg, '\.set\(|\.add\(|addMoney|\.set\w+\(')
    foreach ($m in $writes) {
        $v = $m.Value
        if ($v -ne '.setName(') { return "army-registry-must-only-write-names: $v" }
    }

    # ── D. 年度阶段 + 面板 ──
    if ($Annual -notmatch 'Core\.Military\.ArmyRegistry\.RunYear\(\)') { return 'annual-pipeline-must-run-army-stage' }
    if ($Annual -notmatch 'PerfCounters\.EndSub\("ArmyNaming"') { return 'army-stage-must-be-timed' }
    if ($Annual -notmatch 'Core\.Military\.ArmyRegistry\.ClearWorldReferences\(\);') { return 'reset-must-clear-army-caches' }
    if ($NationSave -notmatch 'Core\.Military\.ArmyRegistry\.RunYear\(\)') { return 'world-ready-must-name-armies-immediately' }
    if ($Kit -notmatch 'internal static void BuildArmies\(City city, PanelText into\)') { return 'city-panel-army-builder-missing' }
    if ($Kit -notmatch 'internal static void BuildKingdomArmies\(long kingdomId, PanelText into\)') { return 'kingdom-army-builder-missing' }
    if ($Kit -notmatch 'Core\.Military\.ArmyRegistry\.CollectCity\(city\.data\.id, _armies\)') { return 'city-builder-must-collect-city-armies' }
    if ($Kit -notmatch 'Core\.Military\.ArmyRegistry\.CollectKingdom\(kingdomId, _armies\)') { return 'kingdom-builder-must-collect-kingdom-armies' }
    if ($Kit -notmatch 'UIHelpers\.L\("panel_army_head"\)') { return 'city-panel-head-key-missing' }
    if ($Kit -notmatch 'UIHelpers\.Lf\("panel_army_row_fmt"') { return 'city-panel-row-key-missing' }
    if ($Kit -notmatch 'UIHelpers\.Lf\("kingdom_army_fmt"') { return 'kingdom-panel-line-key-missing' }
    if ($CityPanel -notmatch 'CityPanelKit\.BuildArmies\(city, _panelText\)') { return 'city-panel-not-wired' }
    if ($KingPanel -notmatch 'CityPanelKit\.BuildKingdomArmies\(kid, _panelText\)') { return 'kingdom-panel-not-wired' }
    # 面板只读：两个 builder 体内不许有写调用
    foreach ($fn in @('BuildArmies', 'BuildKingdomArmies')) {
        $i = $Kit.IndexOf("internal static void $fn(")
        if ($i -lt 0) { return "$fn-missing" }
        $seg = $Kit.Substring($i, [Math]::Min(2000, $Kit.Length - $i))
        if ($seg -match 'setName\(|custom_name\s*=|\.data\.set\(') { return "$fn-must-be-read-only" }
    }

    # ── E. 六语言 ──
    foreach ($k in $ArmyKeys) {
        foreach ($lf in $LangFiles) {
            $body = $Langs[$lf]
            if ($null -eq $body) { return "locale-missing: $lf" }
            if ($body -notmatch ('"' + [regex]::Escape($k) + '"\s*:')) { return "locale-key-missing: $lf/$k" }
        }
    }
    return ''
}

$langs = @{}
foreach ($lf in $LangFiles) { $langs[$lf] = Read-T ('Locales\' + $lf) }

$v = Get-Violation (Strip-Comments $reg) (Strip-Comments $annual) (Strip-Comments $kit) (Strip-Comments $cityPanel) (Strip-Comments $kingPanel) (Strip-Comments $nationSave) $langs
if ($v -ne '') { Write-Host "ARMY_RED: $v"; exit 1 }
Write-Host 'ARMY_GREEN: 编号（王国内按创建顺序）+ 命名（城市名+军，custom_name 锁定，幂等）+ 门控（经济总开关+国家经营）+ 年度阶段计时 + 城市/王国面板只读挂载 + 六语言 9 键'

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

$langsNoKey = @{}
foreach ($lf in $LangFiles) { $langsNoKey[$lf] = ($langs[$lf] -replace '"panel_army_head"\s*:[^\r\n]*,?', '') }

Test-Mutation -Name 'gate-dropped' -Reg2 ($reg -replace 'c\.EconReworkEnabled && c\.NationPlayEnabled', 'true') `
    -Annual2 $annual -Kit2 $kit -CityPanel2 $cityPanel -KingPanel2 $kingPanel -NationSave2 $nationSave -Langs2 $langs
Test-Mutation -Name 'idempotence-dropped' -Reg2 ($reg -replace 'if \(string\.Equals\(a\.data\.name, want, StringComparison\.Ordinal\)\) continue;', '') `
    -Annual2 $annual -Kit2 $kit -CityPanel2 $cityPanel -KingPanel2 $kingPanel -NationSave2 $nationSave -Langs2 $langs
Test-Mutation -Name 'custom-name-unlocked' -Reg2 ($reg -replace 'a\.data\.custom_name = true;', '') `
    -Annual2 $annual -Kit2 $kit -CityPanel2 $cityPanel -KingPanel2 $kingPanel -NationSave2 $nationSave -Langs2 $langs
Test-Mutation -Name 'ordinal-sort-dropped' -Reg2 ($reg -replace 'group\.Sort\(CompareByCreation\);', '') `
    -Annual2 $annual -Kit2 $kit -CityPanel2 $cityPanel -KingPanel2 $kingPanel -NationSave2 $nationSave -Langs2 $langs
Test-Mutation -Name 'city-filter-dropped' -Reg2 ($reg -replace 'if \(a\.data\.id_city != cityId\) continue;', '') `
    -Annual2 $annual -Kit2 $kit -CityPanel2 $cityPanel -KingPanel2 $kingPanel -NationSave2 $nationSave -Langs2 $langs
Test-Mutation -Name 'annual-stage-dropped' -Reg2 $reg -Annual2 ($annual -replace 'Core\.Military\.ArmyRegistry\.RunYear\(\)', '') `
    -Kit2 $kit -CityPanel2 $cityPanel -KingPanel2 $kingPanel -NationSave2 $nationSave -Langs2 $langs
Test-Mutation -Name 'panel-write-added' -Reg2 $reg -Annual2 $annual `
    -Kit2 ($kit -replace '(?s)(internal static void BuildArmies\(City city, PanelText into\)\s*\{)', '${1} city.data.set("x", 1);') `
    -CityPanel2 $cityPanel -KingPanel2 $kingPanel -NationSave2 $nationSave -Langs2 $langs
Test-Mutation -Name 'kingdom-line-unwired' -Reg2 $reg -Annual2 $annual -Kit2 $kit -CityPanel2 $cityPanel `
    -KingPanel2 ($kingPanel -replace 'CityPanelKit\.BuildKingdomArmies\(kid, _panelText\);', '') -NationSave2 $nationSave -Langs2 $langs
Test-Mutation -Name 'world-ready-stage-dropped' -Reg2 $reg -Annual2 $annual -Kit2 $kit -CityPanel2 $cityPanel -KingPanel2 $kingPanel `
    -NationSave2 ($nationSave -replace 'Core\.Military\.ArmyRegistry\.RunYear\(\)', '') -Langs2 $langs
Test-Mutation -Name 'locale-key-removed' -Reg2 $reg -Annual2 $annual -Kit2 $kit -CityPanel2 $cityPanel -KingPanel2 $kingPanel `
    -NationSave2 $nationSave -Langs2 $langsNoKey

Write-Host ("ARMY_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
