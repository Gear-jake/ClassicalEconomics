param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 【R5.2 专营令契约】2026-10-17
#
# 机制（计划书 §二 R5.2）：每国可对**一种特产**下专营令；该国该特产的每笔城际成交额 m 里，
#   卖方城实收 = m × (1-r)、国库实收 = m × r（r = monopoly_rate，默认 0.15，钳 [0, 0.5]）。
#
# 本门禁钉死的三条铁律：
#   1. **守恒**：这是"拆同一笔钱"，不是造钱 ——
#      Withdraw(买方城, m) == Deposit(卖方城, m×(1-r)) + Deposit(国库, m×r)；
#      两笔存入都要用"余额差"复核实收，对不上就把差额**退回买方**；
#   2. **零改道两端点**：未设专营令 / 开关关闭 / rate=0 ⇒ 一分钱都不改道
#      （等价于 R4 行为逐笔一致）；
#   3. **与民争利要付代价**：被专营特产的生产城所在国每年民怨上升 monopoly_pressure。
#
# 另：本工程**明令禁止**从城市反查王国（`City.kingdom` 是 internal）⇒ 王国对象必须由
# RunYear 传进 SettleKingdom，不许出现 GetCityKingdom / .kingdom 之类的反查。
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

$nm    = Read-T 'Core\Cabinet\NationMonopoly.cs'
$mkt   = Read-T 'Core\Market\NationalMarket.cs'
$flow  = Read-T 'Core\Treasury\MoneyFlow.cs'
$schema= Read-T 'Core\SaveSchema.cs'
$mirror= Read-T 'Core\Cabinet\CabinetEconomy.cs'
foreach ($pair in @(@('Core\Cabinet\NationMonopoly.cs', $nm), @('Core\Market\NationalMarket.cs', $mkt),
                    @('Core\Treasury\MoneyFlow.cs', $flow), @('Core\SaveSchema.cs', $schema),
                    @('Core\Cabinet\CabinetEconomy.cs', $mirror))) {
    if ([string]::IsNullOrWhiteSpace($pair[1])) { Write-Host "MONOPOLY_RED: missing $($pair[0])"; exit 1 }
}

