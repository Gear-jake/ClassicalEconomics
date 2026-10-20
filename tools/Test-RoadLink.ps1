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
#   6. **不加存档键 / 不加对外设置**：SaveSchema 无 road；default_config.json 仍 10 项
#                                                      ⇒ 变异各加一项 → RED
#
#   全部为源码形态断言（不需要跑游戏）。
# ─────────────────────────────────────────────────────────────────────────────

$utf8 = New-Object System.Text.UTF8Encoding($false)

$roadPath  = Join-Path $Root 'Core\Control\RoadLink.cs'
$marketPath = Join-Path $Root 'Core\Market\NationalMarket.cs'
$ctlPath    = Join-Path $Root 'Core\Control\ControlEngine.cs'
$schemaPath = Join-Path $Root 'Core\SaveSchema.cs'
$configPath = Join-Path $Root 'default_config.json'
foreach ($p in @($roadPath, $marketPath, $ctlPath, $schemaPath, $configPath)) {
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) {
        Write-Host "ROAD_LINK_RED: missing $p"
        exit 1
    }
}
$road   = [System.IO.File]::ReadAllText($roadPath,   $utf8)
$market = [System.IO.File]::ReadAllText($marketPath, $utf8)
$ctl    = [System.IO.File]::ReadAllText($ctlPath, $utf8)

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
        [string]$SchemaPath, [string]$ConfigPath
    )

    if ([string]::IsNullOrWhiteSpace($Road))   { return 'road-source-missing' }
    if ([string]::IsNullOrWhiteSpace($Market)) { return 'market-source-missing' }

    # ── 1) 只读纪律：全仓库不得铺 tile ──
    #    注意 ①：**先剥注释**再判 —— 文档里提到 API 名字（例如"不得调用 createRoadTile"）不该误报。
    #    注意 ②：RoadLink.cs / NationalMarket.cs 用**传入的（可能已变异）文本**替换磁盘内容，
    #             否则变异测试看不到注入的调用（门禁会"对变异无感"）。
    $forbidden = @(
        'MapAction\.createRoadTile\s*\(',
        'MapAction\.makeRoadBetween\s*\(',
        'MapAction\.terraformTile\s*\(',
        '\.addRoads\s*\('
    )
    $scan = @()
    foreach ($f in $Sources) {
        $leaf = Split-Path -Leaf $f
        if ($leaf -eq 'RoadLink.cs')           { $scan += ,@($leaf, $Road) }
        elseif ($leaf -eq 'NationalMarket.cs') { $scan += ,@($leaf, $Market) }
        else { $scan += ,@($leaf, [System.IO.File]::ReadAllText($f, $utf8)) }
    }
    foreach ($entry in $scan) {
        $text = Remove-CodeComments $entry[1]
        foreach ($rx in $forbidden) {
            if ([regex]::IsMatch($text, $rx)) {
                return ('read-only-violated:' + $entry[0] + ':' + $rx)
            }
        }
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

    $cfgRaw = [System.IO.File]::ReadAllText($ConfigPath, $utf8)
    $cfg = $cfgRaw | ConvertFrom-Json
    $ids = @($cfg.PSObject.Properties.Value | ForEach-Object { $_.Id })
    if ($ids.Count -ne 10) { return ('external-settings-must-stay-10 (got ' + $ids.Count + ')') }

    # ── 7) ② 控制力加成：+0.05，且并入**统一封顶** 0.60（不许另开上限）──
    if ($Road -notmatch 'internal const float ControlBonus = 0\.05f')     { return 'road-control-bonus-must-be-0.05' }
    if ($Road -notmatch 'internal const float BonusCapTotal = 0\.60f')    { return 'unified-bonus-cap-must-be-0.60' }
    if ($Road -notmatch 'internal static float ControlBonusFor\(City pCity\)') { return 'control-bonus-entry-missing' }
    # 加成必须真的接进控制力（走 WithBonus，而不是直接加）
    if ($Ctl -notmatch 'RoadLink\.ControlBonusFor\(c\)')                  { return 'road-bonus-not-wired-into-control' }
    if ($Ctl -notmatch 'SetControl\(c, WithBonus\(ControlFromDistance\(dist, lambda, cfg\), roadBonus\)\)') { return 'road-bonus-must-go-through-withbonus' }
    if ($Ctl -notmatch 'if \(bonus > RoadLink\.BonusCapTotal\) bonus = RoadLink\.BonusCapTotal;') { return 'withbonus-must-clamp-to-unified-cap' }
    # 「没有加成时远端可到 0」：WithBonus 不得引入地板（只允许 MinControl 那一道既有钳制）
    if ($Ctl -match 'bonus\s*\?\?\s*0\.05f')                              { return 'no-hidden-default-bonus' }

    # ── 8) ③ Frontiers 弱检测：只做文件探测，不 using / 不反射；只影响文案不影响行为 ──
    if ($Road -notmatch 'private static void ProbeFrontiersOnce\(\)')     { return 'frontiers-probe-missing' }
    if ($Road -notmatch '检测到 Frontiers（由它负责铺路），本模组只读取连通性') { return 'frontiers-log-branch-found-missing' }
    if ($Road -notmatch '未检测到 Frontiers（本模组不铺路，仅读取原版/他模组已存在的道路）') { return 'frontiers-log-branch-absent-missing' }
    if ($Road -match 'using\s+Frontiers')                                 { return 'must-not-reference-frontiers-namespace' }
    if ($Road -match 'Assembly\.Load|GetType\("Frontiers|Type\.GetType') { return 'must-not-reflect-third-party-types' }
    # 检测结果只能出现在日志/面板，不能参与控制力或贸易的数值
    if ($Road -match 'FrontiersDetected\s*\?[^;]*TradeFactor')           { return 'frontiers-must-not-change-numbers' }

    # ── 9) 面板文案 + 6 语言键齐全（Test-LocalizationCoverage 的同一口径）──
    $panel = Join-Path $Root 'UI\CityPanelKit.cs'
    if (-not (Test-Path -LiteralPath $panel -PathType Leaf)) { return 'city-panel-missing' }
    $panelText = [System.IO.File]::ReadAllText($panel, $utf8)
    foreach ($k in @('cabinet_city_road', 'cabinet_city_road_yes', 'cabinet_city_road_no',
                     'cabinet_city_road_by_frontiers', 'cabinet_city_road_by_vanilla')) {
        if ($panelText -notmatch [regex]::Escape($k)) { return ('panel-must-show:' + $k) }
    }
    foreach ($loc in @('ch.json', 'en.json', 'zh_tw.json', 'ru.json', 'de.json', 'ja.json')) {
        $lp = Join-Path (Join-Path $Root 'Locales') $loc
        if (-not (Test-Path -LiteralPath $lp -PathType Leaf)) { return ('locale-missing:' + $loc) }
        $lt = [System.IO.File]::ReadAllText($lp, $utf8)
        foreach ($k in @('cabinet_city_road', 'cabinet_city_road_yes', 'cabinet_city_road_no',
                         'cabinet_city_road_by_frontiers', 'cabinet_city_road_by_vanilla')) {
            if ($lt -notmatch ('"' + [regex]::Escape($k) + '"\s*:')) { return ('locale-key-missing:' + $loc + ':' + $k) }
        }
    }

    return ''
}

