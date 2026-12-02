param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

$ErrorActionPreference = 'Stop'

# ─────────────────────────────────────────────────────────────────────────────
# R1 守恒门禁（**本里程碑的核心承诺**）：货币只转移，不凭空产生。
#
# 保护的不变量：
#   1. 金库读写封装自带"非负 + 不透支"保护：
#      · 入账前 `amount <= 0` 直接返回；· 出账实付 = min(想要, 余额)；
#      · 实收/实付按**前后差值**计量（原版仓库有上限、可能只收下一部分）；
#   2. **每条流动只记一次账**：补丁走 金库封装，封装内部调 `MoneyFlow.Record`；
#      补丁自己**不得**再调一次（重复记账会让"本年流入"虚高，进而多提内帑/多算进贡）；
#   3. **分配一律用补数形式**：`toTreasury = tax - leaderCut` / `toTreasury = estate - toFamily`
#      —— 两边之和恒等于总额，任何一处改动都不会造钱或漏钱；
#   4. 比例全部来自配置（`leader_cut` / `inherit_family_rate`），源码里不得出现硬编码比例。
#
# 含变异测试：漏 10% / 删非负保护 / 删记账 / 重复记账 / 不按余额截断 → 必须 RED。
# ─────────────────────────────────────────────────────────────────────────────

$utf8 = New-Object System.Text.UTF8Encoding($false)
$singleline = [System.Text.RegularExpressions.RegexOptions]::Singleline

function Read-RepoText {
    param([string]$RelativePath)
    $path = Join-Path $Root $RelativePath
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { return $null }
    return [System.IO.File]::ReadAllText($path, $utf8)
}

function New-State {
    return @{
        CityTreasury    = Read-RepoText 'Core\Treasury\CityTreasury.cs'
        KingdomTreasury = Read-RepoText 'Core\Treasury\KingdomTreasury.cs'
        TaxFlow         = Read-RepoText 'Core\Patches\PatchTaxFlow.cs'
        FoodPayment     = Read-RepoText 'Core\Patches\PatchFoodPayment.cs'
        Inheritance     = Read-RepoText 'Core\Patches\PatchInheritance.cs'
        TreasuryEngine  = Read-RepoText 'Core\Treasury\TreasuryEngine.cs'
        MoneyFlow       = Read-RepoText 'Core\Treasury\MoneyFlow.cs'
        Annual          = Read-RepoText 'Core\Treasury\AnnualEconomy.cs'
    }
}

