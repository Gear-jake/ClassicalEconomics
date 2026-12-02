param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 【2026-10-16 改版】城市面板 / 王国面板契约门禁（v2：跟随原版窗口出现）
#
# 用户要求（2026-10-16）：
#   · 城市面板 —— **打开原版城市窗口时自动出现**（不是另外打开一个入口）；
#   · 王国面板 —— **打开原版国家面板时自动出现**（不并入内阁）。
#
# 保护的行为（删掉任一条都会让"交付"变成空话）：
#   1. 市场只读数据源：行数上限 24、按需求降序并截断、一个写调用都没有、自上而下遍历 Kingdom.cities；
#   2. 本地供需口径复用 LocalMarket 的同一套（SupplyOf / DemandOf），不是自己重写一套；
#   3. 内阁**回到 6 页**：城市/王国两块面板不得再挂进内阁（用户明确否决"并入内阁"）；
#   4. 触发源 = 原版自带的只读查询口 ScrollWindow.isCurrentWindow("city"/"kingdom")
#      （零补丁、零原版窗口类型引用），且**只查询、不驱动**；
#   5. 两块面板与内阁共用同一份文案与口径来源（CityPanelKit）—— 否则数字会漂移；
#   6. 自动出现 + 关窗自动收起 + 工具栏总开关（ToggleAuto）、世界退出释放；
#   7. HUD 默认展开（§6.6）；
#   8. 6 个语言文件都含本功能用到的全部键（键集一致是硬约束）。
#
# 含变异测试：每条被保护的契约都证明"改坏了会 RED"。
# ─────────────────────────────────────────────────────────────────────────────

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)

$paths = @{
    Board   = Join-Path $Root 'Core\Market\MarketBoard.cs'
    Local   = Join-Path $Root 'Core\Market\LocalMarket.cs'
    Cabinet = Join-Path $Root 'UI\CabinetWindow.cs'
    Pages   = Join-Path $Root 'UI\CabinetWindow.Pages.cs'
    Kit     = Join-Path $Root 'UI\CityPanelKit.cs'
    Table   = Join-Path $Root 'UI\TableKit.cs'
    City    = Join-Path $Root 'UI\CitySidePanel.cs'
    King    = Join-Path $Root 'UI\KingdomSidePanel.cs'
    Probe   = Join-Path $Root 'UI\VanillaWindowProbe.cs'
    Ui      = Join-Path $Root 'UI\EconomyUI.cs'
    Main    = Join-Path $Root 'EconomyModMain.cs'
    Side    = Join-Path $Root 'UI\SideBar.cs'   # 【W6.2】面板/开关入口的所在地
}
$localeDir = Join-Path $Root 'Locales'

foreach ($k in $paths.Keys) {
    if (-not (Test-Path -LiteralPath $paths[$k] -PathType Leaf)) {
        Write-Host "CITY_PANEL_RED: required file not found: $($paths[$k])"
        exit 1
    }
}

function Strip-Comments([string]$s) {
    $s = [regex]::Replace($s, '(?s)/\*.*?\*/', '')
    return ($s -replace '(?m)//.*$', '')
}

# 本功能用到的全部语言键（键集一致是硬约束）
$usedKeys = @(
    'cabinet_city_hdr','cabinet_city_owner','cabinet_city_free',
    'cabinet_city_local','cabinet_city_food','cabinet_city_food_na',
    'cabinet_city_spec','cabinet_city_spec_proc','cabinet_city_spec_input','cabinet_city_spec_none',
    'cabinet_city_market','cabinet_market_hdr','cabinet_market_row','cabinet_market_note','cabinet_market_empty',
    'cabinet_city_control','cabinet_city_tax_wealth','cabinet_city_estates','cabinet_city_estate_row',
    'cabinet_city_unrest','cabinet_city_unrest_none','cabinet_city_unrest_accum','cabinet_city_unrest_active','cabinet_city_unrest_uprising',
    'estate_name_noble','estate_name_soldier','estate_name_burgher','estate_name_commoner',
    'cabinet_treasury','cabinet_flow','col_kingdom',
    'cabinet_kingdom_hdr','cabinet_kingdom_plan',   # 【W3-A】cabinet_kingdom_style（国性格调）随法典删除
    'cabinet_kingdom_tiers',
    'cabinet_kingdom_pol_row','cabinet_kingdom_pol_off','cabinet_policy_active_short',
    'cabinet_kingdom_econ','cabinet_kingdom_econ_na','cabinet_kingdom_trend','cabinet_kingdom_board','cabinet_kingdom_note',
    'cabinet_gdp_chart_short','cabinet_no_records','cabinet_record_row','cabinet_record_open',
    'city_panel_title','city_panel_no_city','city_panel_hint','city_panel_auto_hint','city_panel_src_vanilla',
    'kingdom_panel_title','kingdom_panel_no_kingdom','kingdom_panel_hint','kingdom_panel_auto_hint',
    'sidebar_city_panel','sidebar_city_panel_desc',
    'sidebar_kingdom_panel','sidebar_kingdom_panel_desc',
    'sidebar_reset','sidebar_reset_desc'
)

