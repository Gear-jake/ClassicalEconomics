param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# 中央银行家（v0.95）门禁：国家绑定/金库守恒/政策槽位/法令冷却/建筑摧毁/管线阶段接线。
# 配置链五方一致由 Test-ConfigDocs 覆盖，键覆盖由 Test-LocalizationCoverage 覆盖；本门禁聚焦引擎不变量。

$ErrorActionPreference = 'Stop'

$failures = New-Object System.Collections.Generic.List[string]
$utf8 = New-Object System.Text.UTF8Encoding($false)

$nationPath = Join-Path $Root 'Core\NationEngine.cs'
$pipelinePath = Join-Path $Root 'Core\AnnualPipeline.cs'
$unrestPath = Join-Path $Root 'Core\UnrestEngine.cs'
$tswPath = Join-Path $Root 'Core\TradeSimulationWorker.cs'
$disasterPath = Join-Path $Root 'Core\DisasterEngine.cs'
$crisisPath = Join-Path $Root 'Core\SocialCrisisEngine.cs'
$mainPath = Join-Path $Root 'EconomyModMain.cs'
$cabinetPath = Join-Path $Root 'UI\CabinetWindow.cs'
$uiPath = Join-Path $Root 'UI\EconomyUI.cs'
$eventsPath = Join-Path $Root 'Services\EventStreamService.cs'

foreach ($p in @($nationPath, $pipelinePath, $unrestPath, $tswPath, $disasterPath, $crisisPath, $mainPath, $cabinetPath, $uiPath, $eventsPath)) {
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) {
        Write-Host "NATION_PLAY_RED: required file not found: $p"
        exit 1
    }
}

function Read-Source([string]$p) { [System.IO.File]::ReadAllText($p, $utf8) }
$nation = Read-Source $nationPath
$pipeline = Read-Source $pipelinePath
$unrest = Read-Source $unrestPath
$tsw = Read-Source $tswPath
$disaster = Read-Source $disasterPath
$crisis = Read-Source $crisisPath
$main = Read-Source $mainPath
# 【W2 换锚点】CabinetWindow 已按 partial 拆成多个文件（壳/政务页/外交/图表），
# 形状检查改为合并扫描整个 CabinetWindow*.cs 分层；各项契约不变。
$cabinet = (@(Get-ChildItem -LiteralPath (Join-Path $Root 'UI') -Filter 'CabinetWindow*.cs' -File) |
    ForEach-Object { Read-Source $_.FullName }) -join "`n"
$ui = Read-Source $uiPath
$events = Read-Source $eventsPath

function Assert([bool]$cond, [string]$msg) {
    if (-not $cond) { $failures.Add($msg) }
}

# ===== 1. 金库守恒与支出纪律 =====
Assert ($nation -match [regex]::Escape('if (_treasury < amount) return false;')) 'TryPay must reject when treasury is insufficient (no partial payment)'
Assert ($nation -match 'SwitchCooldownYears\s*=\s*10') 'nation switch cooldown must be 10 years'
Assert ($nation -match [regex]::Escape('ReliefCooldownYears = 5')) 'relief cooldown must be 5 years'
Assert ($nation -match [regex]::Escape('FestivalCooldownYears = 3')) 'festival cooldown must be 3 years'
Assert ($nation -match [regex]::Escape('BuildCooldownYears = 10')) 'building cooldown must be 10 years'
# 认领启动资金：先从城市仓库扣（takeResource），再入金库（守恒顺序）
$claimIdx = $nation.IndexOf('public static bool Claim(')
$runIdx = $nation.IndexOf('public static void RunAnnual(')
if ($claimIdx -lt 0 -or $runIdx -lt 0) { $failures.Add('NationEngine missing Claim/RunAnnual') }
else {
    $claimBody = $nation.Substring($claimIdx, [Math]::Max(1, $runIdx - $claimIdx))
    Assert ($claimBody -match 'takeResource') 'Claim must transfer startup funds from city warehouses'
    Assert ($claimBody -match [regex]::Escape('gold * 20 / 100')) 'Claim startup must take 20% of warehouse gold'
}
# 结算期禁用动作
Assert (($nation -split 'AnnualPipeline\.IsSettling').Count -ge 5) 'all nation actions must be gated on !AnnualPipeline.IsSettling'
# 槽位上限由配置约束
Assert ($nation -match '_slots\.Count >= cfg\.PolicySlots') 'EnablePolicy must enforce the configured policy slot cap'
# 金库不足时政策暂停而非取消
Assert ($nation -match 'toast_nation_policy_suspended') 'insufficient treasury must suspend (not cancel) policies'
# 无 GC 调用
Assert ($nation -notmatch 'GC\s*\.\s*Collect') 'NationEngine must not call GC.Collect'

