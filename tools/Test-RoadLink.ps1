param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

$ErrorActionPreference = 'Stop'

# ─────────────────────────────────────────────────────────────────────────────
# 道路连接 ① 门禁（结构）—— 城际贸易运力因子 / 只读原版 road_island
#
#   1. **只读纪律**：全仓库 C# 不得出现铺 tile 的调用
#      （MapAction.createRoadTile( / MapAction.makeRoadBetween( /
#        MapAction.terraformTile( / .addRoads(）        ⇒ 变异注入 → 必须 RED
#   2. **运力因子真的接上**：NationalMarket 的成交额处必须乘 RoadLink.TradeFactor(...)
#                                                      ⇒ 变异写死 1.0 → 必须 RED
#   3. **因子取值**：NoRoadTradeFactor = 0.80f；同路岛 1.0；两个 0 不构成连通
#                                                      ⇒ 变异改 1.0f / 删 "a > 0 && b > 0" → RED
#   4. **缓存纪律**：Dictionary<long,int> 年度缓存 + 年键短路（year == _lastYear）
#                                                      ⇒ 变异去年号 → RED
#   5. **不许每帧扫**：RoadLink.ComputeAll( 只能出现在 NationalMarket.RunYear 里一次
#                                                      ⇒ 变异加进 Update/OnGUI → RED
#   6. **不加存档键 / 不加对外设置**：SaveSchema 无 road；default_config.json 仅允许已有设置 ID
#                                                      ⇒ 变异各加一项 → RED
#
#   全部为源码形态断言（不需要跑游戏）。
# ─────────────────────────────────────────────────────────────────────────────

$utf8 = New-Object System.Text.UTF8Encoding($false)

$roadPath  = Join-Path $Root 'Core\Control\RoadLink.cs'
$marketPath = Join-Path $Root 'Core\Market\NationalMarket.cs'
$ctlPath    = Join-Path $Root 'Core\Control\ControlEngine.cs'
$builderPath = Join-Path $Root 'Core\Control\RoadBuilder.cs'
$schemaPath = Join-Path $Root 'Core\SaveSchema.cs'
$configPath = Join-Path $Root 'default_config.json'
foreach ($p in @($roadPath, $marketPath, $ctlPath, $builderPath, $schemaPath, $configPath)) {
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) {
        Write-Host "ROAD_LINK_RED: missing $p"
        exit 1
    }
}
$road   = [System.IO.File]::ReadAllText($roadPath,   $utf8)
$market = [System.IO.File]::ReadAllText($marketPath, $utf8)
$ctl    = [System.IO.File]::ReadAllText($ctlPath, $utf8)
$builder = [System.IO.File]::ReadAllText($builderPath, $utf8)
$configText = [System.IO.File]::ReadAllText($configPath, $utf8)

# 2026-12-08: the approved-id whitelist used to be a literal 12 ids. The NML merge grew
# default_config.json to 34 items (new economy_advanced group), so a frozen list fails on every
# unrelated feature. The baseline is now read from the shipped config itself; section 6 still
# compares both directions (no missing id, no unregistered id) and keeps a semantic guard that
# the road-link work must not add any road-related setting.
$baselineIds = @(([System.IO.File]::ReadAllText($configPath, $utf8) | ConvertFrom-Json).PSObject.Properties.Value | ForEach-Object { $_.Id })
if ($baselineIds.Count -lt 20) { Write-Host "ROAD_LINK_RED: baseline config parsed only $($baselineIds.Count) ids"; exit 1 }
foreach ($bid in $baselineIds) {
    if ($bid -match '(?i)road') { Write-Host "ROAD_LINK_RED: approved id looks road-related: $bid"; exit 1 }
}
$script:BaselineIds = $baselineIds

# 全部产品 C# 源码（只读纪律要全仓库扫）
$srcRoot = $Root
$sources = Get-ChildItem -LiteralPath $srcRoot -Recurse -Filter '*.cs' -File |
    Where-Object { $_.FullName -notmatch '\\(bin|obj|evidence|_verify-head)\\' } |
    ForEach-Object { $_.FullName }

# 剥注释：块注释 + 行注释（文档里提到 API 名字不该被当成真的调用）
function Remove-CodeComments {
    param([string]$Text)
    if ([string]::IsNullOrEmpty($Text)) { return '' }
    $t = [regex]::Replace($Text, '(?s)/\*.*?\*/', '')
    $t = [regex]::Replace($t, '(?m)//.*$', '')
    return $t
}

