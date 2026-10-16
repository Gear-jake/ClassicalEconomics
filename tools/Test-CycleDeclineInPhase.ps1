param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 【衰退/萧条必须真的"衰"】2026-10-16 用户实机反馈：
#   「衰落怎么只有开始会暴跌，后面增长的那么快」
#
# 病因（读代码定位）：
#   · ApplyPhasePolicies 里衰退/萧条/复苏三阶段**只恢复默认税率**，没有任何持续压力；
#   · 唯一减少财富的是泡沫破裂那**一次性**蒸发；
#   · 而工资 PayWage = LaborWageBase × 生产率 × WageMult，**完全不看阶段**
#   ⇒ 财富崩一次后按原速重新涨回去，曲线像"暴跌 + 再吹大"，不像衰退。
#
# 处方（本门禁钉死）：
#   1. 阶段**收入乘数**：繁荣 > 1 > 复苏 > 衰退 > 萧条（萧条腰斩），且工资必须乘它；
#   2. 衰退/萧条期**每年通缩抽水**（对全体文明硬币按比例蒸发），萧条抽水 > 衰退抽水 > 0；
#      繁荣/复苏**不许**抽水（否则周期就只剩"一直跌"）；
#   3. 抽水对**小额持有者不设保底**（≥10 金才至少扣 1），避免最穷者被按 100% 比例蒸发；
#   4. 难度预设必须单调（宽松 < 标准 < 严苛）。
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

$cfg  = Read-T 'Models\UnrestConfig.cs'
$mod  = Read-T 'Core\EconomyCycleModulator.cs'
$lab  = Read-T 'Core\LaborEngine.cs'
$cb   = Read-T 'Services\ConfigCallbacks.cs'
foreach ($pair in @(@('Models\UnrestConfig.cs', $cfg), @('Core\EconomyCycleModulator.cs', $mod),
                    @('Core\LaborEngine.cs', $lab), @('Services\ConfigCallbacks.cs', $cb))) {
    if ([string]::IsNullOrWhiteSpace($pair[1])) { Write-Host "CYCLE_DECLINE_RED: missing $($pair[0])"; exit 1 }
}

function Num([string]$src, [string]$field) {
    $m = [regex]::Match($src, 'public\s+(?:float|int)\s+' + [regex]::Escape($field) + '\s*=\s*([0-9.]+)f?')
    if (-not $m.Success) { return $null }
    return [double]$m.Groups[1].Value
}

function Get-Violation {
    param([string]$Cfg, [string]$Mod, [string]$Lab, [string]$Cb)

    # ── 1) 收入乘数：存在 + 排序 ──
    foreach ($f in @('PhaseIncomeBoom', 'PhaseIncomeRecovery', 'PhaseIncomeRecession', 'PhaseIncomeDepression',
                     'RecessionShrinkPerYear', 'DepressionShrinkPerYear')) {
        if ($null -eq (Num $Cfg $f)) { return "phase-pressure-field-missing: $f" }
    }
    $boom = Num $Cfg 'PhaseIncomeBoom'; $rec = Num $Cfg 'PhaseIncomeRecovery'
    $res = Num $Cfg 'PhaseIncomeRecession'; $dep = Num $Cfg 'PhaseIncomeDepression'
    if ($boom -le 1.0) { return "boom-income-must-exceed-1 (got $boom)" }
    if (-not ($boom -gt $rec -and $rec -gt $res -and $res -gt $dep)) { return "income-multipliers-must-decline: boom=$boom recovery=$rec recession=$res depression=$dep" }
    if ($dep -ge 0.7) { return "depression-income-must-be-clearly-cut (got $dep, want < 0.7)" }

    $reShrink = Num $Cfg 'RecessionShrinkPerYear'; $deShrink = Num $Cfg 'DepressionShrinkPerYear'
    if ($reShrink -le 0) { return 'recession-shrink-must-be-positive' }
    if (-not ($deShrink -gt $reShrink)) { return "depression-shrink-must-exceed-recession: $deShrink vs $reShrink" }

    # ── 2) 工资必须乘收入乘数 ──
    if ($Lab -notmatch 'EconomyCycleModulator\.IncomeMultiplier\(\)') { return 'wage-must-be-scaled-by-phase-income-multiplier' }
    if ($Lab -notmatch 'ProductivityOf\(code\) \* WageMult\(actor\) \* phaseMult') { return 'wage-multiplier-must-apply-to-the-whole-wage-term' }

    # ── 3) 抽水只许在衰退/萧条 ──
    if ($Mod -notmatch 'public static float IncomeMultiplier\(\)') { return 'income-multiplier-method-missing' }
    if ($Mod -notmatch 'private static void ApplyDeflationDrag\(float pRatio, string pPhaseName\)') { return 'deflation-drag-method-missing' }
    # 按"分支体"判定（用窗口正则会把相邻分支的抽水误当成自己的 —— 已踩过一次）
    # 只在 ApplyPhasePolicies 里找（文件里别处也有按阶段的 switch，会把分支体取错 —— 已踩过一次）
    $pol = $Mod.Substring($Mod.IndexOf('private static void ApplyPhasePolicies'))
    $boomBody = [regex]::Match($pol, '(?s)case EconomyPhase\.Boom:(.*?)break;').Groups[1].Value
    $resBody  = [regex]::Match($pol, '(?s)case EconomyPhase\.Recession:(.*?)break;').Groups[1].Value
    $depBody  = [regex]::Match($pol, '(?s)case EconomyPhase\.Depression:(.*?)break;').Groups[1].Value
    $recBody  = [regex]::Match($pol, '(?s)case EconomyPhase\.Recovery:(.*?)break;').Groups[1].Value
    if ($resBody -notmatch 'ApplyDeflationDrag\(cfg\.RecessionShrinkPerYear') { return 'recession-must-apply-deflation-drag' }
    if ($depBody -notmatch 'ApplyDeflationDrag\(cfg\.DepressionShrinkPerYear') { return 'depression-must-apply-deflation-drag' }
    if ($boomBody -match 'ApplyDeflationDrag\(') { return 'boom-must-not-drain-money' }
    if ($recBody -match 'ApplyDeflationDrag\(') { return 'recovery-must-not-drain-money' }

    # ── 4) 抽水实现：按比例 + 小额不设保底 ──
    $drag = [regex]::Match($Mod, '(?s)private static void ApplyDeflationDrag.*?\n        \}').Value
    if ($drag -notmatch 'actor\.addMoney\(-evap\)') { return 'drag-must-evaporate-coins' }
    if ($drag -notmatch 'Mathf\.RoundToInt\(coins \* pRatio\)') { return 'drag-must-be-proportional' }
    if ($drag -notmatch 'if \(evap < 1 && coins >= 10\) evap = 1;') { return 'drag-must-not-wipe-tiny-holders' }

    # ── 5) 危机路径还在（泡沫破裂仍是一次性暴跌）──
    if ($Mod -notmatch 'private static void TriggerBubbleBurst\(\)') { return 'bubble-burst-must-remain' }

    # ── 6) 难度预设单调 ──
    $easy = [regex]::Match($Cb, 'u\.DepressionShrinkPerYear = ([0-9.]+)f;').Groups[1].Value
    $hard = [regex]::Match($Cb, '(?s)case 2:[\s\S]{0,900}?u\.DepressionShrinkPerYear = ([0-9.]+)f;').Groups[1].Value
    if (-not ($easy -and $hard)) { return 'difficulty-preset-shrink-missing' }
    if ([double]$easy -ge 0.02 -or [double]$hard -le 0.02) { return "difficulty-shrink-not-monotonic: easy=$easy hard=$hard" }

    return ''
}