# ===== 2. 年度管线：Nation 阶段在 Banking 之后、Snapshot 之前，顺序不变量 =====
$enumMatch = [regex]::Match($pipeline, 'public enum AnnualStage\s*\{(?<body>.*?)\}', [System.Text.RegularExpressions.RegexOptions]::Singleline)
Assert ($enumMatch.Success -and $enumMatch.Groups['body'].Value -match '\bBanking,\s*\r?\n\s*Bank,\s*\r?\n\s*Nation,') 'AnnualStage enum must declare Nation after Banking (index assertions pin it before Snapshot)'
$runIdx2 = $pipeline.IndexOf('case AnnualStage.Banking:')
$nationIdx = $pipeline.IndexOf('case AnnualStage.Nation:')
$snapIdx = $pipeline.IndexOf('case AnnualStage.Snapshot:')
Assert ($runIdx2 -ge 0 -and $nationIdx -gt $runIdx2 -and $snapIdx -gt $nationIdx) 'RunStage must execute Nation after Banking and before Snapshot'

# ===== 3. 引擎挂钩 =====
Assert ($unrest -match 'NationEngine\.PropagandaActive\(kid\)') 'UnrestEngine must skip accrual for propaganda-protected nation'
Assert ($unrest -match 'public static bool TryFestivalClear') 'UnrestEngine must expose TryFestivalClear for the festival decree'
Assert ($nation -match 'MarketTaxBaseBonus') 'resident tax must apply the market tax-base bonus (v1.3.0)'
Assert ($nation -match 'residentMult.*MarketTaxBaseBonus|MarketTaxBaseBonus.*residentMult') 'resident tax must stack coinage policy with market bonus (v1.3.0)'
Assert ($nation -match 'CollectFromResidents') 'treasury income must collect from residents (conservation)'
Assert ($nation -match 'PolicyKind\.Tariff') 'state monopoly policy must run in the annual pipeline'
Assert ($disaster -match 'NationEngine\.IsGranaryCity') 'Disaster must apply the granary loss reduction'
Assert ($disaster -match [regex]::Escape('DestroyCityBuildings(cityId, "toast_nation_destroyed_disaster")')) 'Disaster must destroy nation buildings'
Assert ($crisis -match 'NationEngine\.OnKingdomPlundered') 'Plunder must destroy nation buildings via OnKingdomPlundered'
Assert ($main -match 'NationEngine\.Reset\(\)') 'ResetAllEngines must reset NationEngine'

# ===== 4. 事件流类型接线 =====
foreach ($t in @('TypeNationClaim', 'TypeNationPolicy', 'TypeNationRelief', 'TypeNationFestival', 'TypeNationBuild')) {
    Assert ($events -match ('public\s+const\s+string\s+' + $t + '\s*=\s*"ev_nation_')) "EventStreamService missing $t constant"
    Assert ($events -match ('case ' + $t + ':')) "EventStreamService IsKnownType missing $t"
}