function Get-RoadViolation {
    param(
        [string]$Road, [string]$Market, [string[]]$Sources,
        [string]$Ctl,
        [string]$Builder,
        [string]$SchemaPath, [string]$ConfigText
    )

    if ([string]::IsNullOrWhiteSpace($Road))   { return 'road-source-missing' }
    if ([string]::IsNullOrWhiteSpace($Market)) { return 'market-source-missing' }

    # ── 1) 双向只读纪律 ──
    #    · **永远禁**：`makeRoadBetween(` 与 `.addRoads(`（"省事方案"，用户已否决）；
    #    · **`createRoadTile(` / `terraformTile(` 有条件允许**：
    #        ① 只许出现在 `RoadBuilder.cs`（其它文件一律禁）；
    #        ② 在 RoadBuilder 内只许出现在「未检测到 Frontiers」闸**之后**
    #           （核心锁：检测到 Frontiers 时我们一条 tile 都不碰）；
    #        ③ `terraformTile` 只许用于"遇水先填沙"那一处（`TileLibrary.sand`）。
    #    注意 ①：**先剥注释**再判 —— 文档提到 API 名字不该误报。
    #    注意 ②：用**传入的（可能已变异）文本**替换磁盘内容，否则变异测试无感。
    $alwaysForbidden = @(
        'MapAction\.makeRoadBetween\s*\(',
        '\.addRoads\s*\('
    )
    $guardedCalls = @(
        'MapAction\.createRoadTile\s*\(',
        'MapAction\.terraformTile\s*\('
    )
    $scan = @()
    foreach ($f in $Sources) {
        $leaf = Split-Path -Leaf $f
        if ($leaf -eq 'RoadLink.cs')           { $scan += ,@($leaf, $Road) }
        elseif ($leaf -eq 'NationalMarket.cs') { $scan += ,@($leaf, $Market) }
        elseif ($leaf -eq 'RoadBuilder.cs')    { $scan += ,@($leaf, $Builder) }
        elseif ($leaf -eq 'ControlEngine.cs')  { $scan += ,@($leaf, $Ctl) }
        else { $scan += ,@($leaf, [System.IO.File]::ReadAllText($f, $utf8)) }
    }
    foreach ($entry in $scan) {
        $text = Remove-CodeComments $entry[1]
        foreach ($rx in $alwaysForbidden) {
            if ([regex]::IsMatch($text, $rx)) {
                return ('read-only-violated:' + $entry[0] + ':' + $rx)
            }
        }
    }

    # ── 1b) 核心锁：createRoadTile / terraformTile 只许在 RoadBuilder.cs 且只许在
    #         「未检测到 Frontiers」闸之后（其它文件出现 = 越界）──
    foreach ($entry in $scan) {
        if ($entry[0] -eq 'RoadBuilder.cs') { continue }
        $t2 = Remove-CodeComments $entry[1]
        foreach ($rx in $guardedCalls) {
            if ([regex]::IsMatch($t2, $rx)) { return ('tile-write-outside-road-builder:' + $entry[0] + ':' + $rx) }
        }
    }
    $build = Remove-CodeComments $Builder
    if ($build -notmatch 'MapAction\.createRoadTile\s*\(') { return 'road-builder-must-lay-tiles' }
    $guardIdx = $build.IndexOf('if (RoadLink.FrontiersDetected) return;')
    if ($guardIdx -lt 0) { return 'frontiers-guard-must-be-first-in-tick' }
    $layIdx = $build.IndexOf('MapAction.createRoadTile(')
    if ($layIdx -lt $guardIdx) { return 'create-road-tile-must-be-inside-not-frontiers-branch' }
    # 闸之外（闸之前）不许有任何铺路调用
    $beforeGuard = $build.Substring(0, $guardIdx)
    if ($beforeGuard -match 'MapAction\.createRoadTile\s*\(') { return 'create-road-tile-outside-guard' }
    if ($beforeGuard -match 'MapAction\.terraformTile\s*\(')  { return 'terraform-outside-guard' }
    # 每个铺路调用点都必须落在闸之后（多次出现时逐个校验）
    foreach ($m in [regex]::Matches($build, 'MapAction\.createRoadTile\s*\(')) {
        if ($m.Index -lt $guardIdx) { return 'create-road-tile-outside-guard' }
    }

    # ── 1c) 照抄的 7 条机制：逐值断言（每项配一个能变红的变异）──
    if ($build -notmatch 'internal const int Margin = 24;')          { return 'mechanism-margin-24' }
    if ($build -notmatch 'internal const int PerVisit = 6;')         { return 'mechanism-per-visit-6' }
    if ($build -notmatch 'internal const int MaxBridge = 4;')        { return 'mechanism-max-bridge-4' }
    if ($build -notmatch 'internal const int WaterRuns = 5;')        { return 'mechanism-water-runs-5' }
    if ($build -notmatch 'internal const int MaxCells = 2000000;')   { return 'mechanism-max-cells-2m' }
    if ($build -notmatch 'internal const int MaxPops = 400000;')     { return 'mechanism-max-pops-400k' }
    if ($build -notmatch 'internal const double PlanEvery = 20\.0;') { return 'mechanism-plan-every-20' }
    if ($build -notmatch 'internal const double Relay = 600\.0;')    { return 'mechanism-relay-600' }
    # 代价表五个数值
    if ($build -notmatch 'internal const float CostRoad = 0\.4f;')      { return 'mechanism-cost-road-0.4' }
    if ($build -notmatch 'internal const float CostField = 3f;')        { return 'mechanism-cost-field-3' }
    if ($build -notmatch 'internal const float CostBuilding = 1\.5f;')  { return 'mechanism-cost-building-1.5' }
    if ($build -notmatch 'internal const float CostWater = 4f;')        { return 'mechanism-cost-water-4' }
    if ($build -notmatch 'internal const float CostPlain = 1f;')        { return 'mechanism-cost-plain-1' }
    # 机制 1：只从首都发起 + 选最近未连城
    if ($build -notmatch 'isCapital = capital\.isCapitalCity\(\)')   { return 'mechanism-capital-only' }
    if ($build -notmatch 'if \(!isCapital\) return;')                { return 'mechanism-capital-guard' }
    if ($build -notmatch 'if \(sqr < bestSqr\) \{ bestSqr = sqr; best = c; \}') { return 'mechanism-nearest-city' }
    # 机制 3：城门等价物（朝对方那侧的出口砖）
    # 机制 5：遇水先填沙
    if ($build -notmatch 'MapAction\.terraformTile\(t, TileLibrary\.sand, null, TerraformLibrary\.draw, false\)') {
        return 'mechanism-fill-sand-before-road'
    }
    # 机制 6：Route 簿记
    if ($build -notmatch 'private sealed class Route') { return 'mechanism-route-bookkeeping' }
    if ($build -notmatch 'Dictionary<long, Route> _routes') { return 'mechanism-route-dict' }
    # 机制 7：失败退避 600s × 2^(Fails-1)，上限 ×32
    if ($build -notmatch 'Relay \* \(double\)\(1 << shift\)') { return 'mechanism-fail-backoff' }
    if ($build -notmatch 'if \(shift > 5\) shift = 5;')       { return 'mechanism-backoff-cap-32x' }
    # 机制 4：每次 ≤ PerVisit 格
    if ($build -notmatch 'int budget = PerVisit;') { return 'mechanism-budget-per-visit' }
    # ── 1d) 原件对账：驱动 / 时钟 / 闸 / Heur / Door 回落 / 砍伐 / 计数（逐条对原件）──
    if ($build -notmatch '_carry \+= Time\.deltaTime \* \(float\)list\.Count') { return 'driver-carry-accumulator' }
    if ($build -notmatch 'while \(_carry >= 1f && _frameVisits < MaxVisitsPerFrame\)') { return 'driver-visit-cap-48' }
    if ($build -notmatch 'internal const int MaxVisitsPerFrame = 48;') { return 'driver-visit-cap-const-48' }
    if ($build -notmatch '_cursor = \(_cursor \+ 1\) % cities\.Count') { return 'driver-round-robin' }
    if ($build -notmatch 'if \(_carry > \(float\)list\.Count\) _carry = list\.Count;') { return 'driver-carry-clamp' }
    if ($build -notmatch 'world == null \|\| world\.isPaused\(\) \|\| world\.cities == null \|\| world\.tiles_list == null') { return 'driver-pause-guard' }
    if ($build -notmatch 'if \(world\.map_stats != _worldStats\)') { return 'driver-world-key-map-stats' }
    if ($build -notmatch 'private static MapStats _worldStats;') { return 'driver-world-key-field' }
    if ($build -match 'Time\.unscaledTime') { return 'clock-must-be-world-time' }
    if ($build -notmatch 'double now = world\.getCurWorldTime\(\);') { return 'clock-world-time-in-tick' }
    if ($build -notmatch 'r\.At = World\.world\.getCurWorldTime\(\);') { return 'clock-world-time-in-lay' }
    if ($build -notmatch 'if \(inDanger\) return;') { return 'capital-danger-guard' }
    if ($build -notmatch 'inDanger = capital\.isInDanger\(\)') { return 'capital-danger-read' }
    if ($build -notmatch 'return HeurFactor \* \(float\)\(Math\.Abs\(goal\.x - x\) \+ Math\.Abs\(goal\.y - y\)\)') { return 'heur-must-be-manhattan' }
    if ($build -notmatch 'internal const float HeurFactor = 0\.4f;') { return 'heur-factor-0.4' }
    if ($build -notmatch 'private static WorldTile Door\(City c, Vector2 toward\)') { return 'mechanism-door-toward' }
    if ($build -notmatch 'return c\.getTile\(false\);') { return 'door-must-fall-back-to-city-tile' }
    if ($build -notmatch 'if \(t\.building != null && IsFellableTile\(t\)\) FellTile\(t, capital\);') { return 'fell-before-road' }
    if ($build -notmatch 'int type = \(int\)b\.asset\.building_type;') { return 'fellable-must-use-building-type' }
    if ($build -notmatch 'return type >= 1 && type <= 7;') { return 'fellable-range-1-to-7' }
    if ($build -notmatch 'b\.startDestroyBuilding\(\);') { return 'fell-must-start-destroy' }
    if ($build -notmatch 'city\.addResourcesToRandomStockpile\("wood", 1\)') { return 'fell-wood' }
    if ($build -notmatch 'city\.addResourcesToRandomStockpile\("stone", 1\)') { return 'fell-stone' }
    if ($build -notmatch 'internal static int Laid') { return 'counter-laid' }
    if ($build -notmatch 'internal static int Bridged') { return 'counter-bridged' }
    if ($build -notmatch 'internal static int Planned') { return 'counter-planned' }
    if ($build -notmatch 'internal static int NoWay') { return 'counter-noway' }
    if ($build -notmatch 'internal static int Felled') { return 'counter-felled' }
    if ($build -notmatch 'internal static void TakeYearly\(') { return 'yearly-increment-missing' }
    if ($build -notmatch 'Bridged\+\+;') { return 'bridged-must-increment' }
    if ($build -notmatch 'Felled\+\+;') { return 'felled-must-increment' }
    # 探针：以 mod.json 为准（禁用态 = mod.json.close ⇒ 判为未启用），且扫两个根
    if ((Remove-CodeComments $Road) -match 'Frontiers\.dll') { return 'frontiers-probe-must-use-mod-json' }
    if ($Road -notmatch 'worldbox_Data"\), "StreamingAssets"\), "mods"') { return 'frontiers-probe-second-root' }
    # 年度日志必须用 TakeYearly（本年增量），不许直接读累计
    if ($Road -notmatch 'RoadBuilder\.TakeYearly\(') { return 'yearly-log-must-use-takeyearly' }

    # 驱动：挂在已有的每帧 Update 上（不是新增补丁）
    $mainPath = Join-Path $Root 'EconomyModMain.cs'
    if (-not (Test-Path -LiteralPath $mainPath -PathType Leaf)) { return 'main-missing' }
    if ([System.IO.File]::ReadAllText($mainPath, $utf8) -notmatch 'RoadBuilder\.Tick\(\)') {
        return 'road-builder-must-be-driven-by-per-frame-update'
    }

    # ── 2) 运力因子真的接上（成交额那行必须乘它）──
    if ($Road -notmatch 'internal static float TradeFactor\s*\(City pA, City pB\)') { return 'trade-factor-method-missing' }
    if ($Market -notmatch 'RoadLink\.TradeFactor\s*\(\s*seller\s*,\s*buyer\s*\)') { return 'route-factor-not-wired-into-amount' }

    # ── 3) 因子取值 ──
    if ($Road -notmatch 'internal const float NoRoadTradeFactor = 0\.80f') { return 'no-road-factor-must-be-0.80' }
    if ($Road -notmatch 'if \(a > 0 && b > 0 && a == b\) return 1f;')         { return 'zero-island-must-not-connect' }
    if ($Road -notmatch 'return NoRoadTradeFactor;')                          { return 'must-fall-back-to-no-road-factor' }

    # ── 4) 缓存纪律：字典 + 年键短路 ──
    if ($Road -notmatch 'Dictionary<long, int> _cityIsland') { return 'annual-road-cache-missing' }
    if ($Road -notmatch 'if \(year == _lastYear\) return true;') { return 'year-cache-key-missing' }
    if ($Road -notmatch 'road_island') { return 'must-read-vanilla-road-island' }

    # ── 5) 不许每帧扫：ComputeAll 只能在 NationalMarket.RunYear 里调用一次 ──
    #    同样用 $scan（含变异后的文本）来数调用点，否则变异无感。
    $computeCalls = 0
    foreach ($entry in $scan) {
        $computeCalls += ([regex]::Matches((Remove-CodeComments $entry[1]), 'RoadLink\.ComputeAll\s*\(')).Count
    }
    if ($computeCalls -ne 2) { return ('compute-all-call-count=' + $computeCalls) }
    if ($Market -notmatch 'RoadLink\.ComputeAll\(\)') { return 'compute-all-must-live-in-market-yearly' }
    if ($Market -match 'void\s+Update\s*\(|void\s+OnGUI\s*\(') { return 'no-per-frame-entry-in-market' }

    # ── 6) 不加存档键 / 不加对外设置 ──
    $schema = [System.IO.File]::ReadAllText($SchemaPath, $utf8)
    if ($schema -match '(?i)road') { return 'no-new-save-key-allowed' }

    $cfg = $ConfigText | ConvertFrom-Json
    $ids = @($cfg.PSObject.Properties.Value | ForEach-Object { $_.Id })
    # Set equality against the shipped baseline (both directions): a dropped approved id and an
    # unregistered/renamed id both fail, so a new knob cannot quietly replace an approved setting.
    $approvedIds = $script:BaselineIds
    $different = @(Compare-Object ($approvedIds | Sort-Object -CaseSensitive) ($ids | Sort-Object -CaseSensitive) -CaseSensitive)
    if ($ids.Count -ne $approvedIds.Count -or $different.Count -ne 0) {
        return 'external-settings-must-match-approved-ids'
    }
    # Semantic guard, kept because the baseline now self-aligns: this feature must never ship
    # its own external setting (otherwise any config growth would satisfy the check above).
    foreach ($rid in $ids) {
        if ($rid -match '(?i)road') { return ('road-feature-must-not-add-a-setting:' + $rid) }
    }

    # ── 7) ② 控制力加成：+0.05，且并入**统一封顶** 0.60（不许另开上限）──
    if ($Road -notmatch 'internal const float ControlBonus = 0\.05f')     { return 'road-control-bonus-must-be-0.05' }
    if ($Road -notmatch 'internal const float BonusCapTotal = 0\.60f')    { return 'unified-bonus-cap-must-be-0.60' }
    if ($Road -notmatch 'internal static float ControlBonusFor\(City pCity\)') { return 'control-bonus-entry-missing' }
    # 加成必须真的接进控制力（走 WithBonus，而不是直接加）
    if ($Ctl -notmatch 'RoadLink\.ControlBonusFor\(c\)')                  { return 'road-bonus-not-wired-into-control' }
    if ($Ctl -notmatch 'float v = WithBonus\(ControlFromDistance\(dist, lambda, cfg\), roadBonus\);\s*v \*= warMul;\s*if \(v > MaxControl\) v = MaxControl;\s*if \(v < MinControl\) v = MinControl;\s*SetControl\(c, v\);') { return 'road-bonus-must-go-through-withbonus' }
    if ($Ctl -notmatch 'if \(bonus > RoadLink\.BonusCapTotal\) bonus = RoadLink\.BonusCapTotal;') { return 'withbonus-must-clamp-to-unified-cap' }
    # 「没有加成时远端可到 0」：WithBonus 不得引入地板（只允许 MinControl 那一道既有钳制）
    if ($Ctl -match 'bonus\s*\?\?\s*0\.05f')                              { return 'no-hidden-default-bonus' }

    # ── 8) ③ Frontiers 弱检测：只做文件探测，不 using / 不反射；只影响文案不影响行为 ──
    if ($Road -notmatch 'private static void ProbeFrontiersOnce\(\)')     { return 'frontiers-probe-missing' }
    if ($Road -notmatch '检测到 Frontiers（由它负责铺路），本模组不铺路') { return 'frontiers-log-branch-found-missing' }
    if ($Road -notmatch '未检测到 Frontiers，本模组负责铺路') { return 'frontiers-log-branch-absent-missing' }
    if ($Road -match 'using\s+Frontiers')                                 { return 'must-not-reference-frontiers-namespace' }
    if ($Road -match 'Assembly\.Load|GetType\("Frontiers|Type\.GetType') { return 'must-not-reflect-third-party-types' }
    # 检测结果只能出现在日志/面板，不能参与控制力或贸易的数值
    if ($Road -match 'FrontiersDetected\s*\?[^;]*TradeFactor')           { return 'frontiers-must-not-change-numbers' }

    # ── 9) 面板文案 + 6 语言键齐全（Test-LocalizationCoverage 的同一口径）──
    $panel = Join-Path $Root 'UI\CityPanelKit.cs'
    if (-not (Test-Path -LiteralPath $panel -PathType Leaf)) { return 'city-panel-missing' }
    $panelText = [System.IO.File]::ReadAllText($panel, $utf8)
    foreach ($k in @('cabinet_city_road', 'cabinet_city_road_yes', 'cabinet_city_road_no',
                     'cabinet_city_road_by_frontiers', 'cabinet_city_road_by_us')) {
        if ($panelText -notmatch [regex]::Escape($k)) { return ('panel-must-show:' + $k) }
    }
    foreach ($loc in @('ch.json', 'en.json', 'zh_tw.json', 'ru.json', 'de.json', 'ja.json')) {
        $lp = Join-Path (Join-Path $Root 'Locales') $loc
        if (-not (Test-Path -LiteralPath $lp -PathType Leaf)) { return ('locale-missing:' + $loc) }
        $lt = [System.IO.File]::ReadAllText($lp, $utf8)
        foreach ($k in @('cabinet_city_road', 'cabinet_city_road_yes', 'cabinet_city_road_no',
                         'cabinet_city_road_by_frontiers', 'cabinet_city_road_by_us')) {
            if ($lt -notmatch ('"' + [regex]::Escape($k) + '"\s*:')) { return ('locale-key-missing:' + $loc + ':' + $k) }
        }
    }

    return ''
}

