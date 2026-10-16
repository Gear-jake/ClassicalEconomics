param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

$ErrorActionPreference = 'Stop'

# ─────────────────────────────────────────────────────────────────────────────
# R3 本地市场门禁（结构 + 镜像）：
#
#   1. 定价公式：`基准价 × clamp((需求/供给) ^ 弹性, 下限, 上限)`，三个参数全部来自 config；
#   2. 供给兜底：库存 0 走 SupplyFloor（防除零/爆炸）；
#   3. 平滑：`旧值权重 × 旧价 + (1-权重) × 新价`，权重来自 config；
#   4. 需求按阶层加权（4 个权重键来自 config），拿不到阶层时退化为人均需求；
#   5. 年度批处理 + 缓存（写 CityEconomyData.LocalPriceFood），由年度主体在结算**之前**调用；
#   6. **镜像**：LocalMarket 是只读模块（不得出现任何改游戏状态的调用）；接管只在
#      `market_takeover` + 总开关 + 金库开关三者全开时生效；
#   7. 接管语义（用户拍板）：买不起**市价** → 跳过进食（挨饿），不回原版（否则按旧价漏价）；
#      接管后原回补后缀必须被抑制（__state = -1），否则同一笔钱进两次城库。
#
# 含变异测试：删兜底 / clamp 写死 / 平滑写死 / 接管无条件 / 去掉回补抑制 /
#             买不起时回原版 / 只读模块写游戏状态 / 定价排在结算之后 → 必须 RED。
# ─────────────────────────────────────────────────────────────────────────────

$utf8 = New-Object System.Text.UTF8Encoding($false)

$marketPath = Join-Path $Root 'Core\Market\LocalMarket.cs'
$patchPath  = Join-Path $Root 'Core\Patches\PatchFoodPayment.cs'
$annualPath = Join-Path $Root 'Core\Treasury\AnnualEconomy.cs'
$cfgPath    = Join-Path $Root 'default_config.json'
foreach ($p in @($marketPath, $patchPath, $annualPath, $cfgPath)) {
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) {
        Write-Host "LOCAL_MARKET_RED: missing $p"
        exit 1
    }
}

$market = [System.IO.File]::ReadAllText($marketPath, $utf8)
$patch  = [System.IO.File]::ReadAllText($patchPath, $utf8)
$annual = [System.IO.File]::ReadAllText($annualPath, $utf8)
$cfg    = [System.IO.File]::ReadAllText($cfgPath, $utf8)

function Get-MarketViolation {
    param([string]$Market, [string]$Patch, [string]$Annual, [string]$Cfg)

    if ([string]::IsNullOrWhiteSpace($Market)) { return 'market-source-missing' }

    # ── 1) 公式与参数来源 ──
    if (-not [regex]::IsMatch($Market, 'internal static bool ComputeAll\(\)'))       { return 'missing-ComputeAll-entry' }
    if (-not [regex]::IsMatch($Market, 'demand / supply'))                            { return 'formula-missing-demand-over-supply' }
    if (-not [regex]::IsMatch($Market, 'Mathf\.Pow\(demand / supply, cfg\.MarketElasticity\)')) { return 'elasticity-not-from-config' }
    if (-not [regex]::IsMatch($Market, 'cfg\.MarketPriceMin'))                        { return 'price-min-not-from-config' }
    if (-not [regex]::IsMatch($Market, 'cfg\.MarketPriceMax'))                        { return 'price-max-not-from-config' }
    if (-not [regex]::IsMatch($Market, 'Mathf\.Clamp\('))                             { return 'missing-clamp' }
    if (-not [regex]::IsMatch($Market, 'cfg\.MarketFoodBaseCost'))                    { return 'base-cost-not-from-config' }

    # ── 2) 供给兜底 ──
    if (-not [regex]::IsMatch($Market, 'internal const float SupplyFloor'))           { return 'missing-supply-floor-const' }
    if (-not [regex]::IsMatch($Market, 'supply < SupplyFloor \? SupplyFloor : supply')) { return 'supply-floor-not-applied' }
    if (-not [regex]::IsMatch($Market, 'countFoodTotal\(\)'))                         { return 'supply-not-read-from-city-food-stock' }

    # ── 3) 平滑 ──
    if (-not [regex]::IsMatch($Market, 'cfg\.MarketSmoothOld'))                       { return 'smooth-weight-not-from-config' }
    if (-not [regex]::IsMatch($Market, 'smooth \* old \+ \(1f - smooth\) \* raw'))    { return 'smoothing-formula-missing' }

    # ── 4) 需求按阶层加权 ──
    foreach ($k in 'MarketDemandFoodBase','MarketDemandNoble','MarketDemandBurgher','MarketDemandCommoner','MarketDemandSoldier') {
        if (-not [regex]::IsMatch($Market, "cfg\.$k")) { return "demand-weight-not-from-config-$k" }
    }
    if (-not [regex]::IsMatch($Market, 'EstateProfile\.Noble|EstatePop'))             { return 'demand-not-estate-aware' }
    if (-not [regex]::IsMatch($Market, 'getPopulationPeople\(\)'))                    { return 'missing-fallback-demand-from-population' }

    # ── 5) 年度缓存 + 调用位置（必须在结算之前）──
    if (-not [regex]::IsMatch($Market, 'data\.LocalPriceFood = '))                    { return 'price-not-cached-into-CityEconomyData' }
    $mMarket = [regex]::Match($Annual, 'LocalMarket\.ComputeAll\(\)')
    $mSettle = [regex]::Match($Annual, 'TreasuryEngine\.Settle\(')
    if (-not $mMarket.Success) { return 'annual-entry-does-not-compute-market-price' }
    if (-not $mSettle.Success) { return 'annual-entry-does-not-settle' }
    if ($mMarket.Index -gt $mSettle.Index) { return 'market-price-must-be-computed-before-settle' }

    # ── 6) 镜像：定价模块只读，不得出现任何写游戏状态的调用 ──
    if ([regex]::IsMatch($Market, '\.(spendMoney|addMoney|addResources|addResourcesToRandomStockpile|takeAllOwnLoot|giveAllLootAndMoney|eatFoodItem)\s*\(')) {
        return 'market-module-must-be-read-only'
    }
    if ([regex]::IsMatch($Market, 'Treasury\.(Deposit|Withdraw)|CityTreasury\.(Deposit|Withdraw)')) {
        return 'market-module-must-not-touch-treasury'
    }
    # 开关门控（镜像承诺：关掉 market 就一步不进）
    if (-not [regex]::IsMatch($Market, 'if \(!cfg\.EconReworkEnabled \|\| !cfg\.MarketEnabled\) return false;')) {
        return 'missing-market-switch-guard'
    }

    # ── 7) 接管路径 ──
    if (-not [regex]::IsMatch($Patch, 'TakeoverEnabled\(\)'))                          { return 'missing-takeover-guard' }
    if (-not [regex]::IsMatch($Patch, 'cfg\.EconReworkEnabled && cfg\.TreasuryEnabled && cfg\.MarketTakeover')) {
        return 'takeover-guard-must-require-all-three-switches'
    }
    if (-not [regex]::IsMatch($Patch, 'EatFoodTakeoverPrefix'))                         { return 'missing-takeover-prefix' }
    if (-not [regex]::IsMatch($Patch, 'if \(!pActor\.hasEnoughMoney\(price\)\)'))       { return 'takeover-missing-affordability-check' }
    # 买不起必须跳过进食（返回 false），不许回原版按旧价扣款
    $mAfford = [regex]::Match($Patch, 'if \(!pActor\.hasEnoughMoney\(price\)\)\s*\{(?<body>[\s\S]{0,200}?)\}')
    if (-not $mAfford.Success) { return 'cannot-locate-affordability-branch' }
    if (-not [regex]::IsMatch($mAfford.Groups['body'].Value, 'return false;'))          { return 'cannot-afford-must-skip-eating-not-fall-back-to-vanilla' }
    # 接管后必须抑制原回补（__state = -1），否则同一笔钱入城库两次
    if (-not [regex]::IsMatch($Patch, '__state = -1;'))                                 { return 'takeover-must-suppress-legacy-refund' }
    if (-not [regex]::IsMatch($Patch, 'pActor\.spendMoney\(price\)'))                    { return 'takeover-must-charge-market-price' }
    # 市场接管开关默认必须为关（镜像期铁律）
    if (-not [regex]::IsMatch($Cfg, '"Id":\s*"market_takeover"[\s\S]{0,400}?"BoolVal":\s*false')) {
        return 'market_takeover-must-default-to-false'
    }
    return ''
}