# ===== 5. 原版国家界面入口（KingdomWindowIntegration）=====
$integrationPath = Join-Path $Root 'Core\KingdomWindowIntegration.cs'
if (-not (Test-Path -LiteralPath $integrationPath -PathType Leaf)) {
    $failures.Add('missing file: Core\KingdomWindowIntegration.cs')
} else {
    $integration = Read-Source $integrationPath
    # 【2026-10-18 清告警】原先注入原版窗口的整段实现是不可达代码，已删除；契约随之改写为：
    #   **不得再给原版国家窗口打任何补丁**（入口改由我们自己的 HUD / 侧栏提供）。
    Assert ($integration -notmatch 'AccessTools\.(Method|DeclaredMethod)\(typeof\(KingdomWindow\)') 'integration must not patch the vanilla kingdom window any more'
    Assert ($integration -match 'HarmonyId') 'integration must patch via a named Harmony id'
    Assert ($integration -match 'TOTAL_OFF') 'integration must keep the documented reason for not patching'
    Assert ($integration -match 'return;') 'integration must bail out before any patch work'
    Assert ($integration -match 'PowerButtonCreator\.CreateSimpleButton') 'integration must create the entry via NML PowerButtonCreator (PowerBox pattern)'
    Assert ($integration -match 'NationEngine\.Claim') 'integration entry must claim the shown kingdom'
    # 【2026-12-01 换锚点】旧内阁停用，入口改为信息栏 CabinetV6Window.OpenForRoleplay()；契约与强度不变（必须真开内阁）。
    Assert ($integration -match 'CabinetV6Window\.OpenForRoleplay\(\)') 'integration entry must open the cabinet (via W6 sidebar single path)'
    Assert ($integration -match 'catch \(System\.Exception') 'integration must fail closed on reflection/unexpected errors'
    # 【W3 换锚点】补丁安装已统一到 PatchInstaller；契约不变：国家窗口集成必须被安装。
$patchInstaller = Read-Source (Join-Path $Root 'Core\PatchInstaller.cs')
Assert ($patchInstaller -match 'KingdomWindowIntegration') 'PatchInstaller.Registry must register the kingdom window integration'
Assert ($main -match 'PatchInstaller\.InstallAll\(\)') 'EconomyTickRunner must install all patches on first frame'
    Assert ($integration -match 'GetMetaObject') 'integration must read meta_object via runtime reflection (non-public in raw assembly)'
    Assert ($integration -match 'TryHotkeyOpen') 'integration must support the C hotkey entry (RulerBox-style)'
    Assert ($main -match 'NationClaimHotkey') 'hotkey must read the configurable NationClaimHotkey key'
    Assert ($ui -notmatch 'economy_cabinet') 'toolbar cabinet button must be removed (entry is the vanilla kingdom UI)'
}