function Get-Violation {
    param([hashtable]$F)

    $Board = $F.Board; $Local = $F.Local; $Cabinet = $F.Cabinet; $Pages = $F.Pages
    $Kit = $F.Kit; $City = $F.City; $King = $F.King; $Probe = $F.Probe; $Ui = $F.Ui; $Main = $F.Main

    # ── 1) 市场只读数据源 ──
    if ([string]::IsNullOrWhiteSpace($Board)) { return 'market-board-missing' }
    if ($Board -notmatch 'internal const int MaxRows = 24;') { return 'row-cap-must-be-24' }
    if ($Board -notmatch 'DemandCities\.CompareTo') { return 'board-must-sort-by-demand-desc' }
    if ($Board -notmatch 'RemoveRange\(MaxRows') { return 'row-cap-must-truncate' }
    if ($Board -notmatch 'kingdom\.cities') { return 'board-must-enumerate-kingdom-cities' }
    if ($Board -notmatch 'StringComparison\.Ordinal') { return 'specialty-id-compare-must-be-ordinal' }
    if ($Board -notmatch 'ClearWorldReferences') { return 'board-must-release-world-buffers' }
    $boardCode = Strip-Comments $Board
    if ($boardCode -match '\.takeResource\s*\(|\.addResources\w*\s*\(|CityTreasury\.(Deposit|Withdraw)|Treasury\.(Deposit|Withdraw)|\.set\(') {
        return 'board-must-be-read-only'
    }
    if ($boardCode -match '\bcity\.kingdom|\.getKingdom\(\)') { return 'board-must-not-resolve-kingdom-from-city' }

    # ── 2) 本地供需口径复用 ──
    if ($Local -notmatch 'internal static float SupplyOf\(City city\)') { return 'LocalMarket.SupplyOf-must-be-internal-readonly' }
    if ($Local -notmatch 'internal static float DemandOf\(City city, UnrestConfig cfg\)') { return 'LocalMarket.DemandOf-must-be-internal-readonly' }
    if ($Board -notmatch 'LocalMarket\.SupplyOf\(') { return 'board-must-reuse-LocalMarket-supply' }
    if ($Board -notmatch 'LocalMarket\.DemandOf\(') { return 'board-must-reuse-LocalMarket-demand' }

    # ── 3) 内阁 7 页（第 7 页是「经济线」= R5 展示页）：**城市/王国仍不得并入内阁** ──
    # 【Wave6 · 2026-11-15】页签 5 → 6（新增「时代」页）
    # 【2026-12-01 换锚点】tab 版内阁已停用（CabinetWindow.Create 已注释、界面换成 CabinetV6Window 信息栏），
    # 「内阁 = 6 页」这条契约改按 CabinetPage 枚举成员数判定（加页/并页都必须红）。
    $pageEnum = [regex]::Match($Cabinet, 'enum CabinetPage\s*\{([^}]*)\}')
    if (-not $pageEnum.Success) { return 'cabinet-PageCount-must-be-6' }
    $pageCount = @($pageEnum.Groups[1].Value -split ',' | Where-Object { $_.Trim() -ne '' }).Count
    if ($pageCount -ne 6) { return 'cabinet-PageCount-must-be-6' }
    if ($Cabinet -match 'enum CabinetPage\s*\{[^}]*\bCity\b') { return 'cabinet-enum-must-not-declare-City' }
    if ($Cabinet -match 'enum CabinetPage\s*\{[^}]*\bKingdom\b') { return 'cabinet-enum-must-not-declare-Kingdom' }
    if ($Cabinet -match '"cabinet_tab_city"|"cabinet_tab_kingdom"') { return 'cabinet-PageKeys-must-not-include-city-or-kingdom' }
    if ($Cabinet -match 'BuildCityPage|BuildKingdomPage') { return 'cabinet-SwitchPage-must-not-route-city-or-kingdom' }
    if ($Pages -match 'BuildCityPage|BuildKingdomPage|ResolveCityTarget|BuildCitySidePanelEntry|BuildMarketBoardSection') {
        return 'cabinet-pages-must-not-implement-the-city-or-kingdom-page'
    }
    # 【2026-10-18 实机 bug】内阁每页的内容必须挂**当前页容器** CurPage：挂到共用的滚动根
    # _content.transform 上的物体既不会被 DoRefreshNow 清掉、也不随切页隐藏 ⇒ 每次重建多留一份
    # （用户看到的就是「两份法典效果」）。
    if ($Pages -match 'TableKit\.Create\(_content\.transform') { return 'cabinet-must-not-parent-content-to-the-shared-root' }
    # 【W3-A】原来用「法典效果表」验「内容挂当前页」；表随法典删除 ⇒ 改为直接验 CurPage.transform 的用法。
    if ($Pages -notmatch 'CurPage\.transform') { return 'cabinet-content-must-parent-to-the-current-page' }
    if ($Cabinet -notmatch 'keep\.Contains\(child\.name\)') { return 'cabinet-must-sweep-stray-content-children' }

    # ── 4) 触发源：原版自带只读查询口，只查询不驱动 ──
    if ($Probe -notmatch 'internal const string IdCity = "city";') { return 'probe-must-pin-the-vanilla-city-window-id' }
    if ($Probe -notmatch 'internal const string IdKingdom = "kingdom";') { return 'probe-must-pin-the-vanilla-kingdom-window-id' }
    if ($Probe -notmatch 'IsCityWindowOpen') { return 'probe-must-expose-IsCityWindowOpen' }
    if ($Probe -notmatch 'IsKingdomWindowOpen') { return 'probe-must-expose-IsKingdomWindowOpen' }
    $probeCode = Strip-Comments $Probe
    if ($probeCode -match 'Harmony') { return 'probe-must-not-use-Harmony' }
    if (([regex]::Matches($probeCode, 'ScrollWindow\s*\.\s*isCurrentWindow')).Count -lt 2) { return 'probe-must-query-both-window-ids' }
    foreach ($m in [regex]::Matches($probeCode, '\bScrollWindow\s*\.\s*([A-Za-z_][A-Za-z0-9_]*)')) {
        $member = $m.Groups[1].Value
        if ($member -ne 'isCurrentWindow' -and $member -ne 'isWindowActive') { return "probe-may-only-query-ScrollWindow-got-$member" }
    }

    # ── 5) 两块侧面板：零补丁、零原版窗口类型、自动跟随、共用口径 ──
    $cityCode = Strip-Comments $City
    $kingCode = Strip-Comments $King
    if ($City -notmatch 'class CitySidePanel : FloatingWindow') { return 'city-panel-must-derive-FloatingWindow' }
    if ($King -notmatch 'class KingdomSidePanel : FloatingWindow') { return 'kingdom-panel-must-derive-FloatingWindow' }
    foreach ($pair in @(@('城市', $cityCode, 'IsCityWindowOpen', 'SelectedMetas\.selected_city', 'CityPanelKit\.FillMarketRows'),
                        @('王国', $kingCode, 'IsKingdomWindowOpen', 'SelectedMetas\.selected_kingdom', 'CityPanelKit\.BuildKingdomPlan'))) {
        $who = $pair[0]; $code = $pair[1]
        if ($code -match 'Harmony') { return "$who-panel-must-not-use-Harmony" }
        if ($code -match '\bCityWindow\b|\bKingdomWindow\b|\bStatsWindow\b') { return "$who-panel-must-not-reference-vanilla-window-types" }
        if ($code -notmatch $pair[2]) { return "$who-panel-must-trigger-on-the-vanilla-window" }
        if ($code -notmatch $pair[3]) { return "$who-panel-must-read-the-selected-target" }
        if ($code -notmatch $pair[4]) { return "$who-panel-must-share-the-kit-numbers" }
        if ($code -notmatch 'void Update\(\)') { return "$who-panel-must-poll-in-Update" }
        if ($code -notmatch 'public override void OnWorldUnavailable\(\)') { return "$who-panel-world-exit-must-be-overridden" }
        if ($code -notmatch 'ClearContent\(\);') { return "$who-panel-must-release-its-rows-on-refresh" }
        if ($code -notmatch 'ToggleAuto') { return "$who-panel-must-expose-the-auto-switch" }
        if ($code -notmatch '_visible\)[\s\S]{0,60}?Hide\(\);') { return "$who-panel-must-hide-when-the-vanilla-window-closes" }
    }
    if ($kingCode -notmatch 'CityPanelKit\.CreateGdpTrendCard') { return 'kingdom-panel-must-render-the-trend-chart' }
    foreach ($fn in @('BuildLocalQuote','FillMarketRows','BuildControlWealth','BuildEstates','BuildUnrest',
                      'BuildKingdomSummary','BuildKingdomPlan','BuildRecords','CreateGdpTrendCard')) {
        if ($Kit -notmatch ('internal static (void|GameObject|int) ' + $fn + '\(')) { return "kit-missing-$fn" }
    }
    if ((Strip-Comments $Kit) -match 'Harmony') { return 'kit-must-not-use-Harmony' }

    # ── 6) 入口接线 + HUD 默认展开（§6.6） ──
    if ($Ui -notmatch 'CitySidePanel\.Create\(\)') { return 'EconomyUI-must-create-the-city-panel' }
    if ($Ui -notmatch 'KingdomSidePanel\.Create\(\)') { return 'EconomyUI-must-create-the-kingdom-panel' }
    # 【W6.2 · 2026-10-18】开关按钮从 tab 搬到右侧侧栏（用户：tab 只留权能和模组设置）。
    # 契约不变：必须存在「城市面板总开关」，且它绑定 CitySidePanel 的 AutoMode。
    $side = $F['Side']
    if ($side -notmatch 'Id = "citypanel"') { return 'sidebar-must-expose-city-panel-switch' }
    # 【Wave2 · 2-B】常驻开关的 Fire 改成多行 lambda（要顺便落盘 UiPrefs），
# 故锚点拆成两条：确实调用 ToggleAuto + IsOn 仍绑 AutoMode。契约不变，只是不再是单行字面量。
if ($side -notmatch 'CitySidePanel\.ToggleAuto\(\)' -or $side -notmatch 'IsOn = \(\) => CitySidePanel\.AutoMode') { return 'city-panel-switch-must-bind-AutoMode' }
    # 【2026-12-01 换锚点】用户 2026-11-29 拍板删除「王国面板」开关（原版窗口自己会出现）；条目保留但退役，
    # 契约不变：它必须显式隐身，且状态读真实来源（原版王国窗口）。
    if ($side -notmatch 'Id = "kingdompanel_disabled"') { return 'sidebar-must-expose-kingdom-panel-switch' }
    if ($side -notmatch 'Visible = \(\) => false') { return 'kingdom-panel-switch-must-stay-retired' }
    if ($side -notmatch 'IsOn = \(\) => ScrollWindow\.isCurrentWindow\("kingdom"\)') { return 'kingdom-panel-switch-must-bind-AutoMode' }
    # 【W6.2 · 2026-10-18】重置布局也搬进侧栏（系统组）。
    if ($side -notmatch 'Id = "reset"') { return 'sidebar-must-expose-hud-reset' }
    if ($side -notmatch 'Fire = \(\) => EconomyHUD\.Instance\?\.ResetLayout\(\)') { return 'hud-reset-entry-must-reset-the-layout' }
    if ($side -notmatch 'CitySidePanel\.ToggleAuto\(\)') { return 'sidebar-switch-must-drive-the-city-panel-auto-switch' }
    if ($side -notmatch 'UiPrefs\.KingdomPanelAuto != KingdomSidePanel\.AutoMode') { return 'sidebar-switch-must-drive-the-kingdom-panel-auto-switch' }
    if ($Ui -notmatch 'CitySidePanel\.Instance\?\.OnWorldUnavailable\(\)') { return 'EconomyUI-must-release-the-city-panel-on-world-exit' }
    if ($Ui -notmatch 'KingdomSidePanel\.Instance\?\.OnWorldUnavailable\(\)') { return 'EconomyUI-must-release-the-kingdom-panel-on-world-exit' }
    # ── 5.5) 【2026-10-16 表格化】市场表必须是**真表格**，不许再拼「｜」 ──
    # 实机问题：比例字体下 `商品｜需求城｜库存` 拼一行，列永远对不齐（用户截图已证）。
    $table = $F.Table   # 必须走参数（变异会换掉它），不能用脚本级 $files
    foreach ($who in @('city', 'kingdom')) {
        if ($who -eq 'city'  -and $cityCode -notmatch 'TableKit\.Create\(') { return 'city-panel-must-render-a-real-table' }
        if ($who -eq 'kingdom' -and $kingCode -notmatch 'TableKit\.Create\(') { return 'kingdom-panel-must-render-a-real-table' }
    }
    if ($cityCode -notmatch 'CityPanelKit\.MarketColumnsCache') { return 'city-panel-must-use-the-shared-column-spec' }
    if ($kingCode -notmatch 'CityPanelKit\.MarketColumnsCache') { return 'kingdom-panel-must-use-the-shared-column-spec' }
    # 【W3-A 2026-11-12】王国面板的法典效果表随法典系统删除（EffectColumnsCache 已无消费者）。
    if ($cityCode -notmatch 'CityPanelKit\.MarketRowTint') { return 'city-panel-must-keep-the-meet-rate-tint' }
    # 表格构件本身：列宽按权重分、数值列右对齐、表头 + 斑马纹、最后一列吃掉取整误差
    if ($table -notmatch 'Mathf\.Round\(avail \* pCols\[i\]\.Weight\)') { return 'table-must-distribute-width-by-weight' }
    if ($table -notmatch 'avail - used') { return 'table-last-column-must-absorb-rounding' }
    if ($table -notmatch 'pCols\[i\]\.Right \? TextAnchor\.MiddleRight : TextAnchor\.MiddleLeft') { return 'table-must-right-align-numeric-columns' }
    if ($table -notmatch 'pHeader \? HeaderBg :') { return 'table-must-paint-a-header-row' }
    if ($table -notmatch '\(i % 2\) == 1') { return 'table-must-have-zebra-rows' }
    if ($table -notmatch 'PerfCounters\.AddUiCreated') { return 'table-must-count-its-ui-objects' }
    # 全 UI 目录：不许再有「｜」拼行的伪表格
    if ($uiAll -match 'string\.Join\("｜"') { return 'no-pipe-joined-fake-tables-allowed' }
    if ($Main -notmatch 'ShowDefaultExpanded\(\)') { return 'HUD-must-be-shown-by-default-when-the-world-is-ready' }

    return ''
}