$violation = Get-MarketViolation $market $patch $annual $cfg
if ($violation -ne '') {
    Write-Host "LOCAL_MARKET_RED: $violation"
    exit 1
}

function Test-Mutation {
    param([string]$Name, [string]$Market, [string]$Patch, [string]$Annual, [string]$Cfg)
    $v = Get-MarketViolation $Market $Patch $Annual $Cfg
    if ($v -eq '') {
        Write-Host "LOCAL_MARKET_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

$defM = $market; $defP = $patch; $defA = $annual; $defC = $cfg

Test-Mutation 'supply-floor-removed' ($defM -replace 'supply < SupplyFloor \? SupplyFloor : supply', 'supply') $defP $defA $defC
Test-Mutation 'clamp-hardcoded' ($defM -replace 'cfg\.MarketPriceMin > 0f \? cfg\.MarketPriceMin : 0\.05f', '0.3f') $defP $defA $defC
Test-Mutation 'smooth-weight-hardcoded' ($defM -replace 'cfg\.MarketSmoothOld', '0.7f') $defP $defA $defC
Test-Mutation 'market-switch-guard-removed' ($defM -replace 'if \(!cfg\.EconReworkEnabled \|\| !cfg\.MarketEnabled\) return false;', '') $defP $defA $defC
Test-Mutation 'takeover-unconditional' $defM ($defP -replace 'cfg\.EconReworkEnabled && cfg\.TreasuryEnabled && cfg\.MarketTakeover', 'true') $defA $defC
Test-Mutation 'refund-suppression-removed' $defM ($defP -replace '__state = -1;', '') $defA $defC
Test-Mutation 'cannot-afford-falls-back-to-vanilla' $defM ($defP -replace 'return false;              // 买不起市价 → 挨饿', 'return true;') $defA $defC
Test-Mutation 'market-module-writes-game-state' ($defM -replace 'data\.LocalPriceFood = ', 'World.world.cities.get(1L).addResourcesToRandomStockpile("gold", 1); data.LocalPriceFood = ') $defP $defA $defC
$swapped = $defA.Replace('Core.Market.LocalMarket.ComputeAll();', '@@M@@').Replace('TreasuryEngine.Settle(controlComputed);', 'Core.Market.LocalMarket.ComputeAll();').Replace('@@M@@', 'TreasuryEngine.Settle(controlComputed);')
Test-Mutation 'price-computed-after-settle' $defM $defP $swapped $defC
Test-Mutation 'takeover-defaults-on' $defM $defP $defA ($defC -replace '("Id":\s*"market_takeover"[\s\S]{0,400}?"BoolVal":\s*)false', '${1}true')

Write-Host 'LOCAL_MARKET_GREEN: supply/demand pricing from config + floor + smoothing + estate-weighted demand + annual cached price before settle + read-only module + gated takeover with no price leak (10 mutations RED)'
exit 0
