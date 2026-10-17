param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 【R5.0】内阁经济线 · 只读镜像契约门禁
#
# 00-总纲 §三 的纪律是「每个里程碑先只读镜像、再接管」。R5.0 就是镜像步：
# **只算、只记、一个钱都不许动**。本门禁把这条纪律钉死，防止"镜像顺手把钱转了"。
#
# 保护的行为：
#   1. `Core\Cabinet\CabinetEconomy.cs` 里**禁止出现任何写游戏状态的调用**
#      （Deposit / Withdraw / set( / addMoney / takeResource / spendMoney / die / Settle …）；
#   2. 四个机制的纯函数存在（Enforcement 委托给唯一的 PolicyEnforcement 公式，钳位断言见 Test-PolicyEnforcement）、MonopolyCut（不超成交额）、
#      DebtNeed（非负）、InterestDue / RoyalBudget（非负）；
#   3. 接线正确：AnnualEconomy 的 CabinetMirror 阶段在 `MoneyFlow.OnYearBoundary()` **之前**、
#      包在 try/catch 里、并有 PerfCounters 阶段名（否则性能面板看不到它）；
#   4. 红线延续：不许 Harmony、不许引用原版窗口类型。
#
# 含变异测试：每条断言各配一条"改坏了会 RED"。
# ─────────────────────────────────────────────────────────────────────────────

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)

$cabinetPath = Join-Path $Root 'Core\Cabinet\CabinetEconomy.cs'
$annualPath  = Join-Path $Root 'Core\Treasury\AnnualEconomy.cs'
foreach ($p in @($cabinetPath, $annualPath)) {
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) {
        Write-Host "CABINET_ECON_RED: required file not found: $p"
        exit 1
    }
}

function Strip-Comments([string]$s) {
    $s = [regex]::Replace($s, '(?s)/\*.*?\*/', '')
    return ($s -replace '(?m)//.*$', '')
}

$writePatterns = @(
    '\.Deposit\(', '\.Withdraw\(', '\.data\.set\(', '\.addMoney\(', '\.addLoot\(',
    'takeAllOwnLoot\(', '\.spendMoney\(', '\.takeResource\(',
    '\.addResourcesToRandomStockpile\(', '\.setResourcesAmount\(',
    '\.addTrait\(', '\.removeTrait\(', '\.die\(', '\.Settle\(',
    'custom_data_long\[', 'custom_data_string\[', 'custom_data_int\['
)

