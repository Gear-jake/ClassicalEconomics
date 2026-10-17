param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 【R5.4 王室专营契约】2026-10-17
#
# 机制（计划书 §二 R5.4）：国库自己下场做买卖（皇庄 / 皇店）。
#
#   收购（每年）：budget = min(国库 × royal_venture_share, 首都库存 × 国家价)
#                units  = floor(budget / 国家价)
#                城库 Deposit(units×价)；国库 Withdraw(同额)
#                **货也要走**：首都库存 -= units、皇店库存 += units
#   售出（城际结算，优先卖家）：买方城付 m → 国库；皇店库存 -= q、买方库存 += q
#   副作用：与民争利 ⇒ 每年 CabinetPressure += royal_venture_pressure
#
# 本门禁钉死：
#   1. **钱货各走一次**（既不造钱也不造货）：两条腿都必须有"实收复核 + 差额退回"，
#      收购必须同时扣首都库存、售出必须同时加买方库存；
#   2. 收购有**双重上限**：不超过国库×比例，也不超过首都库存价值；买不起 1 单位就不买；
#   3. 门控三开关缺一即一分钱不动、一件货不搬；
#   4. 接线顺序：皇庄收购在城际结算**之前**（这样皇店当年就是优先卖家）；
#   5. 皇店是优先卖家：市场里必须先卖皇店、卖完才轮到城市卖家；
#   6. 流水走独立类型 FlowKind.RoyalVenture（两条聚合路径都要算）。
#
# 含变异自证。
# ─────────────────────────────────────────────────────────────────────────────

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)

function Read-T([string]$rel) {
    $p = Join-Path $Root $rel
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { return $null }
    return [System.IO.File]::ReadAllText($p, $utf8)
}

$rv     = Read-T 'Core\Cabinet\RoyalVenture.cs'
$mkt    = Read-T 'Core\Market\NationalMarket.cs'
$annual = Read-T 'Core\Treasury\AnnualEconomy.cs'
$schema = Read-T 'Core\SaveSchema.cs'
$flow   = Read-T 'Core\Treasury\MoneyFlow.cs'
foreach ($pair in @(@('Core\Cabinet\RoyalVenture.cs', $rv), @('Core\Market\NationalMarket.cs', $mkt),
                    @('Core\Treasury\AnnualEconomy.cs', $annual), @('Core\SaveSchema.cs', $schema),
                    @('Core\Treasury\MoneyFlow.cs', $flow))) {
    if ([string]::IsNullOrWhiteSpace($pair[1])) { Write-Host "ROYAL_RED: missing $($pair[0])"; exit 1 }
}

function Strip-Comments([string]$s) {
    $s = [regex]::Replace($s, '(?s)/\*.*?\*/', '')
    return ($s -replace '(?m)//.*$', '')
}