$files = @{}
foreach ($k in $paths.Keys) { $files[$k] = [System.IO.File]::ReadAllText($paths[$k], $utf8) }

# 全部 UI 源码（用于"不许再有 ｜ 拼行的伪表格"这条全局检查）
$uiAll = ''
foreach ($f in (Get-ChildItem (Join-Path $Root 'UI') -Filter '*.cs' -File)) {
    $uiAll += [System.IO.File]::ReadAllText($f.FullName, $utf8) + "`n"
}
function Get-PipeTableViolation([string]$ui) {
    if ($ui -match 'string\.Join\("｜"') { return 'no-pipe-joined-fake-tables-allowed' }
    return ''
}

$violation = Get-Violation $files
if ($violation -ne '') {
    Write-Host "CITY_PANEL_RED: $violation"
    exit 1
}

# ── 7) 六语言键齐全 ──
$langs = @('ch.json', 'en.json', 'zh_tw.json', 'de.json', 'ja.json', 'ru.json')
$langKeys = @{}
foreach ($loc in $langs) {
    $lp = Join-Path $localeDir $loc
    if (-not (Test-Path -LiteralPath $lp -PathType Leaf)) { Write-Host "CITY_PANEL_RED: locale file not found: $loc"; exit 1 }
    try { $json = Get-Content -LiteralPath $lp -Raw -Encoding UTF8 | ConvertFrom-Json }
    catch { Write-Host "CITY_PANEL_RED: $loc is not valid JSON: $($_.Exception.Message)"; exit 1 }
    $set = New-Object 'System.Collections.Generic.HashSet[string]'
    foreach ($pr in $json.PSObject.Properties) { [void]$set.Add($pr.Name) }
    $langKeys[$loc] = $set
}
$missingTotal = 0
foreach ($loc in $langs) {
    foreach ($k in $usedKeys) {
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

Write-Host ("CITY_PANEL_GREEN: 只读市场源 + 内阁回到 6 页 + 两块面板跟随原版窗口（只读查询 ScrollWindow）+ 共用口径 + {0} 键 × 6 语言齐全" -f $usedKeys.Count)

# ───────────────────────────── 变异测试开始 ─────────────────────────────
$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [hashtable]$F)
    $v = Get-Violation $F
    if ($v -eq '') {
        Write-Host "CITY_PANEL_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

function Mut([hashtable]$Base, [string]$Key, [string]$From, [string]$To) {
    $c = $Base.Clone()
    $c[$Key] = $c[$Key] -replace $From, $To
    return $c
}

Test-Mutation 'row-cap-raised'             (Mut $files 'Board' 'MaxRows = 24;' 'MaxRows = 240;')
Test-Mutation 'sort-by-supply'             (Mut $files 'Board' 'DemandCities\.CompareTo' 'SupplyCities.CompareTo')
Test-Mutation 'board-not-read-only'        (Mut $files 'Board' 'int gold = 0;' 'city.takeResource("gold", 1); int gold = 0;')
Test-Mutation 'board-resolves-kingdom-from-city' (Mut $files 'Board' 'GameHelpers\.GetKingdomOfCity\(city\)' 'city.kingdom')
Test-Mutation 'board-reimplements-supply'  (Mut $files 'Board' 'LocalMarket\.SupplyOf\(city\)' 'city.countFoodTotal()')
Test-Mutation 'cabinet-page-count-drifts'  (Mut $files 'Cabinet' 'EconomyLine, Tech \}' 'EconomyLine, Tech, Extra }')
Test-Mutation 'cabinet-enum-regains-city'  (Mut $files 'Cabinet' 'enum CabinetPage { Finance = 0, Policy, Decree, Diplomacy, EconomyLine, Tech }' 'enum CabinetPage { Finance = 0, Policy, Decree, Diplomacy, EconomyLine, Tech, City, Kingdom }')
Test-Mutation 'cabinet-tab-key-restored'   (Mut $files 'Cabinet' '"cabinet_tab_economyline" }' '"cabinet_tab_economyline", "cabinet_tab_city" }')
Test-Mutation 'cabinet-routes-city-again'   (Mut $files 'Cabinet' 'case CabinetPage.EconomyLine: BuildEconomyLinePage\(\); break;' 'case CabinetPage.City: BuildCityPage(); break;')
Test-Mutation 'cabinet-pages-reimplement-city' (Mut $files 'Pages' 'private void BuildClaimSection()' 'private void BuildCityPage() { } private void BuildClaimSection()')
Test-Mutation 'probe-loses-city-id'        (Mut $files 'Probe' 'IdCity = "city"' 'IdCity = "town"')
Test-Mutation 'probe-loses-kingdom-id'     (Mut $files 'Probe' 'IdKingdom = "kingdom"' 'IdKingdom = "nation"')
Test-Mutation 'probe-drives-the-window'    (Mut $files 'Probe' 'ScrollWindow\.isCurrentWindow\(IdCity\)' 'ScrollWindow.showWindow(IdCity)')
Test-Mutation 'probe-gains-harmony'        (Mut $files 'Probe' 'internal static class VanillaWindowProbe' 'internal static class VanillaWindowProbeHarmony')
Test-Mutation 'city-panel-ignores-the-window' (Mut $files 'City' 'VanillaWindowProbe\.IsCityWindowOpen\(\)' 'true')
Test-Mutation 'city-panel-stops-reading-selection' (Mut $files 'City' 'SelectedMetas\.selected_city' 'SomeCache.selected_city')
Test-Mutation 'city-panel-never-hides'     (Mut $files 'City' '_visible\)[\s\S]{0,60}?Hide\(\);' 'false) Hide();')
Test-Mutation 'city-panel-gains-harmony'   (Mut $files 'City' 'private void SyncToVanillaWindow' 'private void SyncToVanillaWindowHarmony')
Test-Mutation 'city-panel-references-vanilla-window-type' (Mut $files 'City' 'var sel = SelectedMetas\.selected_city;' 'CityWindow probe_ = null; var sel = SelectedMetas.selected_city;')
Test-Mutation 'city-panel-inlines-its-own-board' (Mut $files 'City' 'CityPanelKit\.FillMarketRows' 'LocalBoardCopy')
Test-Mutation 'kingdom-panel-ignores-the-window' (Mut $files 'King' 'VanillaWindowProbe\.IsKingdomWindowOpen\(\)' 'true')
Test-Mutation 'kingdom-panel-drops-legacy-window-id' (Mut $files 'King' 'SelectedMetas\.selected_kingdom' 'SomeCache.selected_kingdom')
Test-Mutation 'kingdom-panel-drops-the-plan' (Mut $files 'King' 'CityPanelKit\.BuildKingdomPlan' 'PlanInline')
Test-Mutation 'kingdom-panel-drops-the-trend' (Mut $files 'King' 'CityPanelKit\.CreateGdpTrendCard' 'ChartInline')
Test-Mutation 'kingdom-panel-never-hides'  (Mut $files 'King' '_visible\)[\s\S]{0,60}?Hide\(\);' 'false) Hide();')
Test-Mutation 'kingdom-panel-gains-harmony' (Mut $files 'King' 'private void SyncToVanillaWindow' 'private void SyncToVanillaWindowHarmony')
Test-Mutation 'kit-loses-estates'          (Mut $files 'Kit' 'internal static void BuildEstates\(' 'internal static void BuildEstatesRenamed(')
Test-Mutation 'kit-loses-the-trend-card'   (Mut $files 'Kit' 'internal static GameObject CreateGdpTrendCard\(' 'internal static GameObject CreateTrendCardRenamed(')
Test-Mutation 'city-panel-not-created'     (Mut $files 'Ui' 'CitySidePanel\.Create\(\);' '')
Test-Mutation 'kingdom-panel-not-created'  (Mut $files 'Ui' 'KingdomSidePanel\.Create\(\);' '')
Test-Mutation 'toolbar-button-no-longer-toggles-auto' (Mut $files 'Side' 'CitySidePanel\.ToggleAuto\(\)' 'CitySidePanel.Instance?.Toggle()')
Test-Mutation 'hud-stays-hidden'           (Mut $files 'Main' 'ShowDefaultExpanded\(\)' 'NoSuchCall()')

# ── 7.5) 表格契约的变异自证（每条表断言都要证明"改坏了会 RED"）──
Test-Mutation 'city-panel-drops-the-table'   (Mut $files 'City' 'TableKit\.Create\(' 'TableKitCreate(')
Test-Mutation 'kingdom-drops-column-spec'    (Mut $files 'King' 'CityPanelKit\.MarketColumnsCache' 'MarketColumnsCacheX')
Test-Mutation 'cabinet-content-on-shared-root' (Mut $files 'Pages' 'CurPage\.transform' '_content.transform')
Test-Mutation 'cabinet-no-stray-sweep'        (Mut $files 'Cabinet' 'keep\.Contains\(child\.name\)' 'false')
Test-Mutation 'table-right-align-dropped'    (Mut $files 'Table' 'TextAnchor\.MiddleRight' 'TextAnchor.MiddleLeft')
Test-Mutation 'table-zebra-dropped'          (Mut $files 'Table' '\(i % 2\) == 1' 'false')
Test-Mutation 'table-header-dropped'         (Mut $files 'Table' 'pHeader \? HeaderBg : ' '')
Test-Mutation 'table-weight-dropped'         (Mut $files 'Table' 'Mathf\.Round\(avail \* pCols\[i\]\.Weight\)' '24f')
Test-Mutation 'table-ui-count-dropped'       (Mut $files 'Table' 'PerfCounters\.AddUiCreated' 'PerfCountersNoop')
Test-Mutation 'meet-tint-dropped'            (Mut $files 'City' 'CityPanelKit\.MarketRowTint' 'MarketRowTintX')

# ── 8) 全局：UI 里不许再有「｜」拼行的伪表格 ──
$pipeBad = Get-PipeTableViolation $uiAll
if ($pipeBad -ne '') {
    Write-Host "CITY_PANEL_RED: $pipeBad"
    exit 1
}
if ((Get-PipeTableViolation ($uiAll + "`nstring.Join(`"｜`", parts)")) -eq '') {
    Write-Host "CITY_PANEL_RED: mutation 'pipe-table-reintroduced' did not turn RED (gate not sensitive)"
    exit 1
}
Write-Host 'MUTATION_RED_OK: pipe-table-reintroduced -> no-pipe-joined-fake-tables-allowed'
Write-Host 'CITY_PANEL_GREEN: no pipe-joined fake tables remain in UI/'
Write-Host ("CITY_PANEL_OK: green anchors + " + $script:MutationCount + " mutations RED")
exit 0
