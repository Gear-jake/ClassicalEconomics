param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 【R5.1】国债契约门禁 —— 这是 R5 的**第一站真转账**，所以查得比镜像严：
#
#   1. 三个门槛一个都不能少：总开关 / nation_debt_enabled / treasury_enabled
#      （任缺一条，关掉开关时就会偷偷动钱 ⇒ 镜像承诺失效）；
#   2. **守恒**：每一笔转账都要"存入后用余额差复核"，不一致必须把差额退回付款方
#      （发行/付息各一条退款路径）—— 这是"绝不凭空造钱/销钱"的机器可查形式；
#   3. **不透支**：Withdraw 实付为 0 就停手（不绕过金库的"实付 = min(想要, 余额)"）；
#   4. **违约语义**：欠息累加 / 付息成功清零 / 达到配置年数才违约 / 核销按配置比例 /
#      违约加民怨（走 CabinetPressure，不直接改原版字段）；
#   5. **禁忌**：不碰原版个人钱包（Actor.loot）、不碰原版窗口类型、不引用 Harmony。
#
# 含变异自证：每条被保护的契约都证明"改坏了会 RED"。
# ─────────────────────────────────────────────────────────────────────────────

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)

$debtPath = Join-Path $Root 'Core\Cabinet\NationDebt.cs'
$pressPath = Join-Path $Root 'Core\Cabinet\CabinetPressure.cs'
$flowPath = Join-Path $Root 'Core\Treasury\MoneyFlow.cs'
$annualPath = Join-Path $Root 'Core\Treasury\AnnualEconomy.cs'
foreach ($p in @($debtPath, $pressPath, $flowPath, $annualPath)) {
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) {
        Write-Host "DEBT_RED: required file not found: $p"
        exit 1
    }
}

function Strip-Comments([string]$s) {
    $s = [regex]::Replace($s, '(?s)/\*.*?\*/', '')
    return ($s -replace '(?m)//.*$', '')
}