function Strip-Comments([string]$s) {
    $s = [regex]::Replace($s, '(?s)/\*.*?\*/', '')
    return ($s -replace '(?m)//.*$', '')
}
function Get-Violation {
    param([string]$Nm, [string]$Mkt, [string]$Flow, [string]$Schema, [string]$Mirror)

    # ── 1) 存档键 ──
    if ($Schema -notmatch 'NationMonopoly\s*=\s*"rb_nat_monopoly"') { return 'schema-key-missing' }
    if ($Nm -notmatch 'SaveSchema\.NationMonopoly') { return 'engine-must-use-the-schema-key' }
    if ($Nm -notmatch 'k\.data\.get\(SaveSchema\.NationMonopoly') { return 'engine-must-read-the-key' }
    if ($Nm -notmatch 'k\.data\.set\(SaveSchema\.NationMonopoly') { return 'engine-must-write-the-key' }

    # ── 2) 三个门槛 ──
    if ($Nm -notmatch 'c\.EconReworkEnabled && c\.MonopolyEnabled && c\.TreasuryEnabled') { return 'engine-must-require-all-three-switches' }
    if ($Nm -notmatch 'public|internal static bool Enabled\(\)') { return 'Enabled-missing' }

    # ── 3) 费率钳位 + 抽成边界 ──
    if ($Nm -notmatch 'if \(r > 0\.5f\) r = 0\.5f;') { return 'rate-must-clamp-to-0.5' }
    if ($Nm -notmatch 'if \(r < 0f\) r = 0f;') { return 'rate-must-clamp-to-0' }
    if ($Nm -notmatch 'if \(!active \|\| amount <= 0L\) return 0L;') { return 'cut-must-be-zero-when-inactive' }
    if ($Nm -notmatch 'if \(cut > amount\) cut = amount;') { return 'cut-must-never-exceed-the-amount' }

    # ── 4) 市场拆账：守恒 + 退款 + 记账 + 民怨 ──
    if ($Mkt -notmatch 'SettleKingdom\(kingdom, cities, perCity, factor, maxMult\)') { return 'kingdom-must-be-passed-into-SettleKingdom' }
    if ($Mkt -notmatch 'private static void SettleKingdom\(Kingdom kingdom, List<City> group') { return 'SettleKingdom-must-take-the-kingdom' }
    $mktCode = Strip-Comments $Mkt
    if ($mktCode -match 'GetCityKingdom\(') { return 'must-not-reverse-lookup-kingdom-from-city' }
    if ($mktCode -match '\b(city|seller|buyer|group)\s*\.\s*kingdom\b') { return 'must-not-reverse-lookup-kingdom-from-city' }
    if ($Mkt -notmatch 'bool monopolyOn = NationMonopoly\.IsActiveFor\(kingdom, def\.Id\);') { return 'market-must-ask-the-engine-per-kingdom' }
    if ($Mkt -notmatch 'long cut = NationMonopoly\.CutOf\(paid, monopolyOn\);') { return 'market-must-compute-the-cut' }
    if ($Mkt -notmatch 'long toSeller = paid - cut;') { return 'seller-gets-the-amount-minus-the-cut' }
    if ($Mkt -notmatch 'CityTreasury\.Deposit\(seller, \(int\)toSeller, FlowKind\.Trade') { return 'seller-deposit-must-use-the-split' }
    if ($Mkt -notmatch 'KingdomTreasury\.Deposit\(kingdom, cut, FlowKind\.Monopoly') { return 'treasury-deposit-must-use-the-cut' }
    if ($Mkt -notmatch 'CityTreasury\.Deposit\(buyer, \(int\)\(toSeller - got\), FlowKind\.Trade, "特产:退款"\)') { return 'seller-shortfall-must-be-refunded-to-the-buyer' }
    if ($Mkt -notmatch 'CityTreasury\.Deposit\(buyer, \(int\)\(cut - gotK\), FlowKind\.Monopoly, "专营:退款"\)') { return 'treasury-shortfall-must-be-refunded-to-the-buyer' }
    if ($Mkt -notmatch 'MoneyFlow\.Record\(buyer, kingdom, cut, FlowKind\.Monopoly, def\.Id\)') { return 'monopoly-must-be-recorded-with-its-own-flow-kind' }
    if ($Mkt -notmatch 'CabinetPressure\.Add\(kingdom, \(int\)Math\.Round\(NationMonopoly\.PressurePerCity\(\)\)\)') { return 'monopoly-must-raise-pressure' }
    if ($Mkt -notmatch 'LastYearMonopolyCut \+= cut;') { return 'yearly-monopoly-volume-must-be-counted' }

    # ── 5) 记账通道 ──
    if ($Flow -notmatch 'Monopoly,   //') { return 'flow-kind-monopoly-missing' }
    if ($Flow -notmatch 'internal long MonopolyIn;') { return 'aggregate-field-monopoly-in-missing' }
    if (([regex]::Matches($Flow, 'case FlowKind\.Monopoly: result\.MonopolyIn \+= e\.Amount; break;')).Count -lt 2) {
        return 'monopoly-must-be-aggregated-in-both-paths'
    }

    # ── 6) 镜像：读真实专营令，且只读 ──
    if ($Mirror -notmatch 'row\.MonopolyId = NationMonopoly\.Of\(k\);') { return 'mirror-must-read-the-real-monopoly' }
    if ($Mirror -match 'data\.set\(SaveSchema\.NationMonopoly') { return 'mirror-must-not-write-the-monopoly-key' }
    if ($Mirror -match 'CityTreasury\.(Deposit|Withdraw)\(|KingdomTreasury\.(Deposit|Withdraw)\(') { return 'mirror-must-remain-read-only' }

    return ''
}