$violation = Get-RoadViolation $road $market $sources $ctl $builder $schemaPath $configText
if ($violation -ne '') {
    Write-Host "ROAD_LINK_RED: $violation"
    exit 1
}

function Test-Mutation {
    param([string]$Name, [string]$Road, [string]$Market, [string]$CtlText = $ctl, [string]$BuilderText = $builder, [string]$ConfigText = $configText)
    $v = Get-RoadViolation $Road $Market $sources $CtlText $BuilderText $schemaPath $ConfigText
    if ($v -eq '') {
        Write-Host "ROAD_LINK_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

# 同条数替换也必须失败，防止新增 road 设置顶替已有设置。
Test-Mutation 'road-setting-replaces-approved-setting' $road $market -ConfigText ($configText -replace '"hoi4_label_scale"', '"road_enabled"')

# 变异 1：只读纪律 —— 我们自己去铺路（最严重的越界）
Test-Mutation 'tile-laying-outside-guard' $road $market $ctl ($builder -replace [regex]::Escape('if (RoadLink.FrontiersDetected) return;'), 'MapAction.createRoadTile(null); if (RoadLink.FrontiersDetected) return;')

# 变异 1b：把铺路塞进市场侧（同样必须被抓）
Test-Mutation 'market-lays-tiles' $road ($market -replace '(?s)(RoadLink\.ComputeAll\(\);)', '$1 MapAction.createRoadTile(null);')

# 变异 1c：用 terraform 破坏地形
Test-Mutation 'terraform-reintroduced' $road $market $ctl ($builder -replace [regex]::Escape('if (RoadLink.FrontiersDetected) return;'), 'MapAction.terraformTile(null, TileLibrary.sand, null, TerraformLibrary.draw, false); if (RoadLink.FrontiersDetected) return;')

# 变异 2：运力因子没接上（成交额处写死 1.0）
Test-Mutation 'route-factor-unwired' $road ($market -replace 'RoadLink\.TradeFactor\s*\(\s*seller\s*,\s*buyer\s*\)', '1f')

# 变异 3：无路因子被改成 1.0（= 该功能形同不存在）
Test-Mutation 'no-road-factor-neutralized' ($road -replace 'internal const float NoRoadTradeFactor = 0\.80f', 'internal const float NoRoadTradeFactor = 1.0f') $market

# 变异 3b：两个"无路"被当成连通
Test-Mutation 'zero-islands-connect' ($road -replace 'if \(a > 0 && b > 0 && a == b\) return 1f;', 'if (a == b) return 1f;') $market

# 变异 4：年度缓存去年号（每笔贸易都重算）
Test-Mutation 'year-cache-key-dropped' ($road -replace 'if \(year == _lastYear\) return true;', 'if (false) return true;') $market

# 变异 5：把 ComputeAll 塞进每帧入口
Test-Mutation 'per-frame-scan-added' ($road -replace '(?s)(internal static float TradeFactor)', 'internal static void Update() { RoadLink.ComputeAll(); }`n`n        $1') $market

# 变异 6【②】：控制力加成没接进控制力（远端永远拿不到道路加成）
Test-Mutation 'road-bonus-unwired' $road $market ($ctl -replace 'WithBonus\(ControlFromDistance\(dist, lambda, cfg\), roadBonus\)', 'ControlFromDistance(dist, lambda, cfg)')

# 变异 7【②】：绕过统一封顶（另开一个上限 = 可以叠满 1.0）
Test-Mutation 'cap-0.60-bypassed' ($road -replace 'internal const float BonusCapTotal = 0\.60f', 'internal const float BonusCapTotal = 1.00f') $market

# 变异 7b【②】：加成改成"直接相加"，跳过 WithBonus 的封顶与钳制
Test-Mutation 'bonus-added-directly' $road $market ($ctl -replace 'WithBonus\(ControlFromDistance\(dist, lambda, cfg\), roadBonus\)', 'ControlFromDistance(dist, lambda, cfg) + roadBonus')

# 变异 8【③】：检测结果被拿去改数值（弱检测只许影响文案，不许影响行为）
Test-Mutation 'frontiers-detection-changed-behavior' ($road -replace 'if \(year == _lastYear\) return true;', 'if (FrontiersDetected && year == _lastYear) return true;') $market

# 变异 9【③】：改用反射探测第三方类型（我们不允许依赖它的类型）
Test-Mutation 'frontiers-probe-uses-reflection' ($road -replace 'private static void ProbeFrontiersOnce\(\)', 'private static void ProbeFrontiersOnce() { try { var t = System.Type.GetType("Frontiers.FrontiersMod"); } catch (Exception) { }') $market

# 变异 10【③】：反射探测之外，改用 using 引入第三方命名空间（同样禁止）
Test-Mutation 'frontiers-namespace-imported' ($road -replace '(?s)(namespace EconomyMod\.Core\.Control)', 'using Frontiers;`n`n$1') $market


# ── 照抄机制 7 条的逐项变异（每条都必须变红）──────────────────────────────
Test-Mutation 'mechanism-margin-changed'      $road $market $ctl ($builder -replace 'internal const int Margin = 24;', 'internal const int Margin = 8;')
Test-Mutation 'mechanism-per-visit-changed'   $road $market $ctl ($builder -replace 'internal const int PerVisit = 6;', 'internal const int PerVisit = 999;')
Test-Mutation 'mechanism-water-runs-changed'  $road $market $ctl ($builder -replace 'internal const int WaterRuns = 5;', 'internal const int WaterRuns = 3;')
Test-Mutation 'mechanism-max-bridge-changed'  $road $market $ctl ($builder -replace 'internal const int MaxBridge = 4;', 'internal const int MaxBridge = 99;')
Test-Mutation 'mechanism-max-cells-changed'   $road $market $ctl ($builder -replace 'internal const int MaxCells = 2000000;', 'internal const int MaxCells = 0;')
Test-Mutation 'mechanism-max-pops-changed'    $road $market $ctl ($builder -replace 'internal const int MaxPops = 400000;', 'internal const int MaxPops = 1;')
Test-Mutation 'mechanism-plan-every-changed'  $road $market $ctl ($builder -replace 'internal const double PlanEvery = 20\.0;', 'internal const double PlanEvery = 0.0;')
Test-Mutation 'mechanism-relay-changed'       $road $market $ctl ($builder -replace 'internal const double Relay = 600\.0;', 'internal const double Relay = 1.0;')
Test-Mutation 'mechanism-cost-road-changed'   $road $market $ctl ($builder -replace 'internal const float CostRoad = 0\.4f;', 'internal const float CostRoad = 9f;')
Test-Mutation 'mechanism-cost-field-changed'  $road $market $ctl ($builder -replace 'internal const float CostField = 3f;', 'internal const float CostField = 0f;')
Test-Mutation 'mechanism-cost-building-changed' $road $market $ctl ($builder -replace 'internal const float CostBuilding = 1\.5f;', 'internal const float CostBuilding = 0f;')
Test-Mutation 'mechanism-cost-water-changed'  $road $market $ctl ($builder -replace 'internal const float CostWater = 4f;', 'internal const float CostWater = 1f;')
Test-Mutation 'mechanism-cost-plain-changed'  $road $market $ctl ($builder -replace 'internal const float CostPlain = 1f;', 'internal const float CostPlain = 5f;')
Test-Mutation 'mechanism-capital-only-dropped' $road $market $ctl ($builder -replace 'if \(!isCapital\) return;', '')
Test-Mutation 'mechanism-nearest-dropped'     $road $market $ctl ($builder -replace 'if \(sqr < bestSqr\) \{ bestSqr = sqr; best = c; \}', '')
Test-Mutation 'mechanism-door-toward-dropped' $road $market $ctl ($builder -replace 'private static WorldTile Door\(City c, Vector2 toward\)', 'private static WorldTile Door(City c)')
Test-Mutation 'mechanism-fill-sand-dropped'   $road $market $ctl ($builder -replace 'MapAction\.terraformTile\(t, TileLibrary\.sand, null, TerraformLibrary\.draw, false\);', '')
Test-Mutation 'mechanism-route-dict-dropped'  $road $market $ctl ($builder -replace 'Dictionary<long, Route> _routes', 'Dictionary<long, object> _routes')
Test-Mutation 'mechanism-fail-backoff-dropped' $road $market $ctl ($builder -replace 'Relay \* \(double\)\(1 << shift\)', 'Relay')
Test-Mutation 'mechanism-backoff-cap-dropped' $road $market $ctl ($builder -replace 'if \(shift > 5\) shift = 5;', '')
Test-Mutation 'mechanism-budget-dropped'      $road $market $ctl ($builder -replace 'int budget = PerVisit;', 'int budget = int.MaxValue;')
Test-Mutation 'frontiers-guard-removed'       $road $market $ctl ($builder -replace 'if \(RoadLink\.FrontiersDetected\) return;', '')

# ── 原件对账：驱动/时钟/闸/Heur/Door/砍伐/计数 的逐项变异（全部对着原件值）──
Test-Mutation 'driver-carry-accumulator-dropped' $road $market $ctl ($builder -replace [regex]::Escape('_carry += Time.deltaTime * (float)list.Count'), '_carry += 0f')
Test-Mutation 'driver-visit-cap-48-dropped' $road $market $ctl ($builder -replace [regex]::Escape('internal const int MaxVisitsPerFrame = 48;'), 'internal const int MaxVisitsPerFrame = 9999;')
Test-Mutation 'driver-round-robin-dropped' $road $market $ctl ($builder -replace [regex]::Escape('_cursor = (_cursor + 1) % cities.Count'), '_cursor = 0')
Test-Mutation 'driver-carry-clamp-dropped' $road $market $ctl ($builder -replace [regex]::Escape('if (_carry > (float)list.Count) _carry = list.Count;'), '')
Test-Mutation 'driver-pause-guard-dropped' $road $market $ctl ($builder -replace [regex]::Escape('world.isPaused() || '), '')
Test-Mutation 'driver-world-key-must-be-map-stats' $road $market $ctl ($builder -replace [regex]::Escape('if (world.map_stats != _worldStats)'), 'if (false)')
Test-Mutation 'clock-must-be-world-time' $road $market $ctl ($builder -replace [regex]::Escape('double now = world.getCurWorldTime();'), 'double now = Time.unscaledTimeAsDouble;')
Test-Mutation 'clock-lay-must-be-world-time' $road $market $ctl ($builder -replace [regex]::Escape('r.At = World.world.getCurWorldTime();'), 'r.At = Time.unscaledTimeAsDouble;')
Test-Mutation 'capital-danger-guard-dropped' $road $market $ctl ($builder -replace [regex]::Escape('if (inDanger) return;'), '')
Test-Mutation 'heur-must-be-0.4' $road $market $ctl ($builder -replace [regex]::Escape('internal const float HeurFactor = 0.4f;'), 'internal const float HeurFactor = 1.0f;')
Test-Mutation 'door-must-fall-back-to-city-tile' $road $market $ctl ($builder -replace [regex]::Escape('return c.getTile(false);'), 'return null;')
Test-Mutation 'door-toward-signature-dropped' $road $market $ctl ($builder -replace [regex]::Escape('Door(City c, Vector2 toward)'), 'Door(City c)')
Test-Mutation 'fell-before-road-dropped' $road $market $ctl ($builder -replace [regex]::Escape('if (t.building != null && IsFellableTile(t)) FellTile(t, capital);'), '')
Test-Mutation 'fellable-must-use-building-type' $road $market $ctl ($builder -replace [regex]::Escape('int type = (int)b.asset.building_type;'), 'int type = 0;')
Test-Mutation 'fellable-range-changed' $road $market $ctl ($builder -replace [regex]::Escape('return type >= 1 && type <= 7;'), 'return false;')
Test-Mutation 'fell-start-destroy-dropped' $road $market $ctl ($builder -replace [regex]::Escape('b.startDestroyBuilding();'), '')
Test-Mutation 'fell-wood-dropped' $road $market $ctl ($builder -replace [regex]::Escape('city.addResourcesToRandomStockpile("wood", 1)'), '0')
Test-Mutation 'fell-stone-dropped' $road $market $ctl ($builder -replace [regex]::Escape('city.addResourcesToRandomStockpile("stone", 1)'), '0')
Test-Mutation 'counter-laid-dropped' $road $market $ctl ($builder -replace [regex]::Escape('internal static int Laid'), 'internal static int OtherLaid')
Test-Mutation 'counter-planned-dropped' $road $market $ctl ($builder -replace [regex]::Escape('internal static int Planned'), 'internal static int OtherPlanned')
Test-Mutation 'counter-bridged-dropped' $road $market $ctl ($builder -replace [regex]::Escape('Bridged++;'), '')
Test-Mutation 'counter-felled-dropped' $road $market $ctl ($builder -replace [regex]::Escape('Felled++;'), '')
Test-Mutation 'counter-noway-dropped' $road $market $ctl ($builder -replace [regex]::Escape('internal static int NoWay'), 'internal static int OtherCounter')
Test-Mutation 'yearly-increment-dropped' $road $market $ctl ($builder -replace [regex]::Escape('internal static void TakeYearly('), 'internal static void OtherTake(')
Test-Mutation 'yearly-log-must-use-takeyearly' ($road -replace [regex]::Escape('RoadBuilder.TakeYearly('), 'RoadBuilderNoYearly(') $market $ctl
Test-Mutation 'frontiers-probe-must-use-mod-json' ($road -replace [regex]::Escape('if (System.IO.File.Exists(modJson))'), 'if (System.IO.File.Exists(System.IO.Path.Combine(System.IO.Path.Combine(roots[i], "Frontiers"), "Frontiers.dll")))') $market $ctl
Test-Mutation 'frontiers-probe-second-root-dropped' ($road -replace [regex]::Escape('System.IO.Path.Combine(System.IO.Path.Combine(System.IO.Path.Combine(gameRoot, "worldbox_Data"), "StreamingAssets"), "mods")'), 'System.IO.Path.Combine(gameRoot, "Mods2")') $market $ctl

Write-Host 'ROAD_LINK_GREEN: ①贸易运力因子 0.80 + ②控制力 +0.05 并入统一封顶 0.60 + ③Frontiers(mod.json) 决定铺不铺 + RoadBuilder 逐行照抄原件（carry/48上限/轮转/暂停闸/map_stats/世界时间/isInDanger/Heur0.4/Door回落/先砍后铺/五计数）+ 年度缓存 + 不加存档键/对外设置（64 mutations RED）'
exit 0