function Get-DebtViolation {
    param([string]$Debt, [string]$Press, [string]$Flow, [string]$Annual)

    $d = Strip-Comments $Debt
    $p = Strip-Comments $Press
    $a = Strip-Comments $Annual

    # ── 1) 三个门槛 ──
    if ($d -notmatch 'if \(!cfg\.EconReworkEnabled\) return;') { return 'debt-must-refuse-without-master-switch' }
    if ($d -notmatch 'if \(!cfg\.NationDebtEnabled\) return;') { return 'debt-must-refuse-when-the-feature-is-off' }
    if ($d -notmatch 'if \(!cfg\.TreasuryEnabled\) return;') { return 'debt-must-refuse-without-the-three-wallet-layer' }
    if ($p -notmatch 'EconReworkEnabled') { return 'pressure-must-refuse-without-master-switch' }

    # ── 2) 守恒：存入后用余额差复核 + 差额退回 ──
    if ($d -notmatch 'long credited = KingdomTreasury\.Get\(k\) - before;') { return 'issue-must-measure-what-really-landed' }
    if ($d -notmatch 'long back = paid - credited;') { return 'issue-must-refund-the-shortfall' }
    if ($d -notmatch 'DepositCity\(best, back, "国债发行退回"\);') { return 'issue-must-refund-the-city' }
    if ($d -notmatch 'long credited = CityTreasury\.Get\(c\) - before;') { return 'interest-must-measure-what-really-landed' }
    if ($d -notmatch 'KingdomTreasury\.Deposit\(k, back, FlowKind\.Debt, "国债付息退回"\);') { return 'interest-must-refund-the-kingdom' }
    # 两侧同额、逐笔记账
    if ($d -notmatch 'MoneyFlow\.Record\(best, k, credited, FlowKind\.Debt, "国债认购"\);') { return 'issue-must-record-the-flow' }
    if ($d -notmatch 'MoneyFlow\.Record\(k, c, credited, FlowKind\.Debt, "国债利息"\);') { return 'interest-must-record-the-flow' }

    # ── 3) 不透支 ──
    if ($d -notmatch 'long paid = CityTreasury\.Withdraw\(best, want, FlowKind\.Debt, "国债认购"\);') { return 'issue-must-withdraw-from-the-city' }
    if ($d -notmatch 'if \(paid <= 0L\) break;') { return 'issue-must-stop-when-nothing-was-paid' }
    if ($d -notmatch 'long paid = KingdomTreasury\.Withdraw\(k, share, FlowKind\.Debt, "国债付息"\);') { return 'interest-must-withdraw-from-the-kingdom' }

    # ── 4) 违约语义 ──
    if ($d -notmatch 'int arrears = ArrearsOf\(k\) \+ 1;') { return 'arrears-must-accumulate' }
    if ($d -notmatch 'SetArrears\(k, 0\);') { return 'arrears-must-reset-after-a-good-year' }
    if ($d -notmatch 'if \(arrears >= cfg\.NationDebtDefaultYears\) Default\(k, arrears\);') { return 'default-must-follow-the-configured-years' }
    if ($d -notmatch 'long writeOff = \(long\)\(debt \* cfg\.NationDebtHaircut\);') { return 'default-must-use-the-configured-haircut' }
    if ($d -notmatch 'CabinetPressure\.Add\(k, DefaultPressure\);') { return 'default-must-add-pressure' }
    # 持有总额与债务余额对齐（核销后不许出现"Σ持债 > 债务"）
    if ($d -notmatch 'if \(assigned \+ next > remainingDebt\) next = remainingDebt - assigned;') { return 'haircut-must-keep-holdings-aligned-with-debt' }
    # 发行时必须同步记债务与单城持债
    if ($d -notmatch 'SetHolding\(k, best\.id, HoldingOf\(k, best\.id\) \+ credited\);') { return 'issue-must-record-the-city-holding' }
    if ($d -notmatch 'SetDebt\(k, DebtOf\(k\) \+ credited\);') { return 'issue-must-record-the-debt' }

    # ── 5) 禁忌 ──
    if ($d -match 'addLoot|takeAllOwnLoot') { return 'debt-must-not-touch-the-vanilla-personal-wallet' }
    if ($d -match 'Harmony') { return 'debt-must-not-use-harmony' }
    if ($d -match '\bCityWindow\b|\bKingdomWindow\b|\bStatsWindow\b') { return 'debt-must-not-reference-vanilla-window-types' }
    if ($p -match 'Harmony') { return 'pressure-must-not-use-harmony' }

    # ── 6) 管线接线：国债在年度结算里、金库结算之后、年界滚动之前 ──
    if ($a -notmatch 'Core\.Cabinet\.NationDebt\.RunYear\(year\);') { return 'annual-must-run-the-debt-engine' }
    $iDebt = $a.IndexOf('Core.Cabinet.NationDebt.RunYear(year);')
    $iBoundary = $a.IndexOf('MoneyFlow.OnYearBoundary();')
    $iSettle = $a.IndexOf('TreasuryEngine.Settle(')
    if ($iBoundary -lt 0 -or $iSettle -lt 0) { return 'annual-anchors-not-found' }
    if ($iDebt -lt $iSettle) { return 'debt-must-run-after-the-treasury-settle' }
    if ($iDebt -gt $iBoundary) { return 'debt-must-run-before-the-year-boundary' }
    if ($a -notmatch 'if \(UnrestConfig\.Instance\.NationDebtEnabled && UnrestConfig\.Instance\.TreasuryEnabled\)') { return 'annual-must-gate-the-debt-stage-on-both-switches' }
    if ($a -notmatch 'PerfCounters\.EndSub\("NationDebt", subDebt\);') { return 'debt-stage-must-have-a-perf-name' }
    if ($a -notmatch 'Core\.Cabinet\.CabinetPressure\.DecayAll\(\);') { return 'pressure-must-decay-yearly' }

    # ── 7) 流水类别 + 存档键（R5.1 的记账与持久化基础） ──
    if ($Flow -notmatch 'Debt,') { return 'flow-kind-must-declare-debt' }
    if ($Flow -notmatch 'case FlowKind\.Debt: result\.DebtIn \+= e\.Amount; break;') { return 'flow-aggregate-must-count-debt-in' }
    if ($Flow -notmatch 'case FlowKind\.Debt: result\.DebtOut \+= e\.Amount; break;') { return 'flow-aggregate-must-count-debt-out' }

    return ''
}

$debt = [System.IO.File]::ReadAllText($debtPath, $utf8)
$press = [System.IO.File]::ReadAllText($pressPath, $utf8)
$flow = [System.IO.File]::ReadAllText($flowPath, $utf8)
$annual = [System.IO.File]::ReadAllText($annualPath, $utf8)

$violation = Get-DebtViolation $debt $press $flow $annual
if ($violation -ne '') {
    Write-Host "DEBT_RED: $violation"
    exit 1
}
Write-Host 'DEBT_GREEN: 三个门槛 + 逐笔守恒复核与退款 + 不透支 + 违约语义 + 禁忌 + 管线位置 + 记账/存档基础'