function Get-ConservationViolation {
    param($State)

    foreach ($k in @('CityTreasury', 'KingdomTreasury', 'TaxFlow', 'FoodPayment', 'Inheritance', 'TreasuryEngine', 'MoneyFlow', 'Annual')) {
        if ([string]::IsNullOrWhiteSpace($State[$k])) { return "missing-file-or-empty: $k" }
    }

    # ---- 1) 入账非负保护 + 出账按余额截断（城市金库）----
    if (-not [regex]::IsMatch($State.CityTreasury, 'if \(c == null \|\| amount <= 0\) return 0;')) {
        return 'city-deposit-missing-non-positive-guard'
    }
    if (-not [regex]::IsMatch($State.CityTreasury, 'int asked = want > before \? before : \(int\)want;')) {
        return 'city-withdraw-not-clamped-to-balance'
    }
    if (-not [regex]::IsMatch($State.CityTreasury, 'int paid = before - after;')) {
        return 'city-withdraw-not-measured-by-delta'
    }
    # ---- 王国金库同款保护 ----
    if (-not [regex]::IsMatch($State.KingdomTreasury, 'if \(amount <= 0L\) return current;')) {
        return 'kingdom-deposit-missing-non-positive-guard'
    }
    if (-not [regex]::IsMatch($State.KingdomTreasury, 'long paid = want < balance \? want : balance;')) {
        return 'kingdom-withdraw-not-clamped-to-balance'
    }

    # ---- 2) 记账只在一个地方发生（同一笔钱不得记两次）----
    if (-not [regex]::IsMatch($State.CityTreasury, 'MoneyFlow\.Record\(')) { return 'city-treasury-never-records-flow' }
    if (-not [regex]::IsMatch($State.KingdomTreasury, 'MoneyFlow\.Record\(')) { return 'kingdom-treasury-never-records-flow' }
    # 全额入金库的两条流动（税 / 消费）：封装已记账，补丁不得自己再记一次
    foreach ($flow in @('TaxFlow', 'FoodPayment')) {
        if ([regex]::IsMatch($State[$flow], 'MoneyFlow\.Record\(')) {
            return "flow-patch-records-twice (treasury wrapper already records): $flow"
        }
    }
    # 遗产：给家人的那一份不经过金库封装，必须由补丁自己记 —— 但只能记"家人份额"；
    # 记整笔遗产会把入金库的那一份重复计入金库年流入（进而多提内帑）
    if (-not [regex]::IsMatch($State.Inheritance, 'MoneyFlow\.Record\(deceased, heir, paid, FlowKind\.Inheritance,')) {
        return 'inheritance-family-share-not-recorded'
    }
    if ([regex]::IsMatch($State.Inheritance, ', (estate|share|toFamily), FlowKind\.Inheritance')) {
        return 'inheritance-records-whole-estate (double counts the treasury share)'
    }
    # 三条流动都必须真的把收入交给金库封装
    if (-not [regex]::IsMatch($State.TaxFlow, 'CityTreasury\.Deposit\(')) { return 'tax-flow-does-not-deposit-to-city-treasury' }
    if (-not [regex]::IsMatch($State.FoodPayment, 'CityTreasury\.Deposit\(')) { return 'food-payment-does-not-deposit-to-city-treasury' }
    if (-not [regex]::IsMatch($State.Inheritance, 'CityTreasury\.Deposit\(|KingdomTreasury\.Deposit\(')) { return 'inheritance-does-not-deposit-to-any-treasury' }

    # ---- 3) 补数形式的分配 ----
    if (-not [regex]::IsMatch($State.TaxFlow, 'int toTreasury = tax - leaderCut;')) {
        return 'tax-split-not-complementary (must be tax - leaderCut)'
    }
    if (-not [regex]::IsMatch($State.Inheritance, 'long toTreasury = estate - toFamily;')) {
        return 'estate-split-not-complementary (must be estate - toFamily)'
    }

    # ---- 4) 比例来自配置，不得硬编码 ----
    if (-not [regex]::IsMatch($State.TaxFlow, 'UnrestConfig\.Instance\.LeaderCut')) {
        return 'leader-cut-not-from-config'
    }
    if ([regex]::IsMatch($State.TaxFlow, '0\.8f|0\.2f')) { return 'leader-cut-hardcoded-literal' }
    if (-not [regex]::IsMatch($State.Inheritance, 'UnrestConfig\.Instance\.InheritFamilyRate')) {
        return 'inherit-rate-not-from-config'
    }
    if ([regex]::IsMatch($State.Inheritance, '0\.7f')) { return 'inherit-rate-hardcoded-literal' }

    # ---- 5) 进贡基数是"年流入"而不是"城库余额"（防抽干存量）----
    if (-not [regex]::IsMatch($State.TreasuryEngine, 'CityTreasury\.AnnualTaxInflow\(city\)')) {
        return 'tribute-base-is-not-annual-inflow'
    }
    if ([regex]::IsMatch($State.TreasuryEngine, 'tribute\s*=\s*CityTreasury\.Get\(')) {
        return 'tribute-base-uses-vault-balance (would drain the stock)'
    }

    # ---- 6) 可观测性：六条流动必须在年度 verbose 汇总里逐项可见 ----
    # （验收要求"实机 verbose 流动日志"覆盖税 / 工资 / 进贡 / 遗产 / 消费；消费的收款方是**城市**，
    #   按王国 id 匹配的 Aggregate 统计不到，必须走 AggregateWorld。）
    if (-not [regex]::IsMatch($State.MoneyFlow, 'internal static KingdomFlowYear AggregateWorld\(\)')) {
        return 'moneyflow-missing-world-aggregate'
    }
    if (-not [regex]::IsMatch($State.Annual, 'MoneyFlow\.AggregateWorld\(\)')) {
        return 'annual-summary-not-using-world-aggregate'
    }
    foreach ($label in @('税=', '消费=', '遗产=', '进贡=', '工资=', '内帑=')) {
        if (-not $State.Annual.Contains($label)) { return "annual-flow-summary-missing: $label" }
    }

    return ''
}

