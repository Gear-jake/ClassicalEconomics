param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 【2026-10-16 §6.3/§6.4】城市面板 + 王国面板契约门禁
#
# 保护的行为（删掉任一条都会让"交付"变成空话）：
#   1. 市场只读数据源：MarketBoard 行数上限 24、按需求降序并截断、**一个写调用都没有**、
#      自上而下遍历 Kingdom.cities（禁止从城市反查王国）；
#   2. 本地供需口径复用 LocalMarket 的同一套（SupplyOf / DemandOf），不是自己重写一套；
#   3. 内阁分页：枚举含 City/Kingdom、PageCount=8、PageKeys 两键齐全、SwitchPage 两 case 齐全；
#   4. 城市页与城市侧面板共用同一份文案与口径来源（CityPanelKit）—— 否则两块面板的数字会漂移；
#   5. 城市侧面板：**零 Harmony、零原版窗口类型引用**，只轮询 SelectedMetas.selected_city；
#   6. HUD 默认展开（§6.6）与两个新按钮的接线；
#   7. 6 个语言文件都含本功能新增的全部键（键集一致是硬约束）。
#
# 含变异测试：每条被保护的契约都证明"改坏了会 RED"。
# ─────────────────────────────────────────────────────────────────────────────

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)

$boardPath   = Join-Path $Root 'Core\Market\MarketBoard.cs'
$localPath   = Join-Path $Root 'Core\Market\LocalMarket.cs'
$cabinetPath = Join-Path $Root 'UI\CabinetWindow.cs'
$pagesPath   = Join-Path $Root 'UI\CabinetWindow.Pages.cs'
$kitPath     = Join-Path $Root 'UI\CityPanelKit.cs'
$sidePath    = Join-Path $Root 'UI\CitySidePanel.cs'
$uiPath      = Join-Path $Root 'UI\EconomyUI.cs'
$mainPath    = Join-Path $Root 'EconomyModMain.cs'
$localeDir   = Join-Path $Root 'Locales'

foreach ($p in @($boardPath, $localPath, $cabinetPath, $pagesPath, $kitPath, $sidePath, $uiPath, $mainPath)) {
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) {
        Write-Host "CITY_PANEL_RED: required file not found: $p"
        exit 1
    }
}

function Read-Src([string]$p) { return [System.IO.File]::ReadAllText($p, $utf8) }
function Strip-Comments([string]$s) { return ($s -replace '(?m)//.*$', '') }

# 本功能新增的全部语言键（键集一致是硬约束）
$newKeys = @(
    'cabinet_tab_city','cabinet_tab_kingdom',
    'cabinet_city_none','cabinet_city_hint','cabinet_city_hdr','cabinet_city_owner',
    'cabinet_city_free','cabinet_city_src_selected','cabinet_city_src_capital','cabinet_city_src_pinned',
    'cabinet_city_local','cabinet_city_food','cabinet_city_food_na',
    'cabinet_city_spec','cabinet_city_spec_proc','cabinet_city_spec_input','cabinet_city_spec_none',
    'cabinet_city_market','cabinet_market_hdr','cabinet_market_row','cabinet_market_note','cabinet_market_empty',
    'cabinet_city_control','cabinet_city_tax_wealth','cabinet_city_estates','cabinet_city_estate_row',
    'cabinet_city_unrest','cabinet_city_unrest_none','cabinet_city_unrest_accum','cabinet_city_unrest_active','cabinet_city_unrest_uprising',
    'cabinet_city_open_panel','cabinet_city_panel_note',
    'estate_name_noble','estate_name_soldier','estate_name_burgher','estate_name_commoner',
    'cabinet_kingdom_none','cabinet_kingdom_hdr','cabinet_kingdom_plan','cabinet_kingdom_style',
    'cabinet_kingdom_lawsum','cabinet_kingdom_polsum','cabinet_kingdom_effects','cabinet_kingdom_tiers',
    'cabinet_kingdom_pol_row','cabinet_kingdom_pol_off','cabinet_policy_active_short',
    'cabinet_kingdom_econ','cabinet_kingdom_econ_na','cabinet_kingdom_trend','cabinet_kingdom_board','cabinet_kingdom_note',
    'city_panel_title','city_panel_no_city','city_panel_hint','city_panel_follow_on','city_panel_follow_off',
    'economy_city_panel','economy_city_panel_description','economy_hud_reset','economy_hud_reset_description'
)