function Get-Violation {
    param([string]$Cabinet, [string]$Annual)

    $code = Strip-Comments $Cabinet
    $annualCode = Strip-Comments $Annual

    # ── 1) 只读契约：镜像期一个写调用都不许有 ──
    foreach ($p in $writePatterns) {
        if ([regex]::IsMatch($code, $p)) { return "mirror-must-not-write-game-state: $p" }
    }
    # 镜像也不许记账（MoneyFlow.Record 是"真的发生了转账"才记）
    if ([regex]::IsMatch($code, 'MoneyFlow\s*\.\s*Record')) { return 'mirror-must-not-record-money-flow' }

    # ── 2) 四个机制的纯函数与钳位 ──
    foreach ($fn in @('Enforcement(', 'MonopolyCut(', 'DebtNeed(', 'InterestDue(', 'RoyalBudget(')) {
        if ($code -notmatch [regex]::Escape($fn)) { return "missing-mirror-function: $fn" }
    }
    if ($code -notmatch 'return PolicyEnforcement\.Effective\(control, pressure\);') { return 'enforcement-must-delegate-to-the-single-formula' }
    if ($code -match 'wControl \* Clamp01\(control\)') { return 'mirror-must-not-keep-a-second-E-formula' }
    
    if ($code -notmatch 'if \(cut > tradeAmount\) cut = tradeAmount;') { return 'monopoly-cut-must-not-exceed-amount' }
    if ($code -notmatch 'return need > 0L \? need : 0L;') { return 'debt-need-must-be-non-negative' }
    if ($code -notmatch 'if \(debtStock <= 0L\) return 0L;') { return 'interest-must-be-zero-without-debt' }
    if ($code -notmatch 'if \(treasury <= 0L\) return 0L;') { return 'royal-budget-must-be-zero-without-treasury' }

    # ── 2.5) 【R5.0b】参数必须来自配置键（18 键五处同步），不许硬编码 ──
    # 执行度的三个参数已随公式搬到 Core\Cabinet\PolicyEnforcement.cs（单一实现），这里一并查那个文件
    $pePath = Join-Path $Root 'Core\Cabinet\PolicyEnforcement.cs'
    $peCode = if (Test-Path -LiteralPath $pePath) { [System.IO.File]::ReadAllText($pePath, (New-Object System.Text.UTF8Encoding($false))) } else { '' }
    if ([string]::IsNullOrWhiteSpace($peCode)) { return 'missing-file: Core\Cabinet\PolicyEnforcement.cs' }
    foreach ($need in @('EnforceMin', 'EnforceControlW', 'EnforceStabilityW', 'NationDebtRate', 'MonopolyRate', 'RoyalVentureShare', 'PressureFull')) {
        $hay = if ($need -like 'Enforce*') { $Code + "`n" + $peCode } else { $Code }
        if ($hay -notmatch [regex]::Escape($need)) { return "mirror-parameter-must-come-from-config: $need" }
    }
    if ($code -match 'MirrorDebtRate|MirrorMonopolyRate|MirrorEnforceMin|MirrorEnforceControlW|MirrorEnforceStabW|MirrorPressureFull|MirrorRoyalShare') {
        return 'mirror-must-not-keep-hardcoded-mirror-constants'
    }
    # ── 3) 接线：位置 / try-catch / 阶段名 ──
    if ($annualCode -notmatch 'CabinetEconomy\.MirrorAll\(') { return 'annual-must-run-the-cabinet-mirror' }
    $idxMirror = $annualCode.IndexOf('CabinetEconomy.MirrorAll(')
    $idxBoundary = $annualCode.IndexOf('MoneyFlow.OnYearBoundary();')
    if ($idxBoundary -lt 0) { return 'annual-boundary-call-not-found' }
    if ($idxMirror -gt $idxBoundary) { return 'mirror-must-run-before-year-boundary' }
    if ($annualCode -notmatch 'try\s*\{\s*[\s\S]{0,400}?CabinetEconomy\.MirrorAll\([\s\S]{0,400}?\}\s*catch') {
        return 'mirror-call-must-be-wrapped-in-try-catch'
    }
    if ($annualCode -notmatch 'PerfCounters\.EndSub\("CabinetMirror"') { return 'mirror-must-have-a-perf-stage-name' }

    # ── 4) 红线延续 ──
    if ($code -match 'Harmony') { return 'mirror-must-not-use-harmony' }
    if ($code -match '\bCityWindow\b|\bKingdomWindow\b|\bStatsWindow\b') { return 'mirror-must-not-reference-vanilla-window-types' }

    return ''
}

$cabinet = [System.IO.File]::ReadAllText($cabinetPath, $utf8)
$annual  = [System.IO.File]::ReadAllText($annualPath, $utf8)

$violation = Get-Violation $cabinet $annual
if ($violation -ne '') {
    Write-Host "CABINET_ECON_RED: $violation"
    exit 1
}
Write-Host 'CABINET_ECON_GREEN: R5.0 只读镜像（零写调用）+ 四个机制纯函数与钳位 + 接线（年界前/try-catch/阶段名）+ 红线'

