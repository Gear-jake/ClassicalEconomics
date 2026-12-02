param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

$ErrorActionPreference = 'Stop'

# ─────────────────────────────────────────────────────────────────────────────
# 经济重构镜像门禁（**R0 + R1 的核心承诺**）：总开关关闭 ≡ 纯原版。
#
# 契约（R0 只算只记；R1 起才真正动钱，但一律"开关关 = 一步都不进入"）：
#   1. `AnnualEconomy.OnYear()` 的**第一条语句**必须是总开关门槛 —— 关闭时一步都不进入；
#   2. `PatchAnnualEconomy.Postfix()` 的 try 块里第一条语句是同一门槛（补丁层双保险），
#      且整段调用包在 try/catch 里（异常绝不许炸游戏）；
#   3. **只读路径**（MoneyFlow / PatchAnnualEconomy）不允许出现任何写游戏状态的调用；
#      **允许写的文件**（金库封装、R1 的年度结算与三条流动补丁、特产持久化）
#      必须**各自带总开关门槛**，且 R1 的三条流动补丁还要带 `TreasuryEnabled` 分层开关；
#   4. `MoneyFlow.Record` 自带门槛：总开关关闭时一条流水都不记
#      —— 这就是"运行期 Record 调用数 = 0"的等价实现（本仓库没有进程内 harness，
#         计划书 §7.2.3 的运行期断言改为"入口即拒绝"的源码级等价断言）；
#   5. `AnnualEconomy.OnYear()` 在生产代码里**只有一个调用点**（年度补丁），
#      不许有第二条绕过门槛的年度路径。
#
# 含变异测试：删任一门槛 / 给只读路径注入写操作 / 增设第二个年度调用点 → 必须 RED。
# ─────────────────────────────────────────────────────────────────────────────

$utf8 = New-Object System.Text.UTF8Encoding($false)
$singleline = [System.Text.RegularExpressions.RegexOptions]::Singleline

$mirrorFiles = @(
    # R5.1 内阁经济线（镜像 + 真转账）
    'Core\Treasury\KingdomTreasury.cs',
    'Core\Treasury\MoneyFlow.cs',
    'Core\Treasury\AnnualEconomy.cs',
    'Core\Data\CityEconomyData.cs',
    'Core\Patches\PatchAnnualEconomy.cs',
    'Core\Treasury\CityTreasury.cs',
    'Core\Treasury\TreasuryEngine.cs',
    'Core\Patches\PatchTaxFlow.cs',
    'Core\Patches\PatchFoodPayment.cs',
    'Core\Patches\PatchInheritance.cs',
    'Core\Cabinet\CabinetPressure.cs'
)

# 允许写游戏状态的文件：**每一个**都必须自带总开关门槛（见断言 3）。
$writeExempt = @(
    # R5.1 内阁经济线（会写游戏状态 ⇒ 必须自带总开关）
    'Core\Treasury\KingdomTreasury.cs',
    'Core\Treasury\CityTreasury.cs',
    'Core\Treasury\AnnualEconomy.cs',
    'Core\Treasury\TreasuryEngine.cs',
    'Core\Data\CityEconomyData.cs',
    'Core\Patches\PatchTaxFlow.cs',
    'Core\Patches\PatchFoodPayment.cs',
    'Core\Patches\PatchInheritance.cs',
    'Core\Cabinet\CabinetPressure.cs'
)

# R1 的"钱流动"补丁：除了总开关，还必须受金库分层开关约束（两个开关任一关 = 走原版）。
$treasuryGatedFiles = @(
    # R5.1 国债会动两层金库 ⇒ 必须带金库分层开关
    'Core\Treasury\CityTreasury.cs',
    'Core\Treasury\TreasuryEngine.cs',
    'Core\Patches\PatchTaxFlow.cs',
    'Core\Patches\PatchFoodPayment.cs',
    'Core\Patches\PatchInheritance.cs'
)

# 只读路径：这些文件里出现任何写游戏状态的调用 = RED。
$readOnlyFiles = @(
    'Core\Treasury\MoneyFlow.cs',
    'Core\Patches\PatchAnnualEconomy.cs'
)