function Get-MethodBody([string]$source, [string]$signature) {
    # 取某个方法声明到下一个方法声明之间的正文（用于"这一页真的画了那块"的精准断言）
    $m = [regex]::Match($source, [regex]::Escape($signature) + '(?<body>[\s\S]*?)(?=\n        private |\n        public |\n        protected |\z)')
    if (-not $m.Success) { return '' }
    return $m.Groups['body'].Value
}

function Get-Violation {
    param(
        [string]$Board, [string]$Local, [string]$Cabinet, [string]$Pages,
        [string]$Kit, [string]$Side, [string]$Ui, [string]$Main
    )

    # ── 1) 市场只读数据源 ──
    if ([string]::IsNullOrWhiteSpace($Board)) { return 'market-board-missing' }
    if ($Board -notmatch 'internal const int MaxRows = 24;') { return 'row-cap-must-be-24' }
    if ($Board -notmatch 'DemandCities\.CompareTo') { return 'board-must-sort-by-demand-desc' }
    if ($Board -notmatch 'RemoveRange\(MaxRows') { return 'row-cap-must-truncate' }
    if ($Board -notmatch 'kingdom\.cities') { return 'board-must-enumerate-kingdom-cities' }
    if ($Board -notmatch 'StringComparison\.Ordinal') { return 'specialty-id-compare-must-be-ordinal' }
    if ($Board -notmatch 'ClearWorldReferences') { return 'board-must-release-world-buffers' }

    # 只读：不得出现任何写游戏状态的调用
    $boardCode = Strip-Comments $Board
    if ($boardCode -match '\.takeResource\s*\(|\.addResources\w*\s*\(|CityTreasury\.(Deposit|Withdraw)|Treasury\.(Deposit|Withdraw)|\.set\(') {
        return 'board-must-be-read-only'
    }
    if ($boardCode -match '\bcity\.kingdom|\.getKingdom\(\)') { return 'board-must-not-resolve-kingdom-from-city' }

    # ── 2) 本地供需口径复用（不是自己重写一套） ──
    if ($Local -notmatch 'internal static float SupplyOf\(City city\)') { return 'LocalMarket.SupplyOf-must-be-internal-readonly' }
    if ($Local -notmatch 'internal static float DemandOf\(City city, UnrestConfig cfg\)') { return 'LocalMarket.DemandOf-must-be-internal-readonly' }
    if ($Board -notmatch 'LocalMarket\.SupplyOf\(') { return 'board-must-reuse-LocalMarket-supply' }
    if ($Board -notmatch 'LocalMarket\.DemandOf\(') { return 'board-must-reuse-LocalMarket-demand' }

    # ── 3) 内阁分页 ──
    if ($Cabinet -notmatch 'enum CabinetPage\s*\{[^}]*City\s*,\s*Kingdom\s*\}') { return 'cabinet-enum-must-declare-City-and-Kingdom' }
    if ($Cabinet -notmatch 'private const int PageCount = 8;') { return 'PageCount-must-be-8' }
    if ($Cabinet -notmatch '"cabinet_tab_city"' -or $Cabinet -notmatch '"cabinet_tab_kingdom"') { return 'PageKeys-must-add-both-tab-keys' }
    if ($Cabinet -notmatch 'case CabinetPage\.City:\s*BuildCityPage\(\);') { return 'SwitchPage-must-route-City' }
    if ($Cabinet -notmatch 'case CabinetPage\.Kingdom:\s*BuildKingdomPage\(\);') { return 'SwitchPage-must-route-Kingdom' }

    # ── 4) 两块窗口共用同一份口径与文案 ──
    $cityBody = Get-MethodBody $Pages 'private void BuildCityPage()'
    $kingBody = Get-MethodBody $Pages 'private void BuildKingdomPage()'
    if ($cityBody -eq '') { return 'cabinet-must-implement-BuildCityPage' }
    if ($kingBody -eq '') { return 'cabinet-must-implement-BuildKingdomPage' }
    if ($cityBody -notmatch 'CityPanelKit\.BuildLocalQuote') { return 'city-page-must-render-local-quote-via-kit' }
    if ($cityBody -notmatch 'BuildMarketBoardSection\(') { return 'city-page-must-render-the-market-board' }
    if ($Pages -notmatch 'CityPanelKit\.BuildMarketBoard\(') { return 'market-board-section-must-route-through-the-kit' }
    if ($kingBody -notmatch 'BuildGdpChart\(\)') { return 'kingdom-page-must-render-the-trend-chart' }
    if ($kingBody -notmatch 'BuildRecordSection\(\)') { return 'kingdom-page-must-render-the-records' }
    if ($kingBody -notmatch 'GetPolicyTier') { return 'kingdom-page-must-show-standing-policy-tiers' }
    if ($kingBody -notmatch 'LawEngine\.GetStyle') { return 'kingdom-page-must-show-the-codex-path' }
    if ($kingBody -notmatch 'BuildMarketBoardSection') { return 'kingdom-page-must-show-specialty-distribution' }
    if ($Pages -match '\.GetComponent<LayoutElement>\(\)\.flexibleWidth') { return 'rows-must-null-check-LayoutElement' }
    foreach ($fn in @('BuildLocalQuote','BuildMarketBoard','BuildControlWealth','BuildEstates','BuildUnrest')) {
        if ($Kit -notmatch ('internal static void ' + $fn + '\(')) { return "kit-missing-$fn" }
    }
    if ($Kit -match 'Harmony') { return 'kit-must-not-use-Harmony' }

    # ── 5) 城市侧面板：零补丁、零原版窗口类型、只轮询选中目标 ──
    $sideCode = Strip-Comments $Side
    if ($Side -notmatch 'class CitySidePanel : FloatingWindow') { return 'side-panel-must-derive-FloatingWindow' }
    if ($sideCode -match 'Harmony') { return 'side-panel-must-not-use-Harmony' }
    if ($sideCode -match 'CityWindow|KingdomWindow|StatsWindow') { return 'side-panel-must-not-reference-vanilla-window-types' }
    if ($sideCode -notmatch 'SelectedMetas\.selected_city') { return 'side-panel-must-read-selected-city' }
    if ($sideCode -notmatch 'void Update\(\)') { return 'side-panel-must-poll-in-Update' }
    if ($sideCode -notmatch 'CityPanelKit\.BuildMarketBoard') { return 'side-panel-must-share-the-same-market-board' }
    if ($sideCode -notmatch 'public override void OnWorldUnavailable\(\)') { return 'side-panel-world-exit-must-be-overridden' }
    if ($sideCode -notmatch 'PerfCounters\.AddUiDestroyed') { return 'side-panel-must-account-destroyed-rows' }

    # ── 6) 入口接线 + HUD 默认展开（§6.6） ──
    if ($Ui -notmatch 'CitySidePanel\.Create\(\)') { return 'EconomyUI-must-create-the-side-panel' }
    if ($Ui -notmatch '"economy_city_panel"') { return 'EconomyUI-must-expose-economy_city_panel-button' }
    if ($Ui -notmatch '"economy_hud_reset"') { return 'EconomyUI-must-expose-economy_hud_reset-button' }
    if ($Ui -notmatch 'CitySidePanel\.Instance\?\.OnWorldUnavailable\(\)') { return 'EconomyUI-must-release-the-side-panel-on-world-exit' }
    if ($Main -notmatch 'ShowDefaultExpanded\(\)') { return 'HUD-must-be-shown-by-default-when-the-world-is-ready' }

    return ''
}