function Test-Mutation {
    param([string]$Name, [string]$C, [string]$A)
    $v = Get-Violation $C $A
    if ($v -eq '') {
        Write-Host "CABINET_ECON_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

Test-Mutation 'mirror-parameter-hardcoded'  ($cabinet -replace 'c\.NationDebtRate : FallbackDebtRate', '0.06f') $annual
Test-Mutation 'mirror-keeps-old-constants'  ($cabinet -replace 'private const float FallbackDebtRate', 'private const float MirrorDebtRate') $annual
Test-Mutation 'mirror-transfers-money'      ($cabinet -replace 'row\.RoyalBudget = RoyalBudget\(row\.Treasury\);', 'row.RoyalBudget = RoyalBudget(row.Treasury); KingdomTreasury.Deposit(k, 1L, "x");') $annual
Test-Mutation 'mirror-withdraws'            ($cabinet -replace 'internal static long RoyalBudget\(long treasury\)', 'internal static long RoyalBudget(long treasury) { CityTreasury.Withdraw(null, 1, default(FlowKind), "x"); ') $annual
Test-Mutation 'mirror-sets-custom-data'     ($cabinet -replace 'row\.Pressure = 0;', 'row.Pressure = 0; k.data.custom_data_long["x"] = 1L;') $annual
Test-Mutation 'mirror-records-flow'         ($cabinet -replace 'row\.Pressure = 0;', 'row.Pressure = 0; MoneyFlow.Record(null, null, 1L, default(FlowKind), "x");') $annual
Test-Mutation 'enforcement-not-delegated'   ($cabinet -replace 'return PolicyEnforcement\.Effective\(control, pressure\);', 'return control;') $annual
Test-Mutation 'mirror-keeps-second-E-formula' ($cabinet -replace 'return PolicyEnforcement\.Effective\(control, pressure\);', 'float e = min + wControl * Clamp01(control); return e;') $annual
Test-Mutation 'monopoly-cut-unbounded'      ($cabinet -replace 'if \(cut > tradeAmount\) cut = tradeAmount;', '') $annual
Test-Mutation 'debt-need-can-go-negative'   ($cabinet -replace 'return need > 0L \? need : 0L;', 'return need;') $annual
Test-Mutation 'interest-ignores-empty-debt' ($cabinet -replace 'if \(debtStock <= 0L\) return 0L;', '') $annual
Test-Mutation 'royal-budget-ignores-empty-treasury' ($cabinet -replace 'if \(treasury <= 0L\) return 0L;', '') $annual
Test-Mutation 'mirror-gains-harmony'        ($cabinet -replace 'internal static void MirrorAll\(bool log\)', 'internal static void MirrorAll(bool log) { var __h = new HarmonyLib.Harmony("x");') $annual
Test-Mutation 'mirror-touches-vanilla-window' ($cabinet -replace 'row\.Pressure = 0;', 'row.Pressure = 0; CityWindow w = null;') $annual
Test-Mutation 'mirror-not-wired'            $cabinet ($annual -replace 'CabinetEconomy\.MirrorAll\(UnrestConfig\.Instance\.LogToWorldLog\);', '')
Test-Mutation 'mirror-after-year-boundary'  $cabinet ($annual -replace 'Core\.Cabinet\.CabinetEconomy\.MirrorAll\(UnrestConfig\.Instance\.LogToWorldLog\);', '') + "`n        MoneyFlow.OnYearBoundary();`n        Core.Cabinet.CabinetEconomy.MirrorAll(true);`n"
Test-Mutation 'mirror-without-try-catch'    $cabinet ($annual -replace '(?s)try\s*\{\s*Core\.Cabinet\.CabinetEconomy\.MirrorAll\(UnrestConfig\.Instance\.LogToWorldLog\);\s*\}\s*catch \(System\.Exception\) \{ /\* 镜像失败绝不影响年度结算 \*/ \}', 'Core.Cabinet.CabinetEconomy.MirrorAll(true);')
Test-Mutation 'mirror-without-stage-name'   $cabinet ($annual -replace 'PerfCounters\.EndSub\("CabinetMirror", subCabinet\);', '')

Write-Host 'CABINET_ECON_OK: green anchors + 16 mutations RED'
exit 0