$violation = Get-Violation $nm $mkt $flow $schema $mirror
if ($violation -ne '') { Write-Host "MONOPOLY_RED: $violation"; exit 1 }
Write-Host 'MONOPOLY_GREEN: 拆同一笔钱（卖方 m×(1-r) + 国库 m×r）+ 差额退款 + 三门槛 + 费率钳 [0,0.5] + 逐笔民怨 + 零改道两端点 + 镜像只读'

$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$Nm, [string]$Mkt, [string]$Flow, [string]$Schema, [string]$Mirror)
    $v = Get-Violation $Nm $Mkt $Flow $Schema $Mirror
    if ($v -eq '') {
        Write-Host "MONOPOLY_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

Test-Mutation 'schema-key-renamed'        $nm $mkt $flow ($schema -replace 'rb_nat_monopoly', 'rb_nat_monopoly_x') $mirror
Test-Mutation 'engine-stops-reading-key'  ($nm -replace 'k\.data\.get\(SaveSchema\.NationMonopoly', 'k.data.get("rb_nat_monopoly_x"') $mkt $flow $schema $mirror
Test-Mutation 'engine-stops-writing-key'  ($nm -replace 'k\.data\.set\(SaveSchema\.NationMonopoly', 'k.data.set("rb_nat_monopoly_x"') $mkt $flow $schema $mirror
Test-Mutation 'switch-trio-broken'        ($nm -replace 'c\.EconReworkEnabled && c\.MonopolyEnabled && c\.TreasuryEnabled', 'c\.MonopolyEnabled') $mkt $flow $schema $mirror
Test-Mutation 'rate-upper-clamp-gone'     ($nm -replace 'if \(r > 0\.5f\) r = 0\.5f;', '') $mkt $flow $schema $mirror
Test-Mutation 'cut-can-exceed-amount'     ($nm -replace 'if \(cut > amount\) cut = amount;', '') $mkt $flow $schema $mirror
Test-Mutation 'split-gone'                $nm ($mkt -replace 'long toSeller = paid - cut;', 'long toSeller = paid;') $flow $schema $mirror
Test-Mutation 'treasury-leg-gone'         $nm ($mkt -replace 'KingdomTreasury\.Deposit\(kingdom, cut, FlowKind\.Monopoly', 'KingdomTreasury.Deposit(kingdom, 0, FlowKind.Monopoly') $flow $schema $mirror
Test-Mutation 'no-refund-on-shortfall'    $nm ($mkt -replace 'CityTreasury\.Deposit\(buyer, \(int\)\(cut - gotK\), FlowKind\.Monopoly, "专营:退款"\);', '') $flow $schema $mirror
Test-Mutation 'pressure-gone'             $nm ($mkt -replace 'CabinetPressure\.Add\(kingdom, \(int\)Math\.Round\(NationMonopoly\.PressurePerCity\(\)\)\);', '') $flow $schema $mirror
Test-Mutation 'kingdom-reverse-lookup'    $nm ($mkt -replace 'bool monopolyOn = NationMonopoly\.IsActiveFor\(kingdom, def\.Id\);', 'bool monopolyOn = false; var kk = GetCityKingdom(seller);') $flow $schema $mirror
Test-Mutation 'flow-kind-removed'         $nm $mkt ($flow -replace 'Monopoly,   //', 'Trade,   //') $schema $mirror
Test-Mutation 'aggregate-field-removed'   $nm $mkt ($flow -replace 'internal long MonopolyIn;', '') $schema $mirror
Test-Mutation 'mirror-stops-reading'      $nm $mkt $flow $schema ($mirror -replace 'row\.MonopolyId = NationMonopoly\.Of\(k\);', 'row.MonopolyId = null;')
# 【Wave1 · 1-D】RoyalBudget 已随国债/皇店移除，镜像不再有该字段；改用仍存在的 MonopolyId 做"镜像越权写入"变异。
Test-Mutation 'mirror-starts-writing'     $nm $mkt $flow $schema ($mirror -replace 'row\.MonopolyId = NationMonopoly\.Of\(k\);', 'row.MonopolyId = NationMonopoly.Of(k); k.data.set(SaveSchema.NationMonopoly, 1L);')

Write-Host ("MONOPOLY_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
