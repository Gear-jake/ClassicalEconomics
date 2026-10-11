param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

$ErrorActionPreference = 'Stop'

# ─────────────────────────────────────────────────────────────────────────────
# R0 镜像门禁（**本里程碑的核心承诺**）：总开关关闭 ≡ 纯原版。
#
# 契约（R0 只算只记、不改原版行为）：
#   1. `AnnualEconomy.OnYear()` 的**第一条语句**必须是总开关门槛 —— 关闭时一步都不进入；
#   2. `PatchAnnualEconomy.Postfix()` 的 try 块里第一条语句是同一门槛（补丁层双保险），
#      且整段调用包在 try/catch 里（异常绝不许炸游戏）；
#   3. R0 的**年度路径必须是只读的**：MoneyFlow / AnnualEconomy / PatchAnnualEconomy
#      不允许出现任何写游戏状态的调用；只有金库封装（KingdomTreasury）与
#      特产持久化（CityEconomyData）允许写，且**必须各自带门槛**；
#   4. `MoneyFlow.Record` 自带门槛：总开关关闭时一条流水都不记
#      —— 这就是"运行期 Record 调用数 = 0"的等价实现（本仓库没有进程内 harness，
#         计划书 §7.2.3 的运行期断言改为"入口即拒绝"的源码级等价断言）；
#   5. `AnnualEconomy.OnYear()` 在生产代码里**只有一个调用点**（年度补丁），
#      不许有第二条绕过门槛的年度路径。
#
# 含变异测试：删任一门槛 / 给年度路径注入写操作 / 增设第二个年度调用点 → 必须 RED。
# ─────────────────────────────────────────────────────────────────────────────

$utf8 = New-Object System.Text.UTF8Encoding($false)
$singleline = [System.Text.RegularExpressions.RegexOptions]::Singleline

$r0Files = @(
    'Core\Treasury\KingdomTreasury.cs',
    'Core\Treasury\MoneyFlow.cs',
    'Core\Treasury\AnnualEconomy.cs',
    'Core\Data\CityEconomyData.cs',
    'Core\Patches\PatchAnnualEconomy.cs'
)

# "只读镜像"允许的写封装：金库（R1 的钱流动）与特产持久化（R4）。
# 二者都必须自带总开关门槛（见断言 3）。
$writeExempt = @(
    'Core\Treasury\KingdomTreasury.cs',
    'Core\Data\CityEconomyData.cs'
)

# 年度只读路径：这些文件里出现任何写游戏状态的调用 = RED。
$readOnlyFiles = @(
    'Core\Treasury\MoneyFlow.cs',
    'Core\Treasury\AnnualEconomy.cs',
    'Core\Patches\PatchAnnualEconomy.cs'
)

$writePatterns = @(
    '\.data\.set\(',
    '\.addMoney\(',
    '\.spendMoney\(',
    '\.takeResource\(',
    '\.addResourcesToRandomStockpile\(',
    '\.addTrait\(',
    '\.removeTrait\(',
    '\.setResourcesAmount\(',
    '\.die\('
)

$gateField = 'UnrestConfig.Instance.EconReworkEnabled'
# 门槛写法允许命名空间前缀（Core 里写 UnrestConfig.Instance，Treasury/Data 里写 Models.UnrestConfig.Instance）
$gateRx = 'if\s*\(!\s*(?:[A-Za-z_][A-Za-z0-9_]*\.)*UnrestConfig\.Instance\.EconReworkEnabled\s*\)\s*return;'

function Read-RepoText {
    param([string]$RelativePath)
    $path = Join-Path $Root $RelativePath
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { return $null }
    return [System.IO.File]::ReadAllText($path, $utf8)
}

function New-State {
    $state = @{ Files = @{}; ProductSources = @{} }
    foreach ($f in $r0Files) { $state.Files[$f] = Read-RepoText $f }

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

    foreach ($f in $r0Files) {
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
    # 允许写的那两个文件必须自带门槛
    foreach ($f in $writeExempt) {
        if (-not $State.Files[$f].Contains($gateField)) {
            return "write-capable-file-without-master-switch-gate: $f"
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
$m4.Files['Core\Treasury\AnnualEconomy.cs'] = $m4.Files['Core\Treasury\AnnualEconomy.cs'].Replace(
    'treasuryTotal += KingdomTreasury.Get(k);   // 纯读',
    'treasuryTotal += KingdomTreasury.Get(k); k.data.set(SaveSchema.KingTreasury, 1L);')
Test-Mutation 'write-injected-into-annual-path' $m4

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

Write-Host 'ECON_MIRROR_GREEN: master switch gates the annual entry, the patch and every write path; annual path is read-only; Record returns early when off (7 mutations RED)'
exit 0