$board   = Read-Src $boardPath
$local   = Read-Src $localPath
$cabinet = Read-Src $cabinetPath
$pages   = Read-Src $pagesPath
$kit     = Read-Src $kitPath
$side    = Read-Src $sidePath
$ui      = Read-Src $uiPath
$main    = Read-Src $mainPath

$violation = Get-Violation $board $local $cabinet $pages $kit $side $ui $main
if ($violation -ne '') {
    Write-Host "CITY_PANEL_RED: $violation"
    exit 1
}

# ── 7) 六语言键齐全 ──
$langKeys = @{}
foreach ($loc in @('ch.json', 'en.json', 'zh_tw.json', 'de.json', 'ja.json', 'ru.json')) {
    $lp = Join-Path $localeDir $loc
    if (-not (Test-Path -LiteralPath $lp -PathType Leaf)) { Write-Host "CITY_PANEL_RED: locale file not found: $loc"; exit 1 }
    try { $json = Get-Content -LiteralPath $lp -Raw -Encoding UTF8 | ConvertFrom-Json }
    catch { Write-Host "CITY_PANEL_RED: $loc is not valid JSON: $($_.Exception.Message)"; exit 1 }
    $set = New-Object 'System.Collections.Generic.HashSet[string]'
    foreach ($pr in $json.PSObject.Properties) { [void]$set.Add($pr.Name) }
    $langKeys[$loc] = $set
}
$missingTotal = 0
foreach ($loc in @('ch.json', 'en.json', 'zh_tw.json', 'de.json', 'ja.json', 'ru.json')) {
    foreach ($k in $newKeys) {
        if (-not $langKeys[$loc].Contains($k)) {
            Write-Host "CITY_PANEL_RED: $loc missing key '$k'"
            $missingTotal++
        }
    }
}
if ($missingTotal -gt 0) {
    Write-Host "CITY_PANEL_RED: $missingTotal locale key(s) missing"
    exit 1
}