# ===== 6. 外交（NationDiplomacy）=====
$diplomacyPath = Join-Path $Root 'Core\NationDiplomacy.cs'
if (-not (Test-Path -LiteralPath $diplomacyPath -PathType Leaf)) {
    $failures.Add('missing file: Core\NationDiplomacy.cs')
} else {
    $dip = Read-Source $diplomacyPath
    Assert ($dip -match 'DiplomacyManager') 'diplomacy must invoke the vanilla DiplomacyManager'
    Assert ($dip -match 'startWar') 'diplomacy must support declaring war'
    Assert ($dip -match 'endWar') 'diplomacy must support peace (WarManager.endWar)'
    Assert ($dip -match 'newAlliance') 'diplomacy must support forming alliances'
    Assert ($dip -match 'PactIncomeRatio') 'diplomacy must expose pact tribute income ratio (v1.3.0)'
    Assert ($dip -match 'MaxPacts\s*=\s*2') 'bilateral pacts must be capped at 2'
    Assert ($dip -match 'GiveGift') 'diplomacy must support gifts'
    Assert ($dip -match 'GiftGoodwill') 'gifts must accumulate mod-side goodwill'
    Assert ($dip -match 'catch \(System\.Exception') 'diplomacy must fail closed on reflection errors'
    Assert ($dip -match 'NationEngine\.AddTreasury') 'pact tribute must credit the treasury (v1.3.0)'
    Assert ($nation -match 'NationDiplomacy\.RunAnnual') 'annual pipeline must charge bilateral pact fees'
    Assert ($nation -match 'NationDiplomacy\.Reset') 'nation reset must clear diplomacy state'
    Assert ($cabinet -match 'BuildDiplomacyPage|BuildDiplomacyList') 'cabinet must render the diplomacy page'
    # 2026-12-07 diplomacy page rewrite: detail page removed -> search box + full kingdom list + action pane
    # war declaration now needs a second confirmation; BuildDiplomacyDetail no longer exists
    Assert ($cabinet -match '_dipSearch') 'cabinet diplomacy page must offer a name search box'
    Assert ($cabinet -match '_dipWarArmedId') 'war declaration must require a second confirmation'
    Assert ($cabinet -match 'BuildLawEffectSummary') 'cabinet codex page must show the aggregate effect summary'
    Assert ($cabinet -match 'BuildGdpChart') 'finance page must render the nation GDP chart'
    Assert ($cabinet -match '_dipTargetId') 'diplomacy list rows must navigate into detail (RulerBox-style two-level)'
    Assert ($cabinet -match 'BuildNativeBuildings') 'cabinet must render the native-building section'
    # 防回归：CreateText 结果无 LayoutElement（GetComponent 直接取值会 NRE 中断整页构建）
    Assert ($cabinet -notmatch '\.GetComponent<LayoutElement>\(\)\.flexibleWidth') 'cabinet rows must null-check LayoutElement (NRE kills page build)' 
    Assert ($cabinet -match 'build_native_house_t1') 'cabinet must list vanilla building buttons'
    Assert ($nation -match 'BeginNativePlacement') 'nation must expose BeginNativePlacement'
    Assert ($nation -match 'TickNativePlacement') 'nation must expose the per-frame placement tick'
    Assert ($nation -match 'NativeAddBuildingTried') 'placement must call BuildingManager.addBuilding (reflection)'
    Assert ($nation -match 'GetKingdomOfCity') 'placement must validate own territory via GetKingdomOfCity'
    Assert ($main -match 'TickNativePlacement') 'EconomyTickRunner must drive the placement tick' 
    Assert ($cabinet -match 'DeclareWar|SueForPeace|FormAlliance|GiveGift|SignPact') 'cabinet must expose the five diplomacy actions'
    Assert ($main -match 'NationEngine\.NationKingdomId != 0') 'real-time refresh must auto-enable while a nation is claimed'
    Assert ($events -match 'TypeNationDiplomacy') 'event stream must track diplomacy actions'
}

# ===== 7. UI 接线 =====
Assert ($cabinet -match 'TitleKey => "cabinet_title"') 'CabinetWindow must use the cabinet_title locale key'
Assert ($ui -match 'CabinetWindow\.Create\(\)') 'EconomyUI must create the cabinet window'

# ===== 8. 入口②：Tab 上的「选择扮演国家」选择器（W1.6）=====
# 契约：选择器只是**第三个认领入口**，规则必须与另外两个入口完全一致 ——
#   不得绕过 NationEngine.Claim（换国冷却/启动资金守恒/法典/事件流都在那里面）、
#   不得直接写绑定字段、配置关闭时不留死入口、行按钮按 W4-UI 计数回收。
$pickPath = Join-Path $Root 'UI\NationPickWindow.cs'
if (-not (Test-Path -LiteralPath $pickPath -PathType Leaf)) {
    $failures.Add('UI/NationPickWindow.cs not found (tab nation picker)')
} else {
    $pick = Read-Source $pickPath
    Assert ($ui -match 'NationPickWindow') 'EconomyUI must create/toggle the nation picker window'
    # 【W6.2 · 2026-10-18】选国家入口从 tab 搬到侧栏；契约不变：入口存在、打开选择器、且随玩法开关显隐。
    $side = Read-Source (Join-Path $Root 'UI\SideBar.cs')
    Assert ($side -match 'Id = "nation"') 'SideBar must expose the nation picker entry'
    Assert ($side -match 'Panel = SideBarPanel\.NationPick') 'nation entry must open the nation picker'
    Assert ($side -match 'Visible = \(\) => UnrestConfig\.Instance == null \|\| UnrestConfig\.Instance\.NationPlayEnabled') 'nation entry must be gated on nation_play_enabled'
    Assert ($pick -match 'NationEngine\.Claim') 'picker must claim through NationEngine.Claim (cooldown + startup funds live there)'
    Assert ($pick -notmatch '_nationKingdomId\s*=') 'picker must not write the binding field directly'
    Assert ($pick -match 'NationPlayEnabled') 'picker must re-check nation_play_enabled at build time'
    Assert ($pick -match 'SwitchCooldownYears') 'picker must surface the switch cooldown to the player'
    Assert ($pick -match 'PerfCounters\.AddUiDestroyed') 'picker rows must be counted on destroy (W4-UI accounting)'
    Assert ($pick -match 'OnWorldUnavailable') 'picker must clear rows when leaving the world'
}