$state = New-State
$violation = Get-ConservationViolation $state
if ($violation -ne '') {
    Write-Host "TREASURY_CONSERVATION_RED: $violation"
    exit 1
}

function Test-Mutation {
    param([string]$Name, $Mutated)
    $v = Get-ConservationViolation $Mutated
    if ($v -eq '') {
        Write-Host "TREASURY_CONSERVATION_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

# M1：分配改成两个独立比例（漏 10% = 造钱/漏钱）
$m1 = New-State
$m1.TaxFlow = $m1.TaxFlow.Replace('int toTreasury = tax - leaderCut;', 'int toTreasury = (int)(tax * 0.9f);')
Test-Mutation 'split-no-longer-complementary' $m1

# M2：删掉入账的非负保护
$m2 = New-State
$m2.CityTreasury = $m2.CityTreasury.Replace('if (c == null || amount <= 0) return 0;', 'if (c == null) return 0;')
Test-Mutation 'city-deposit-guard-removed' $m2

# M3：出账不按余额截断（可能透支 = 造钱）
$m3 = New-State
$m3.CityTreasury = $m3.CityTreasury.Replace('int asked = want > before ? before : (int)want;', 'int asked = (int)want;')
Test-Mutation 'withdraw-not-clamped' $m3

# M4：金库封装不再记账（流动消失）
$m4 = New-State
$m4.CityTreasury = [regex]::Replace($m4.CityTreasury, 'MoneyFlow\.Record\(', 'NoRecord(')
Test-Mutation 'city-treasury-record-removed' $m4

# M5：补丁自己再记一次账（重复记账）
$m5 = New-State
$m5.TaxFlow = $m5.TaxFlow.Replace('int added = CityTreasury.Deposit(city, toTreasury, FlowKind.Tax, "tax_80");',
    'int added = CityTreasury.Deposit(city, toTreasury, FlowKind.Tax, "tax_80"); MoneyFlow.Record(pActor, city, toTreasury, FlowKind.Tax, "tax_80");')
Test-Mutation 'flow-recorded-twice' $m5

# M7：遗产把"整笔遗产"记进流水（金库那一份被重复计入金库年流入）
$m7 = New-State
$m7.Inheritance = $m7.Inheritance.Replace(
    'MoneyFlow.Record(deceased, heir, paid, FlowKind.Inheritance,',
    'MoneyFlow.Record(deceased, heir, share, FlowKind.Inheritance,')
Test-Mutation 'inheritance-records-whole-estate' $m7

# M6：进贡基数改成城库余额（抽干存量）
$m6 = New-State
$m6.TreasuryEngine = $m6.TreasuryEngine.Replace('long inflow = CityTreasury.AnnualTaxInflow(city);',
    'long inflow = CityTreasury.Get(city);')
Test-Mutation 'tribute-base-switched-to-balance' $m6

# M8：年度汇总里抹掉"消费"（F7/F8 在实机日志里就变得不可观测 = 验收证据消失）
$m8 = New-State
$m8.Annual = $m8.Annual.Replace('+ " 消费=" + flow.ConsumptionOut', '')
Test-Mutation 'consumption-hidden-from-summary' $m8

Write-Host 'TREASURY_CONSERVATION_GREEN: non-negative guards + delta accounting + single recording point + complementary splits + inflow-based tribute + six-flow yearly observability (8 mutations RED)'
exit 0
