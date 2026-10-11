param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

$ErrorActionPreference = 'Stop'

# ─────────────────────────────────────────────────────────────────────────────
# R1 税收改道门禁（结构）：`BehActorGiveTax.execute` 被 prefix **完全接管**，
# 但必须保留原版的"手感"与"安全线"。
#
# 保护的不变量：
#   1. 完全接管：prefix 返回 false 且显式给出 `__result = BehResult.Continue`
#      —— 否则原版方法会再跑一遍（同一份 loot 被收两次）；
#   2. 原版手感：仍调用 `paidTax`（清 loot + 特效 + 幸福扣减）；
#   3. 安全线：两个开关任一关闭、或对象缺失时 **返回 true 走原版**（镜像承诺）；
#   4. 三分支语义：国王 / 无城主 / 城主都 `takeAllOwnLoot`（城主改为年度从城库上缴，不再个人进贡）；
#   5. 提成比例来自配置（`leader_cut`），源码里不得出现硬编码比例。
#
# 含变异测试：删 paidTax / 删安全线 / 总是接管 / 硬编码比例 / 少一个分支 → 必须 RED。
# ─────────────────────────────────────────────────────────────────────────────

$utf8 = New-Object System.Text.UTF8Encoding($false)
$singleline = [System.Text.RegularExpressions.RegexOptions]::Singleline

$patchPath = Join-Path $Root 'Core\Patches\PatchTaxFlow.cs'
if (-not (Test-Path -LiteralPath $patchPath -PathType Leaf)) {
    Write-Host 'TAX_FLOW_REROUTE_RED: Core\Patches\PatchTaxFlow.cs not found'
    exit 1
}
$patch = [System.IO.File]::ReadAllText($patchPath, $utf8)

function Get-TaxFlowViolation {
    param([string]$Source)

    if ([string]::IsNullOrWhiteSpace($Source)) { return 'patch-source-missing' }

    # 1) 完全接管
    if (-not [regex]::IsMatch($Source, 'AccessTools\.Method\(typeof\(BehActorGiveTax\), "execute"\)')) {
        return 'not-hooked-on-BehActorGiveTax-execute'
    }
    if (-not [regex]::IsMatch($Source, 'ref BehResult __result')) { return 'prefix-does-not-receive-__result' }
    if (-not [regex]::IsMatch($Source, '__result = BehResult\.Continue;')) { return 'prefix-does-not-set-continue' }
    if (-not [regex]::IsMatch($Source, 'return false;')) { return 'prefix-does-not-take-over' }

    # 2) 原版手感
    if (-not [regex]::IsMatch($Source, 'pActor\.paidTax\(rate, "fx_money_paid_tax"\)')) { return 'missing-paidTax-call' }

    # 3) 安全线（镜像）
    if (-not [regex]::IsMatch($Source, 'return true;')) { return 'missing-vanilla-fallback' }
    if (-not [regex]::IsMatch($Source, 'EconReworkEnabled && cfg\.TreasuryEnabled')) { return 'missing-master-switch-safety-line' }
    if (-not [regex]::IsMatch($Source, 'if \(city == null\) return true;')) { return 'missing-null-city-safety-line' }
    if (-not [regex]::IsMatch($Source, 'if \(kingdom == null\) return true;')) { return 'missing-null-kingdom-safety-line' }

    # 4) 三个分支都走 takeAllOwnLoot
    $lootCalls = ([regex]::Matches($Source, 'pActor\.takeAllOwnLoot\(\)')).Count
    if ($lootCalls -lt 3) { return "takeAllOwnLoot-branches-incomplete ($lootCalls < 3)" }

    # 5) 提成来自配置
    if (-not [regex]::IsMatch($Source, 'UnrestConfig\.Instance\.LeaderCut')) { return 'leader-cut-not-from-config' }

    return ''
}

$violation = Get-TaxFlowViolation $patch
if ($violation -ne '') {
    Write-Host "TAX_FLOW_REROUTE_RED: $violation"
    exit 1
}

function Test-Mutation {
    param([string]$Name, [string]$Source)
    $v = Get-TaxFlowViolation $Source
    if ($v -eq '') {
        Write-Host "TAX_FLOW_REROUTE_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

Test-Mutation 'paidTax-removed' ($patch -replace 'pActor\.paidTax\(rate, "fx_money_paid_tax"\);', '')
Test-Mutation 'safety-line-removed' ($patch -replace 'EconReworkEnabled && cfg\.TreasuryEnabled', 'true')
Test-Mutation 'always-take-over' ($patch -replace 'return true;', 'return false;')
Test-Mutation 'leader-cut-hardcoded' ($patch -replace 'UnrestConfig\.Instance\.LeaderCut', '0.2f')
Test-Mutation 'loot-branch-removed' ($patch -replace 'if \(pActor\.isCityLeader\(\)\)\s*\{\s*pActor\.takeAllOwnLoot\(\);', 'if (pActor.isCityLeader()) {')

Write-Host 'TAX_FLOW_REROUTE_GREEN: full takeover + paidTax feel + safety lines + 3 loot branches + config-driven leader cut (5 mutations RED)'
exit 0