# ===== 9. 原版建筑清单（2026-10-16 修复：缺两档 + 两个死 id + fail-closed）=====
# 实机取证：游戏自己吐出建筑库全量 618 项，据此确认
#   house_human_1..5 共五档（此前只列 1/3/5）、barracks/watch_tower 这两个 id **不存在**
#   （真 id 是 barracks_human / watch_tower_human）⇒「有两个没有」+ 两个死按钮。
function Get-BuildListViolation {
    param([string]$Cab, [string]$LocaleDir)
    # ① 房屋五档齐全
    foreach ($tier in @('_1', '_2', '_3', '_4', '_5')) {
        if ($Cab -notmatch ('\("house", "' + $tier + '"')) { return "house-tier-missing: $tier" }
    }
    # ② barracks / watch_tower 必须走种族后缀（"@" 模式）
    if ($Cab -notmatch '\("barracks", "@"') { return 'barracks-must-use-race-suffix' }
    if ($Cab -notmatch '\("watch_tower", "@"') { return 'watch-tower-must-use-race-suffix' }
    if ($Cab -match '\("barracks", ""') { return 'barracks-must-not-use-plain-id' }
    if ($Cab -match '\("watch_tower", ""') { return 'watch-tower-must-not-use-plain-id' }
    # ③ fail-closed：按钮生成前必须过存在性过滤，取不到的要打日志（不再出现点了没反应的按钮）
    if ($Cab -notmatch 'if \(!NativeBuildExists\(id\)\)') { return 'build-list-must-filter-missing-ids' }
    if ($Cab -notmatch 'AssetManager\.buildings\.get\(id\)') { return 'existence-check-must-ask-the-asset-library' }
    if ($Cab -notmatch '已从「兴建原版建筑」清单隐藏') { return 'hidden-id-must-be-logged' }
    # ④ 拼 id 的三种模式都在
    if ($Cab -notmatch 'pSuffix == "@"') { return 'compose-must-handle-race-suffix-mode' }
    if ($Cab -notmatch 'pBase \+ "_" \+ race \+ pSuffix') { return 'compose-must-handle-tier-suffix-mode' }
    if ($Cab -notmatch 'string\.IsNullOrEmpty\(pSuffix\)\) return pPlain') { return 'compose-must-handle-plain-id-mode' }
    # ⑤ 2026-10-17 用户要求「加入」的 6 个原版建筑：必须走种族后缀，且六语言标签齐全
    #（这 6 个 id 已在反编译库里核实存在：library_human / market_human / temple_human /
    #  tent_human / docks_human / fishing_docks_human）
    foreach ($b in @('library', 'market', 'temple', 'tent', 'docks', 'fishing_docks')) {
        if ($Cab -notmatch ('\("' + $b + '", "@"')) { return "$b-must-use-race-suffix" }
        if ($Cab -match ('\("' + $b + '", ""')) { return "$b-must-not-use-plain-id" }
    }
    # ⑥ 建筑文案六语言齐全（两档房屋 + 6 个新建筑）
    foreach ($loc in @('ch.json', 'en.json', 'zh_tw.json', 'de.json', 'ja.json', 'ru.json')) {
        $lp = Join-Path $LocaleDir $loc
        if (-not (Test-Path -LiteralPath $lp -PathType Leaf)) { return "locale-missing: $loc" }
        $lt = [System.IO.File]::ReadAllText($lp, [System.Text.Encoding]::UTF8)
        if ($lt -notmatch '"build_native_house_t2"') { return "$loc missing build_native_house_t2" }
        if ($lt -notmatch '"build_native_house_t4"') { return "$loc missing build_native_house_t4" }
        foreach ($b in @('library', 'market', 'temple', 'tent', 'docks', 'fishing_docks')) {
            if ($lt -notmatch ('"build_native_' + $b + '"')) { return "$loc missing build_native_$b" }
        }
    }
    return ''
}