$violation = Get-RoadViolation $road $market $sources $ctl $schemaPath $configPath
if ($violation -ne '') {
    Write-Host "ROAD_LINK_RED: $violation"
    exit 1
}

function Test-Mutation {
    param([string]$Name, [string]$Road, [string]$Market, [string]$CtlText = $ctl)
    $v = Get-RoadViolation $Road $Market $sources $CtlText $schemaPath $configPath
    if ($v -eq '') {
        Write-Host "ROAD_LINK_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

# 变异 1：只读纪律 —— 我们自己去铺路（最严重的越界）
Test-Mutation 'tile-laying-reintroduced' ($road -replace '(?s)(internal static float TradeFactor)', 'private static void Lay(WorldTile t) { MapAction.createRoadTile(t); }`n`n        $1') $market

# 变异 1b：把铺路塞进市场侧（同样必须被抓）
Test-Mutation 'market-lays-tiles' $road ($market -replace '(?s)(RoadLink\.ComputeAll\(\);)', '$1 MapAction.createRoadTile(null);')

# 变异 1c：用 terraform 破坏地形
Test-Mutation 'terraform-reintroduced' ($road -replace '(?s)(internal static float TradeFactor)', 'private static void Fill(WorldTile t) { MapAction.terraformTile(t, TileLibrary.sand, null, TerraformLibrary.draw, false); }`n`n        $1') $market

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
Test-Mutation 'road-bonus-unwired' $road $market ($ctl -replace 'SetControl\(c, WithBonus\(ControlFromDistance\(dist, lambda, cfg\), roadBonus\)\)', 'SetControl(c, ControlFromDistance(dist, lambda, cfg))')

# 变异 7【②】：绕过统一封顶（另开一个上限 = 可以叠满 1.0）
Test-Mutation 'cap-0.60-bypassed' ($road -replace 'internal const float BonusCapTotal = 0\.60f', 'internal const float BonusCapTotal = 1.00f') $market

# 变异 7b【②】：加成改成"直接相加"，跳过 WithBonus 的封顶与钳制
Test-Mutation 'bonus-added-directly' $road $market ($ctl -replace 'SetControl\(c, WithBonus\(ControlFromDistance\(dist, lambda, cfg\), roadBonus\)\)', 'SetControl(c, ControlFromDistance(dist, lambda, cfg) + roadBonus)')

# 变异 8【③】：检测结果被拿去改数值（弱检测只许影响文案，不许影响行为）
Test-Mutation 'frontiers-detection-changed-behavior' ($road -replace 'if \(year == _lastYear\) return true;', 'if (FrontiersDetected && year == _lastYear) return true;') $market

# 变异 9【③】：改用反射探测第三方类型（我们不允许依赖它的类型）
Test-Mutation 'frontiers-probe-uses-reflection' ($road -replace 'private static void ProbeFrontiersOnce\(\)', 'private static void ProbeFrontiersOnce() { try { var t = System.Type.GetType("Frontiers.FrontiersMod"); } catch (Exception) { }') $market

# 变异 10【③】：反射探测之外，改用 using 引入第三方命名空间（同样禁止）
Test-Mutation 'frontiers-namespace-imported' ($road -replace '(?s)(namespace EconomyMod\.Core\.Control)', 'using Frontiers;`n`n$1') $market

Write-Host 'ROAD_LINK_GREEN: 只读原版 road_island（禁铺 tile）+ ①贸易运力因子 0.80 + ②控制力 +0.05 并入统一封顶 0.60 + ③Frontiers 弱检测（只影响日志/面板）+ 年度缓存 + 不加存档键/对外设置（13 mutations RED）'
exit 0
