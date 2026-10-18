param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 【W5-告警预算】2026-10-18 用户要求"继续推进"，本轮把编译告警从 26 清到 0。
#
# 本门禁守两件事：
#   1. **告警预算**：编译告警必须 ≤6（W5 目标）。errors.txt 里有几条算几条；
#      若 errors.txt 不存在（未构建）则跳过这一项（不假绿：会打印 SKIP）。
#   2. **清告警时发现的两处真 bug 不许回来**（这两条才是重点，告警只是线索）：
#      · UnrestEngine.GetState 里那段无条件 `return 3;`（已删除的"街头起义"状态残留）
#        会让「已叛乱 / 累积中」两个判断全成不可达代码 ⇒ HUD 的「震荡状态」栏永远空白；
#      · BankEngine.EvaluatePlayer 只把存款加进 Reserves、**没记本年 intake**
#        ⇒「超额回流」把全部储备当超额发掉 ⇒ 银行永远攒不下钱、贷款额度形同虚设。
#
# 含变异自证。
# ─────────────────────────────────────────────────────────────────────────────

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)

function Read-S([string]$rel) {
    $p = Join-Path $Root $rel
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { return $null }
    return [System.IO.File]::ReadAllText($p, $utf8)
}

$unrest = Read-S 'Core\UnrestEngine.cs'
$bank = Read-S 'Core\BankEngine.cs'
$kit = Read-S 'UI\CityPanelKit.cs'
$errorsPath = Join-Path $Root 'errors.txt'

# 去注释：注释里提到被禁写法不算违规（本次实际踩到：修 bug 时写的说明里含 `return 3;`）
function Strip-Comments([string]$s) {
    if ($s -eq $null) { return $null }
    $s = [regex]::Replace($s, '(?s)/\*.*?\*/', '')
    $s = [regex]::Replace($s, '(?m)//.*$', '')
    return $s
}

function Get-Violation([string]$pUnrest, [string]$pBank, [string]$pKit) {
    $pUnrest = Strip-Comments $pUnrest
    $pBank = Strip-Comments $pBank
    $pKit = Strip-Comments $pKit
    if ($pUnrest -eq $null) { return 'missing-source: Core\UnrestEngine.cs' }
    if ($pBank -eq $null) { return 'missing-source: Core\BankEngine.cs' }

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

    # ── 3) 玩家城账本必须记本年 intake（否则超额回流把全部储备发掉）──
    #    注：`ledger.` 前缀只出现在玩家城路径，AI 路径用的是 `bank.`，所以对全文件断言即可；
    #    切方法体的正则曾因缩进差异多吞了后面一个方法，反而误报。
    if ($pBank -notmatch 'private static long EvaluatePlayer\(') { return 'evaluate-player-must-exist' }
    if ($pBank -notmatch 'ledger\.DepositsThisYear = 0;') { return 'player-ledger-must-reset-the-yearly-intake' }
    if ($pBank -notmatch 'ledger\.DepositsThisYear \+= dep;') { return 'player-ledger-must-record-the-yearly-intake' }
    return ''
}

$violation = Get-Violation $unrest $bank $kit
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
function Test-Mutation([string]$Name, [string]$U, [string]$B, [string]$K) {
    $v = Get-Violation $U $B $K
    if ($v -eq '') {
        Write-Host "BUILD_HYGIENE_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

Test-Mutation 'state-3-came-back'      ($unrest -replace 'if \(st\.HasRebelled\)', '{ return 3; } if (st.HasRebelled)') $bank $kit
Test-Mutation 'rebelled-branch-gone'   ($unrest -replace 'if \(st\.HasRebelled\)', 'if (false)') $bank $kit
Test-Mutation 'panel-branches-on-3'    $unrest $bank ($kit + ' var x = state == 3 ? 1 : 0;')
Test-Mutation 'intake-reset-gone'      $unrest ($bank -replace 'ledger\.DepositsThisYear = 0;', '') $kit
Test-Mutation 'intake-not-recorded'    $unrest ($bank -replace 'ledger\.DepositsThisYear \+= dep;', '') $kit

Write-Host "BUILD_HYGIENE_OK: 告警预算 + GetState/银行 intake 两处真 bug 契约 + $($script:MutationCount) 变异 RED"