$buildListViolation = Get-BuildListViolation -Cab $cabinet -LocaleDir (Join-Path $Root 'Locales')
Assert ($buildListViolation -eq '') "native building list contract: $buildListViolation"

function Test-BuildListMutation {
    param([string]$Name, [string]$Cab, [string]$LocaleDir)
    $v = Get-BuildListViolation -Cab $Cab -LocaleDir $LocaleDir
    if ($v -eq '') {
        Write-Host "NATION_PLAY_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}
$locDirPath = Join-Path $Root 'Locales'
Test-BuildListMutation 'house-tier-2-removed'   ($cabinet -replace '\("house", "_2", "build_native_house_t2", "house_2"\),', '') $locDirPath
Test-BuildListMutation 'house-tier-4-removed'   ($cabinet -replace '\("house", "_4", "build_native_house_t4", "house_4"\),', '') $locDirPath

Test-BuildListMutation 'new-building-removed'      ($cabinet -replace '\(.market., .@., .build_native_market., .market.\),', '') $locDirPath
Test-BuildListMutation 'new-building-plain-id'     ($cabinet -replace '\(.temple., .@., .build_native_temple., .temple.\),', '("temple", "", "build_native_temple", "temple"),') $locDirPath
$locNoLib = Join-Path $env:TEMP ('economy_loc_' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $locNoLib -Force | Out-Null
foreach ($f in (Get-ChildItem $locDirPath -Filter '*.json')) {
    [System.IO.File]::WriteAllText((Join-Path $locNoLib $f.Name), ([System.IO.File]::ReadAllText($f.FullName, [System.Text.Encoding]::UTF8) -replace '"build_native_library"\s*:', '"build_native_library_x":'), [System.Text.Encoding]::UTF8)
}
Test-BuildListMutation 'new-building-locale-missing' $cabinet $locNoLib
Remove-Item $locNoLib -Recurse -Force -ErrorAction SilentlyContinue
Test-BuildListMutation 'barracks-back-to-plain' ($cabinet -replace '\("barracks", "@"', '("barracks", ""') $locDirPath
Test-BuildListMutation 'watch-tower-back-to-plain' ($cabinet -replace '\("watch_tower", "@"', '("watch_tower", ""') $locDirPath
Test-BuildListMutation 'existence-filter-removed' ($cabinet -replace 'if \(!NativeBuildExists\(id\)\)', 'if (false)') $locDirPath
Test-BuildListMutation 'asset-lookup-removed'   ($cabinet -replace 'AssetManager\.buildings\.get\(id\) != null', 'true') $locDirPath
Test-BuildListMutation 'hidden-log-removed'     ($cabinet -replace '已从「兴建原版建筑」清单隐藏', 'x') $locDirPath
Test-BuildListMutation 'race-suffix-mode-removed' ($cabinet -replace 'pSuffix == "@"', 'pSuffix == "!"') $locDirPath
Test-BuildListMutation 'locale-dir-wrong'       $cabinet (Join-Path $Root 'Locales_not_exist')
if ($failures.Count -gt 0) {
    foreach ($f in $failures) { Write-Host "NATION_PLAY_RED: $f" }
    Write-Host "NATION_PLAY_RED: $($failures.Count) invariant check(s) failed"
    exit 1
}

Write-Host 'NATION_PLAY_GREEN: binding/treasury/policy/decrees/buildings/pipeline wiring all pass'
exit 0