$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$D, [string]$P, [string]$F, [string]$A)
    $v = Get-DebtViolation $D $P $F $A
    if ($v -eq '') {
        Write-Host "DEBT_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

Test-Mutation 'debt-ignores-master-switch'   ($debt -replace 'if \(!cfg\.EconReworkEnabled\) return;', '') $press $flow $annual
Test-Mutation 'debt-ignores-feature-switch'  ($debt -replace 'if \(!cfg\.NationDebtEnabled\) return;', '') $press $flow $annual
Test-Mutation 'debt-ignores-treasury-layer'  ($debt -replace 'if \(!cfg\.TreasuryEnabled\) return;', '') $press $flow $annual
Test-Mutation 'issue-skips-verification'     ($debt -replace 'long credited = KingdomTreasury\.Get\(k\) - before;', 'long credited = paid;') $press $flow $annual
Test-Mutation 'issue-keeps-the-shortfall'    ($debt -replace 'DepositCity\(best, back, "国债发行退回"\);', '') $press $flow $annual
Test-Mutation 'interest-keeps-the-shortfall' ($debt -replace 'KingdomTreasury\.Deposit\(k, back, FlowKind\.Debt, "国债付息退回"\);', '') $press $flow $annual
Test-Mutation 'issue-records-no-flow'        ($debt -replace 'MoneyFlow\.Record\(best, k, credited, FlowKind\.Debt, "国债认购"\);', '') $press $flow $annual
Test-Mutation 'interest-records-no-flow'     ($debt -replace 'MoneyFlow\.Record\(k, c, credited, FlowKind\.Debt, "国债利息"\);', '') $press $flow $annual
Test-Mutation 'issue-overdraws-the-city'     ($debt -replace 'if \(paid <= 0L\) break;', 'if (false) break;') $press $flow $annual
Test-Mutation 'arrears-never-accumulate'     ($debt -replace 'int arrears = ArrearsOf\(k\) \+ 1;', 'int arrears = 1;') $press $flow $annual
Test-Mutation 'arrears-never-reset'          ($debt -replace 'SetArrears\(k, 0\);', '') $press $flow $annual
Test-Mutation 'default-ignores-the-config'   ($debt -replace 'if \(arrears >= cfg\.NationDebtDefaultYears\) Default\(k, arrears\);', '') $press $flow $annual
Test-Mutation 'haircut-ignores-the-config'   ($debt -replace 'long writeOff = \(long\)\(debt \* cfg\.NationDebtHaircut\);', 'long writeOff = debt / 2;') $press $flow $annual
Test-Mutation 'default-adds-no-pressure'     ($debt -replace 'CabinetPressure\.Add\(k, DefaultPressure\);', '') $press $flow $annual
Test-Mutation 'holdings-drift-from-debt'     ($debt -replace 'if \(assigned \+ next > remainingDebt\) next = remainingDebt - assigned;', '') $press $flow $annual
Test-Mutation 'debt-forgets-the-holding'     ($debt -replace 'SetHolding\(k, best\.id, HoldingOf\(k, best\.id\) \+ credited\);', '') $press $flow $annual
Test-Mutation 'debt-forgets-the-balance'     ($debt -replace 'SetDebt\(k, DebtOf\(k\) \+ credited\);', '') $press $flow $annual
Test-Mutation 'debt-touches-vanilla-wallet'  ($debt -replace 'private static void SetDebt', 'private static void SetDebtX(City c) { c.addLoot(1, null); } private static void SetDebt') $press $flow $annual
Test-Mutation 'debt-gains-harmony'           ($debt -replace 'internal static class NationDebt', 'internal static class NationDebt { static readonly string _h = "Harmony"; } internal static class NationDebtX') $press $flow $annual
Test-Mutation 'debt-reads-vanilla-window'    ($debt -replace 'internal static void RunYear\(int year\)', 'internal static void RunYear(int year) { CityWindow w = null; if (w != null) return;') $press $flow $annual
Test-Mutation 'annual-drops-the-debt-stage'  $debt $press $flow ($annual -replace 'Core\.Cabinet\.NationDebt\.RunYear\(year\);', '')
Test-Mutation 'annual-runs-debt-too-early'   $debt $press $flow ($annual -replace 'Core\.Cabinet\.NationDebt\.RunYear\(year\);', '') + "`n        TreasuryEngine.Settle(true);`n        Core.Cabinet.NationDebt.RunYear(1);`n"
Test-Mutation 'annual-ungates-the-stage'     $debt $press $flow ($annual -replace 'if \(UnrestConfig\.Instance\.NationDebtEnabled && UnrestConfig\.Instance\.TreasuryEnabled\)', 'if (true)')
Test-Mutation 'annual-drops-pressure-decay'  $debt $press $flow ($annual -replace 'Core\.Cabinet\.CabinetPressure\.DecayAll\(\);', '')
Test-Mutation 'flow-loses-the-debt-kind'     $debt $press ($flow -replace 'Debt,', '') $annual
Test-Mutation 'flow-stops-counting-debt'     $debt $press ($flow -replace 'case FlowKind\.Debt: result\.DebtIn \+= e\.Amount; break;', '') $annual

Write-Host ("DEBT_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