function Get-Violation {
    param([string]$Rv, [string]$Mkt, [string]$Annual, [string]$Schema, [string]$Flow)

    # ── 1) 存档键：读 + 写都要有 ──
    if ($Schema -notmatch 'NationRoyalStock = "rb_nat_royal_stock"') { return 'schema-stock-key-missing' }
    if ($Schema -notmatch 'NationRoyalGood = "rb_nat_royal_good"') { return 'schema-good-key-missing' }
    if ($Rv -notmatch 'k\.data\.get\(SaveSchema\.NationRoyalStock') { return 'engine-must-read-the-stock-key' }
    if ($Rv -notmatch 'k\.data\.set\(SaveSchema\.NationRoyalStock') { return 'engine-must-write-the-stock-key' }
    if ($Rv -notmatch 'k\.data\.set\(SaveSchema\.NationRoyalGood') { return 'engine-must-write-the-good-key' }

    # ── 2) 三开关 ──
    if ($Rv -notmatch 'return c\.EconReworkEnabled && c\.RoyalVentureEnabled && c\.TreasuryEnabled;') {
        return 'must-require-all-three-switches'
    }

    # ── 3) 收购：双重上限 + 向下取整 ──
    if ($Rv -notmatch 'long affordable = cityStock \* \(long\)price;') { return 'buy-cap-by-city-stock-missing' }
    if ($Rv -notmatch 'long budget = Math\.Min\(share, affordable\);') { return 'buy-cap-by-treasury-share-missing' }
    if ($Rv -notmatch 'long units = budget / price;') { return 'units-must-round-down' }
    if ($Rv -notmatch 'if \(units <= 0L\) continue;') { return 'must-not-buy-when-units-are-zero' }

    # ── 4) 收购：钱货各走一次 + 实收复核 + 差额退回 ──
    if ($Rv -notmatch 'CityTreasury\.Deposit\(capital, \(int\)coins, FlowKind\.RoyalVenture, "皇庄收购:"') { return 'buy-must-pay-the-city' }
    if ($Rv -notmatch 'long spent = KingdomTreasury\.Withdraw\(k, got, FlowKind\.RoyalVenture, "皇庄收购:"') { return 'buy-must-withdraw-from-the-treasury' }
    if ($Rv -notmatch 'try \{ CityTreasury\.Withdraw\(capital, got - spent, FlowKind\.RoyalVenture, "皇庄收购:退款"\); \}') { return 'buy-shortfall-must-be-refunded' }
    if ($Rv -notmatch 'try \{ cData\.SpecialtyStock -= \(int\)paidUnits; \}') { return 'goods-must-leave-the-city' }
    if ($Rv -notmatch 'AddStock\(k, good, paidUnits\);') { return 'goods-must-enter-the-royal-shop' }
    if ($Rv -notmatch 'long paidUnits = spent / price;') { return 'goods-must-follow-the-money-actually-paid' }
    if ($Rv -notmatch 'MoneyFlow\.Record\(k, capital, spent, FlowKind\.RoyalVenture, good\)') { return 'buy-must-be-recorded' }
    if ($Rv -notmatch 'CabinetPressure\.Add\(k, pressure\)') { return 'royal-venture-must-raise-pressure' }

    # ── 5) 售出：优先卖家 + 守恒 + 货转移 ──
    if ($Rv -notmatch 'internal static long SellOnce\(Kingdom k, string specialtyId, City buyer, int price, float buyControl\)') { return 'SellOnce-missing' }
    if ($Rv -notmatch 'if \(!HasStockFor\(k, specialtyId\)\) return 0L;') { return 'sell-must-check-stock' }
    if ($Rv -notmatch 'if \(buyer == null \|\| buyer == k\.capital\) return 0L;') { return 'sell-must-not-sell-to-its-own-capital' }
    if ($Rv -notmatch 'int paid = CityTreasury\.Withdraw\(buyer, amount, FlowKind\.RoyalVenture, "皇店:" \+ specialtyId\);') { return 'sell-must-charge-the-buyer' }
    if ($Rv -notmatch 'long gotK = KingdomTreasury\.Deposit\(k, paid, FlowKind\.RoyalVenture, "皇店售出:" \+ specialtyId\);') { return 'sell-must-pay-the-treasury' }
    if ($Rv -notmatch 'try \{ CityTreasury\.Deposit\(buyer, \(int\)\(paid - gotK\), FlowKind\.RoyalVenture, "皇店:退款"\); \}') { return 'sell-shortfall-must-be-refunded' }
    if ($Rv -notmatch 'AddStock\(k, specialtyId, -qty\);') { return 'sell-must-decrement-the-royal-stock' }
    if ($Rv -notmatch 'try \{ CityEconomy\.Of\(buyer\)\.SpecialtyStock \+= qty; \}') { return 'sell-must-deliver-the-goods' }
    if ($Rv -notmatch 'MoneyFlow\.Record\(buyer, k, gotK, FlowKind\.RoyalVenture, specialtyId\)') { return 'sell-must-be-recorded' }
    if ($Rv -notmatch 'if \(next < 0L\) next = 0L;') { return 'stock-must-never-go-negative' }
    if ($Rv -notmatch 'if \(delta > 0L && code <= 0L\) return;') { return 'unknown-goods-must-be-refused' }

    # ── 6) 市场：皇店是**优先**卖家（必须先于城市卖家循环）──
    $iRoyal = $Mkt.IndexOf('RoyalVenture.HasStockFor(kingdom, def.Id)')
    $iCity = $Mkt.IndexOf('for (int s = 0; s < _supply.Count; s++)')
    if ($iRoyal -lt 0) { return 'market-must-let-the-royal-shop-sell' }
    if ($iCity -lt 0) { return 'market-city-seller-loop-not-found' }
    if ($iRoyal -gt $iCity) { return 'royal-shop-must-sell-before-city-sellers' }
    if ($Mkt -notmatch 'long royalPaid = RoyalVenture\.SellOnce\(kingdom, def\.Id, rBuyer, price, rControl\);') { return 'market-must-call-SellOnce' }
    if ($Mkt -notmatch 'LastYearRoyalSales \+= royalPaid;') { return 'market-must-count-royal-sales' }

    # ── 7) 管线顺序：收购在城际结算之前 ──
    $iBuy = $Annual.IndexOf('RoyalVenture.RunYear(year)')
    $iSettle = $Annual.IndexOf('NationalMarket.RunYear(year)')
    if ($iBuy -lt 0) { return 'annual-must-run-the-royal-venture' }
    if ($iSettle -lt 0) { return 'annual-market-call-not-found' }
    if ($iBuy -gt $iSettle) { return 'royal-purchase-must-run-before-the-market' }

    # ── 8) 流水类型 ──
    if ($Flow -notmatch '(?m)^\s*RoyalVenture,\s*$') { return 'flow-kind-royal-venture-missing' }
    if ($Flow -notmatch 'internal long RoyalIn;') { return 'aggregate-field-royal-in-missing' }
    if (([regex]::Matches($Flow, 'case FlowKind\.RoyalVenture: result\.RoyalIn \+= e\.Amount; break;')).Count -lt 2) {
        return 'royal-venture-must-be-aggregated-in-both-paths'
    }
    return ''
}