Write-Host ("CITY_PANEL_GREEN: 只读市场数据源 + 8 页内阁（含城市/王国）+ 共用文案来源 + 零补丁侧面板 + {0} 键 × 6 语言齐全" -f $newKeys.Count)

# ───────────────────────────── 变异测试开始 ─────────────────────────────
function Test-Mutation {
    param([string]$Name, [string]$B, [string]$L, [string]$C, [string]$P, [string]$K, [string]$S, [string]$U, [string]$M)
    $v = Get-Violation $B $L $C $P $K $S $U $M
    if ($v -eq '') {
        Write-Host "CITY_PANEL_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

Test-Mutation 'row-cap-raised' ($board -replace 'MaxRows = 24;', 'MaxRows = 240;') $local $cabinet $pages $kit $side $ui $main
Test-Mutation 'sort-by-supply' ($board -replace 'DemandCities\.CompareTo', 'SupplyCities.CompareTo') $local $cabinet $pages $kit $side $ui $main
Test-Mutation 'board-not-read-only' ($board -replace 'int gold = 0;', 'city.takeResource("gold", 1); int gold = 0;') $local $cabinet $pages $kit $side $ui $main
Test-Mutation 'board-resolves-kingdom-from-city' ($board -replace 'GameHelpers\.GetKingdomOfCity\(city\)', 'city.kingdom') $local $cabinet $pages $kit $side $ui $main
Test-Mutation 'board-reimplements-supply' ($board -replace 'LocalMarket\.SupplyOf\(city\)', 'city.countFoodTotal()') $local $cabinet $pages $kit $side $ui $main
Test-Mutation 'nowhere-routes-city-page' $board $local ($cabinet -replace 'case CabinetPage\.City:\s*BuildCityPage\(\);', '') $pages $kit $side $ui $main
Test-Mutation 'tab-key-removed' $board $local ($cabinet -replace '"cabinet_tab_city", ', '') $pages $kit $side $ui $main
Test-Mutation 'pagecount-stale' $board $local ($cabinet -replace 'PageCount = 8;', 'PageCount = 6;') $pages $kit $side $ui $main
Test-Mutation 'city-page-inlines-its-own-market' $board $local $cabinet ($pages -replace 'CityPanelKit\.BuildMarketBoard\(', 'MarketBoard.KingdomBoard(garrisonRows,') $kit $side $ui $main
Test-Mutation 'city-page-copies-local-quote' $board $local $cabinet ($pages -replace 'CityPanelKit\.BuildLocalQuote', 'LocalQuoteCopy') $kit $side $ui $main
Test-Mutation 'kingdom-page-drops-records' $board $local $cabinet ($pages -replace '            BuildRecordSection\(\);\r\n', '') $kit $side $ui $main
Test-Mutation 'kingdom-page-drops-policy-tiers' $board $local $cabinet ($pages -replace 'NationEngine\.GetPolicyTier\(', 'NationEnginePolicyTierInline(') $kit $side $ui $main
Test-Mutation 'kit-loses-estates' $board $local $cabinet $pages ($kit -replace 'internal static void BuildEstates\(', 'internal static void BuildEstatesRenamed(') $side $ui $main
Test-Mutation 'side-panel-gains-harmony' $board $local $cabinet $pages $kit ($side -replace 'private void BuildFollowToggle', 'private void BuildFollowToggleHarmony') $ui $main
Test-Mutation 'side-panel-stops-reading-selection' $board $local $cabinet $pages $kit ($side -replace 'SelectedMetas\.selected_city', 'SomeOtherCache.selected_city') $ui $main
Test-Mutation 'side-panel-not-created' $board $local $cabinet $pages $kit $side ($ui -replace 'CitySidePanel\.Create\(\);', '') $main
Test-Mutation 'hud-stays-hidden' $board $local $cabinet $pages $kit $side $ui ($main -replace 'ShowDefaultExpanded\(\)', 'NoSuchCall()')

Write-Host 'CITY_PANEL_OK: green anchors + 17 mutations RED'
exit 0