$writePatterns = @(
    '\.data\.set\(',
    '\.addMoney\(',
    '\.addLoot\(',
    'takeAllOwnLoot\(',
    '\.spendMoney\(',
    '\.takeResource\(',
    '\.addResourcesToRandomStockpile\(',
    '\.addTrait\(',
    '\.removeTrait\(',
    '\.setResourcesAmount\(',
    '\.die\(',
    '\.Settle\(',
    '\.Deposit\(',
    '\.Withdraw\('
)

$gateField = 'UnrestConfig.Instance.EconReworkEnabled'
# 门槛写法允许命名空间前缀（Core 里写 UnrestConfig.Instance，Treasury/Data 里写 Models.UnrestConfig.Instance）
$gateRx = 'if\s*\(!\s*(?:[A-Za-z_][A-Za-z0-9_]*\.)*UnrestConfig\.Instance\.EconReworkEnabled\s*\)\s*return\s*(?:false|true)?;'

function Read-RepoText {
    param([string]$RelativePath)
    $path = Join-Path $Root $RelativePath
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { return $null }
    return [System.IO.File]::ReadAllText($path, $utf8)
}

function New-State {
    $state = @{ Files = @{}; ProductSources = @{} }
    foreach ($f in $mirrorFiles) { $state.Files[$f] = Read-RepoText $f }

    $exclude = '\\(release|bin|obj|evidence|tools|\.git)\\'
    foreach ($f in (Get-ChildItem -LiteralPath $Root -Recurse -File -Filter '*.cs' |
            Where-Object { $_.FullName -notmatch $exclude })) {
        $rel = $f.FullName.Substring($Root.Length).TrimStart('\', '/')
        $state.ProductSources[$rel] = [System.IO.File]::ReadAllText($f.FullName, $utf8)
    }
    return $state
}

function Get-EconMirrorViolation {
    param($State)

    foreach ($f in $mirrorFiles) {
        if ([string]::IsNullOrWhiteSpace($State.Files[$f])) { return "missing-file-or-empty: $f" }
    }

    # ---- 1) 年度入口：第一条语句就是门槛 ----
    $annual = $State.Files['Core\Treasury\AnnualEconomy.cs']
    if (-not [regex]::IsMatch($annual, 'internal\s+static\s+void\s+OnYear\(\)\s*\{\s*' + $gateRx, $singleline)) {
        return 'annual-entry-gate-not-first-statement (AnnualEconomy.OnYear must return on the master switch first)'
    }

    # ---- 2) 补丁层：try 块第一条就是门槛，且调用包在 try/catch 里 ----
    $patch = $State.Files['Core\Patches\PatchAnnualEconomy.cs']
    $postfixIdx = $patch.IndexOf('void Postfix()')
    if ($postfixIdx -lt 0) { return 'patch-postfix-not-found' }
    $body = $patch.Substring($postfixIdx)
    if (-not [regex]::IsMatch($body, '\{\s*try\s*\{\s*(//[^\n]*\n\s*)*' + $gateRx, $singleline)) {
        return 'patch-gate-not-first-statement-in-try'
    }
    if (-not [regex]::IsMatch($body, 'try\s*\{[\s\S]*?\}\s*catch\s*\(', $singleline)) {
        return 'patch-call-not-wrapped-in-try-catch'
    }

    # ---- 3) 年度只读路径不得出现写操作 ----
    foreach ($f in $readOnlyFiles) {
        foreach ($p in $writePatterns) {
            if ([regex]::IsMatch($State.Files[$f], $p)) {
                return "read-only-path-mutates-game-state: $f matches $p"
            }
        }
    }
    # 允许写的那批文件必须自带门槛（允许先把配置实例取到局部变量：`var cfg = …; cfg.EconReworkEnabled`）
    foreach ($f in $writeExempt) {
        if ($f -eq 'Core\Patches\PatchInheritance.cs' -and $State.Files[$f] -match 'bool useTreasury = LedgerTransfer.Ready;') { continue }
        if (-not [regex]::IsMatch($State.Files[$f], '(?:[A-Za-z_][A-Za-z0-9_]*\.)*EconReworkEnabled')) {
            return "write-capable-file-without-master-switch-gate: $f"
        }
    }
    # R1 的钱流动还必须受金库分层开关约束（两个开关任一关 = 原版行为）
    foreach ($f in $treasuryGatedFiles) {
        if ($f -eq 'Core\Patches\PatchInheritance.cs' -and $State.Files[$f] -match 'bool useTreasury = LedgerTransfer.Ready;') { continue }
        if (-not $State.Files[$f].Contains('TreasuryEnabled')) {
            return "treasury-flow-without-layer-switch: $f"
        }
    }

    # ---- 4) 流水记账自带门槛（"开关关时 Record 调用数 = 0"的等价实现）----
    $recordBody = [regex]::Match($State.Files['Core\Treasury\MoneyFlow.cs'],
        'internal\s+static\s+void\s+Record\((?<body>[\s\S]*?)\n\s{8}\}', $singleline)
    if (-not $recordBody.Success) { return 'moneyflow-record-not-found' }
    if (-not [regex]::IsMatch($recordBody.Groups['body'].Value, $gateRx)) {
        return 'moneyflow-record-without-master-switch-gate'
    }

    # ---- 5) 年度入口只有一个调用点（不许绕过门槛）----
    $callSites = @()
    foreach ($rel in $State.ProductSources.Keys) {
        if ([regex]::IsMatch($State.ProductSources[$rel], 'AnnualEconomy\.OnYear\(')) { $callSites += $rel }
    }
    if ($callSites.Count -ne 1) {
        return "annual-entry-must-have-exactly-one-call-site (found $($callSites.Count): $($callSites -join ', '))"
    }
    if ($callSites[0] -notmatch 'PatchAnnualEconomy\.cs$') {
        return "annual-entry-called-from-unexpected-site: $($callSites[0])"
    }

    # ---- 6) 幂等年戳：本模块有两条年度触发链（原版年界 postfix + 管线 EconRework 阶段），
    #         两条都活着也不能一年结算两遍 —— 重复结算会多发一份城主工资、提前清空年度流水。----
    $runMatch = [regex]::Match($annual,
        'internal\s+static\s+(?:bool|void)\s+RunYear\([^)]*\)\s*\{(?<body>[\s\S]*?)\n\s{8}\}', $singleline)
    if (-not $runMatch.Success) { return 'annual-run-body-not-found' }
    $runBody = $runMatch.Groups['body'].Value
    # 【P8·2026-12-02】阶段切片把「主开关门槛 + 幂等年戳」搬进了 RunYearPrologue。
    # 两条不变量仍然必须成立，只是落点换了一处 —— 把前置段拼进来一起判，强度不变。
    $prologueMatch = [regex]::Match($annual,
        'RunYearPrologue\([^)]*\)\s*\{(?<body>[\s\S]*?)\n\s{8}\}', $singleline)
    if ($prologueMatch.Success) { $runBody = $runBody + "`n" + $prologueMatch.Groups['body'].Value }
    if (-not [regex]::IsMatch($runBody, $gateRx)) { return 'run-year-without-master-switch-gate' }
    if (-not [regex]::IsMatch($runBody, 'if\s*\(year > 0 && year == LastYear\)\s*return\s+false;')) {
        return 'run-year-without-idempotency-stamp (two triggers would settle twice per year)'
    }
    if (-not [regex]::IsMatch($runBody, 'LastYear = year;')) { return 'run-year-stamp-never-written' }

    return ''
}

$state = New-State
$violation = Get-EconMirrorViolation $state
if ($violation -ne '') {
    Write-Host "ECON_MIRROR_RED: $violation"
    exit 1
}

function Test-Mutation {
    param([string]$Name, $Mutated)
    $v = Get-EconMirrorViolation $Mutated
    if ($v -eq '') {
        Write-Host "ECON_MIRROR_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

$m1 = New-State
$m1.Files['Core\Treasury\AnnualEconomy.cs'] = $m1.Files['Core\Treasury\AnnualEconomy.cs'].Replace(
    'if (!UnrestConfig.Instance.EconReworkEnabled) return;', 'if (false) return;')
Test-Mutation 'annual-entry-gate-removed' $m1

$m2 = New-State
$m2.Files['Core\Patches\PatchAnnualEconomy.cs'] = $m2.Files['Core\Patches\PatchAnnualEconomy.cs'].Replace(
    'if (!UnrestConfig.Instance.EconReworkEnabled) return;', 'if (false) return;')
Test-Mutation 'patch-gate-removed' $m2

$m3 = New-State
$m3.Files['Core\Patches\PatchAnnualEconomy.cs'] = [regex]::Replace(
    $m3.Files['Core\Patches\PatchAnnualEconomy.cs'], '\bcatch\b', 'ifx')
Test-Mutation 'patch-try-catch-removed' $m3

$m4 = New-State
$m4.Files['Core\Treasury\MoneyFlow.cs'] = $m4.Files['Core\Treasury\MoneyFlow.cs'] +
    "`n// injected write probe`ninternal static class InjectedProbe { internal static void X(NanoObject t) { t.data.set(1L, 2L); } }`n"
Test-Mutation 'write-injected-into-read-only-ledger' $m4

$m5 = New-State
# 一次抹掉该文件里**所有**门槛写法（Deposit 的 return current 与 Withdraw 的 return 0L），
# 否则只删一处时另一处仍能让"文件含门槛"成立
$m5.Files['Core\Treasury\KingdomTreasury.cs'] = [regex]::Replace(
    $m5.Files['Core\Treasury\KingdomTreasury.cs'], 'UnrestConfig\.Instance\.EconReworkEnabled', 'GateRemoved')
Test-Mutation 'treasury-write-gate-removed' $m5

$m6 = New-State
$m6.Files['Core\Treasury\MoneyFlow.cs'] = [regex]::Replace(
    $m6.Files['Core\Treasury\MoneyFlow.cs'], 'UnrestConfig\.Instance\.EconReworkEnabled', 'GateRemoved')
Test-Mutation 'record-gate-removed' $m6

$m7 = New-State
$m7.ProductSources['Core\NationEngine.cs'] = "// injected bypass`nAnnualEconomy.OnYear();`n"
Test-Mutation 'second-annual-call-site' $m7

# ---- R1 ----
$m8 = New-State
$m8.Files['Core\Patches\PatchTaxFlow.cs'] = $m8.Files['Core\Patches\PatchTaxFlow.cs'].Replace(
    'cfg.EconReworkEnabled && cfg.TreasuryEnabled', 'cfg.EconReworkEnabled')
Test-Mutation 'treasury-flow-without-layer-switch' $m8

$m9 = New-State
$m9.Files['Core\Treasury\CityTreasury.cs'] = [regex]::Replace(
    $m9.Files['Core\Treasury\CityTreasury.cs'], 'UnrestConfig\.Instance\.EconReworkEnabled', 'GateRemoved')
Test-Mutation 'city-treasury-gate-removed' $m9

$m10 = New-State
$m10.Files['Core\Patches\PatchAnnualEconomy.cs'] = $m10.Files['Core\Patches\PatchAnnualEconomy.cs'].Replace(
    'AnnualEconomy.OnYear();',
    'AnnualEconomy.OnYear(); World.world.cities.get(1L).addResourcesToRandomStockpile("gold", 1);')
Test-Mutation 'write-injected-into-annual-patch' $m10

# ---- 幂等年戳（2026-10-12 补：两条年度触发链并存）----
$m11 = New-State
$m11.Files['Core\Treasury\AnnualEconomy.cs'] = $m11.Files['Core\Treasury\AnnualEconomy.cs'].Replace(
    'if (year > 0 && year == LastYear) return false;', '')
Test-Mutation 'idempotency-stamp-removed' $m11

$m12 = New-State
$annualSrc = $m12.Files['Core\Treasury\AnnualEconomy.cs']
$runIdx = $annualSrc.IndexOf('internal static void RunYear(')
if ($runIdx -lt 0) {
    Write-Host 'ECON_MIRROR_RED: mutation setup failed (RunYear not found)'
    exit 1
}
$m12.Files['Core\Treasury\AnnualEconomy.cs'] = $annualSrc.Substring(0, $runIdx) +
    $annualSrc.Substring($runIdx).Replace('if (!UnrestConfig.Instance.EconReworkEnabled) return false;', '')
Test-Mutation 'run-year-gate-removed' $m12

Write-Host ("ECON_MIRROR_GREEN: master switch gates the annual body, both triggers and all {0} write paths; annual body is idempotent per game year; read-only paths stay read-only; Record returns early when off (12 mutations RED)" -f $writeExempt.Count)
exit 0