$rvC = Strip-Comments $rv; $mktC = Strip-Comments $mkt; $anC = Strip-Comments $annual; $scC = Strip-Comments $schema; $flC = Strip-Comments $flow
$violation = Get-Violation $rvC $mktC $anC $scC $flC
if ($violation -ne '') { Write-Host "ROYAL_RED: $violation"; exit 1 }
Write-Host 'ROYAL_GREEN: 皇庄收购（钱货各走一次 + 双重上限 + 实收复核/差额退回）+ 皇店优先卖家（买方→国库 + 交货）+ 与民争利涨民怨 + 三开关 + 独立流水类型 + 收购在市场之前'

$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$Rv, [string]$Mkt, [string]$Annual, [string]$Schema, [string]$Flow)
    $v = Get-Violation (Strip-Comments $Rv) (Strip-Comments $Mkt) (Strip-Comments $Annual) (Strip-Comments $Schema) (Strip-Comments $Flow)
    if ($v -eq '') {
        Write-Host "ROYAL_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

$rvC = Strip-Comments $rv; $mktC = Strip-Comments $mkt; $anC = Strip-Comments $annual; $scC = Strip-Comments $schema; $flC = Strip-Comments $flow
$greenV = Get-Violation $rvC $mktC $anC $scC $flC
if ($greenV -ne '') { Write-Host "ROYAL_RED: green anchors failed after comment stripping: $greenV"; exit 1 }

Test-Mutation 'stock-key-renamed'        $rv $mkt $annual ($schema -replace 'rb_nat_royal_stock', 'rb_nat_royal_stock_x') $flow
Test-Mutation 'stock-key-not-written'    ($rv -replace 'k\.data\.set\(SaveSchema\.NationRoyalStock', 'k.data.set("rb_nat_royal_stock_x"') $mkt $annual $schema $flow
Test-Mutation 'switch-trio-broken'       ($rv -replace 'c\.EconReworkEnabled && c\.RoyalVentureEnabled && c\.TreasuryEnabled;', 'c.RoyalVentureEnabled;') $mkt $annual $schema $flow
Test-Mutation 'treasury-cap-gone'        ($rv -replace 'long budget = Math\.Min\(share, affordable\);', 'long budget = affordable;') $mkt $annual $schema $flow
Test-Mutation 'stock-cap-gone'           ($rv -replace 'long budget = Math\.Min\(share, affordable\);', 'long budget = share;') $mkt $annual $schema $flow
Test-Mutation 'units-round-up'           ($rv -replace 'long units = budget / price;', 'long units = budget / price + 1;') $mkt $annual $schema $flow
Test-Mutation 'buy-money-not-reconciled' ($rv -replace 'long spent = KingdomTreasury\.Withdraw\(k, got, FlowKind\.RoyalVenture, "皇庄收购:" \+ good\);', 'long spent = KingdomTreasury.Withdraw(k, coins, FlowKind.RoyalVenture, "皇庄收购:" + good);') $mkt $annual $schema $flow
Test-Mutation 'goods-created-from-nothing' ($rv -replace 'try \{ cData\.SpecialtyStock -= \(int\)paidUnits; \}', '') $mkt $annual $schema $flow
Test-Mutation 'sell-delivers-nothing'    ($rv -replace 'try \{ CityEconomy\.Of\(buyer\)\.SpecialtyStock \+= qty; \}', '') $mkt $annual $schema $flow
Test-Mutation 'sell-to-own-capital'      ($rv -replace 'if \(buyer == null \|\| buyer == k\.capital\) return 0L;', '') $mkt $annual $schema $flow
Test-Mutation 'stock-can-go-negative'    ($rv -replace 'if \(next < 0L\) next = 0L;', '') $mkt $annual $schema $flow
Test-Mutation 'unknown-good-accepted'    ($rv -replace 'if \(delta > 0L && code <= 0L\) return;', '') $mkt $annual $schema $flow
Test-Mutation 'market-skips-royal-seller' ($rv) ($mkt -replace 'if \(RoyalVenture\.HasStockFor\(kingdom, def\.Id\)\)', 'if (false)') $annual $schema $flow
Test-Mutation 'royal-sells-after-cities' ($rv) $mkt ($annual -replace 'try \{ Core\.Cabinet\.RoyalVenture\.RunYear\(year\); \} catch \(System\.Exception\) \{ \}\r?\n\s*', '') $schema $flow
Test-Mutation 'flow-kind-removed'        $rv $mkt $annual $schema ($flow -replace 'RoyalVenture, //', 'Trade, //')
Test-Mutation 'aggregate-field-removed'  $rv $mkt $annual $schema ($flow -replace 'internal long RoyalIn;', '')

Write-Host ("ROYAL_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
