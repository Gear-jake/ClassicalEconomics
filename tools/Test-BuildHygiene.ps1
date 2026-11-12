param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 构建卫生 + 两处历史真 bug 的回归契约门禁
#
# 由来（W5，2026-10-08）：修 bug 时顺手把"为什么这么写"钉成门禁，避免复发。
#   1. UnrestEngine.GetState 不许再无条件 `return 3;`（状态 3 = 已删除的街头起义），
#      且必须正确上报"已起义"(2) 与"积累中"(1)；
#   2. CityPanelKit 不许再有 `state == 3` 分支（街头起义已删）；
#   3. 编译告警预算 ≤6（W5 目标）：errors.txt 里有几条算几条，未构建则跳过。
#
# 【W3-A 2026-11-12】原第 3 条「玩家城账本必须记本年 intake」随**银行系统整体删除**
#   （Core\BankEngine.cs 已删，EvaluatePlayer / DepositsThisYear 不复存在）而移除；
#   本文件不再读该源码，两处对应变异也一并删除。
#
# 教训：改过 .ps1 之后必须跑 tools\Fix-Ps1Bom.ps1（编辑工具会剥 BOM）。
# ─────────────────────────────────────────────────────────────────────────────

$ErrorActionPreference = 'Stop'

$utf8 = New-Object System.Text.UTF8Encoding($false)
$root = $PSScriptRoot
if (-not $root) { $root = $Root }
$Root = Split-Path -Parent $PSScriptRoot

function Read-S([string]$rel) {
    $p = Join-Path $Root $rel
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { return $null }
    return [System.IO.File]::ReadAllText($p, $utf8)
}

$unrest = Read-S 'Core\UnrestEngine.cs'
$kit = Read-S 'UI\CityPanelKit.cs'
$errorsPath = Join-Path $Root 'errors.txt'

# 去注释：注释里提到被禁写法不算违规（本次实际踩到：修 bug 时写的说明里含 `return 3;`）
function Strip-Comments([string]$s) {
    if ($s -eq $null) { return $null }
    $s = [regex]::Replace($s, '(?s)/\*.*?\*/', '')
    $s = [regex]::Replace($s, '(?m)//.*$', '')
    return $s
}

function Get-Violation([string]$pUnrest, [string]$pKit) {
    $pUnrest = Strip-Comments $pUnrest
    $pKit = Strip-Comments $pKit
    if ($pUnrest -eq $null) { return 'missing-source: Core\UnrestEngine.cs' }

    # ── 1) GetState 不许再有无条件 return 3（状态 3 = 已删除的街头起义）──
    $m = [regex]::Match($pUnrest, '(?s)public static int GetState\(long kingdomId, out int elapsedYears\)\s*\{(.*?)\n        \}')
    if (-not $m.Success) { return 'get-state-must-exist' }
    $body = $m.Groups[1].Value
    if ($body -match 'return 3;') { return 'get-state-must-not-return-state-3' }
    if ($body -notmatch 'if \(st\.HasRebelled\)') { return 'get-state-must-report-rebelled' }
    if ($body -notmatch 'return 2;') { return 'get-state-must-return-2-when-rebelled' }
    if ($body -notmatch 'return 1;') { return 'get-state-must-return-1-while-accumulating' }

    # ── 2) 城市面板不许再有 state == 3（街头起义）分支 ──
    if ($pKit -match 'state == 3') { return 'city-panel-must-not-branch-on-state-3' }

    # ── 3) 【W3-A】银行 intake 契约已随银行系统删除（不在此校验）──
    return ''
}

$violation = Get-Violation $unrest $kit
if ($violation -ne '') {
    Write-Host "BUILD_HYGIENE_RED: $violation"
    exit 1
}

# ── 告警预算 ──
if (Test-Path -LiteralPath $errorsPath -PathType Leaf) {
    $warns = @([System.IO.File]::ReadAllLines($errorsPath, $utf8) | Where-Object { $_ -match 'warning CS' })
    if ($warns.Count -gt 6) {
        Write-Host "BUILD_HYGIENE_RED: warning-budget-exceeded ($($warns.Count) > 6)"
        $warns | Select-Object -First 8 | ForEach-Object { Write-Host "    $_" }
        exit 1
    }
    Write-Host "BUILD_HYGIENE_WARNINGS: $($warns.Count) (budget 6)"
} else {
    Write-Host 'BUILD_HYGIENE_SKIP: errors.txt 不存在（未构建）—— 告警预算这一项未校验'
}

# ── 变异自证 ──
$script:MutationCount = 0
function Test-Mutation([string]$Name, [string]$U, [string]$K) {
    $v = Get-Violation $U $K
    if ($v -eq '') {
        Write-Host "BUILD_HYGIENE_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

Test-Mutation 'state-3-came-back'      ($unrest -replace 'if \(st\.HasRebelled\)', '{ return 3; } if (st.HasRebelled)') $kit
Test-Mutation 'rebelled-branch-gone'   ($unrest -replace 'if \(st\.HasRebelled\)', 'if (false)') $kit
Test-Mutation 'panel-branches-on-3'    $unrest ($kit + ' var x = state == 3 ? 1 : 0;')

Write-Host "BUILD_HYGIENE_OK: 告警预算 + GetState 状态机契约 + $($script:MutationCount) 变异 RED（银行 intake 契约随银行系统删除）"