$violation = Get-Violation $cfg $mod $lab $cb
if ($violation -ne '') { Write-Host "CYCLE_DECLINE_RED: $violation"; exit 1 }
Write-Host 'CYCLE_DECLINE_GREEN: 阶段收入乘数（繁荣>1>复苏>衰退>萧条）+ 衰退/萧条逐年通缩抽水 + 繁荣复苏不抽水 + 工资已乘阶段乘数'

$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$Cfg, [string]$Mod, [string]$Lab, [string]$Cb)
    $v = Get-Violation $Cfg $Mod $Lab $Cb
    if ($v -eq '') {
        Write-Host "CYCLE_DECLINE_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

Test-Mutation 'wage-ignores-phase'        $cfg $mod ($lab -replace '\* phaseMult', '') $cb
Test-Mutation 'depression-no-drag'        $cfg ($mod -replace 'ApplyDeflationDrag\(cfg\.DepressionShrinkPerYear, "萧条"\);', '') $lab $cb
Test-Mutation 'recession-no-drag'         $cfg ($mod -replace 'ApplyDeflationDrag\(cfg\.RecessionShrinkPerYear, "衰退"\);', '') $lab $cb
Test-Mutation 'boom-drains-too'           $cfg ($mod -replace 'case EconomyPhase\.Boom:\s*\n\s*ApplyBoomPolicy\(cfg\);', "case EconomyPhase.Boom:`n                    ApplyBoomPolicy(cfg);`n                    ApplyDeflationDrag(0.01f, ""繁荣"");") $lab $cb
Test-Mutation 'shrink-order-flipped'      ($cfg -replace 'public float RecessionShrinkPerYear = 0.005f;', 'public float RecessionShrinkPerYear = 0.05f;') $mod $lab $cb
Test-Mutation 'income-order-broken'       ($cfg -replace 'public float PhaseIncomeDepression = 0.55f;', 'public float PhaseIncomeDepression = 1.20f;') $mod $lab $cb
Test-Mutation 'tiny-holders-wiped'        $cfg ($mod -replace 'if \(evap < 1 && coins >= 10\) evap = 1;', 'if (evap < 1) evap = 1;') $lab $cb
Test-Mutation 'difficulty-not-monotonic'  $cfg $mod $lab ($cb -replace 'u\.DepressionShrinkPerYear = 0.035f;', 'u.DepressionShrinkPerYear = 0.001f;')
Test-Mutation 'bubble-burst-removed'      $cfg ($mod -replace 'private static void TriggerBubbleBurst\(\)', 'private static void TriggerBubbleBurstX()') $lab $cb

Write-Host ("CYCLE_DECLINE_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
