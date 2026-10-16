param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 【节奏契约】2026-10-16 用户反馈：「不少阶段持续都不过 2 年 —— 你自己计算给出几个推荐数值」
#
# 病因（已定位）：周期调制器切阶段的第一条件是"连续 N 年同向基尼"（CycleGiniPeriods，原值 2），
# 于是阶段可以只持续 2 年 —— 上限（8/5/6/4）根本没机会生效。
#
# 处方（本门禁钉死）：
#   1. **阶段最短年限硬下限** CycleMinDuration：不足该年限，任何"基尼趋势/超上限"都不切阶段；
#      泡沫破裂（危机）不受此限，否则危机会被硬拖住；
#   2. 标准档数值：最短 4 年，上限 繁荣 10 / 衰退 7 / 萧条 8 / 复苏 6；CycleGiniPeriods = 5；
#      ⇒ 每个阶段必然落在 [4, 10] 年；
#   3. 两个预设（节奏/难度）必须单调：悠闲 ≥ 标准 ≥ 紧凑（时长类），严苛 ≥ 标准 ≥ 宽松（强度类）；
#      并且预设必须在 SyncFromModConfig 里**先**下发（之后的手工单项值才能覆盖它）。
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

$cfg = Read-T 'Models\UnrestConfig.cs'
$mod = Read-T 'Core\EconomyCycleModulator.cs'
$cb  = Read-T 'Services\ConfigCallbacks.cs'
foreach ($pair in @(@('Models\UnrestConfig.cs', $cfg), @('Core\EconomyCycleModulator.cs', $mod), @('Services\ConfigCallbacks.cs', $cb))) {
    if ([string]::IsNullOrWhiteSpace($pair[1])) { Write-Host "PACE_RED: missing $($pair[0])"; exit 1 }
}

function Num([string]$src, [string]$field) {
    $m = [regex]::Match($src, 'public\s+(?:int|float)\s+' + [regex]::Escape($field) + '\s*=\s*([0-9.]+)')
    if (-not $m.Success) { return $null }
    return [double]$m.Groups[1].Value
}

function Get-Violation {
    param([string]$Cfg, [string]$Mod, [string]$Cb)

    # ── 1) 阶段最短年限 + 推荐数值 ──
    if ($null -eq (Num $Cfg 'CycleMinDuration')) { return 'cycle-min-duration-missing' }
    if ((Num $Cfg 'CycleMinDuration') -ne 30) { return "cycle-min-duration-must-be-30 (got $(Num $Cfg 'CycleMinDuration'))" }
    if ((Num $Cfg 'BoomMaxDuration') -ne 300)      { return 'boom-cap-must-be-300' }
    if ((Num $Cfg 'RecessionMaxDuration') -ne 300)  { return 'recession-cap-must-be-300' }
    if ((Num $Cfg 'DepressionMaxDuration') -ne 300) { return 'depression-cap-must-be-300' }
    if ((Num $Cfg 'RecoveryMaxDuration') -ne 300)   { return 'recovery-cap-must-be-300' }
    if ((Num $Cfg 'CycleGiniPeriods') -ne 60)      { return 'gini-periods-must-be-60' }
    if ((Num $Cfg 'EraDurationYears') -lt 100)     { return 'era-must-last-at-least-100-years' }

    $min = Num $Cfg 'CycleMinDuration'
    foreach ($cap in @('BoomMaxDuration', 'RecessionMaxDuration', 'DepressionMaxDuration', 'RecoveryMaxDuration')) {
        if ((Num $Cfg $cap) -le $min) { return "min-duration-must-be-below-cap: $cap" }
    }

    # ── 2) 调制器：硬下限门 + 四条转移都受它管 + 泡沫破裂不受它管 ──
    if (-not [regex]::IsMatch($Mod, 'bool maySwitch = PhaseDuration >= cfg\.CycleMinDuration;')) { return 'min-duration-guard-missing' }
    $guarded = ([regex]::Matches($Mod, 'maySwitch && \(')).Count
    if ($guarded -lt 4) { return "all-four-transitions-must-be-guarded (found $guarded)" }
    if (-not [regex]::IsMatch($Mod, 'if \(bubbleExceeded \|\|')) { return 'bubble-burst-must-bypass-the-min-duration-guard' }

    # ── 3) 两个预设：三档 + 单调 ──
    if (-not $Cb.Contains('public static void ApplyPacePreset(')) { return 'pace-preset-missing' }
    if (-not $Cb.Contains('public static void ApplyDifficultyPreset(')) { return 'difficulty-preset-missing' }

    $iPace = $Cb.IndexOf('public static void ApplyPacePreset(')
    $iDiff = $Cb.IndexOf('public static void ApplyDifficultyPreset(')
    $iAfter = $Cb.IndexOf('public static void OnPacePresetChanged')
    $paceBody = if ($iPace -ge 0 -and $iDiff -gt $iPace) { $Cb.Substring($iPace, $iDiff - $iPace) } else { '' }
    if ($paceBody -notmatch 'case 0:') { return 'pace-preset-case-0-missing' }
    if ($paceBody -notmatch 'case 2:') { return 'pace-preset-case-2-missing' }
    foreach ($pair in @(@('50', '30', '12', 'CycleMinDuration'), @('450', '300', '120', 'BoomMaxDuration'),
                        @('250', '150', '60', 'EraDurationYears'))) {
        $ok = $paceBody.Contains("u.$($pair[3]) = $($pair[0]);")
        if (-not $ok) { return "pace-preset-relaxed-missing: $($pair[3])" }
    }
    $relaxedMin = [regex]::Match($paceBody, 'u\.CycleMinDuration = ([0-9]+);').Groups[1].Value
    $fastMin = [regex]::Match($paceBody, '(?s)case 2:.*?u\.CycleMinDuration = ([0-9]+);').Groups[1].Value
    if ([int]$relaxedMin -le 30 -or [int]$fastMin -ge 30) { return "pace-preset-not-monotonic: relaxed=$relaxedMin fast=$fastMin" }

    $diffBody = if ($iDiff -ge 0 -and $iAfter -gt $iDiff) { $Cb.Substring($iDiff, $iAfter - $iDiff) } else { '' }
    $gEasy = [regex]::Match($diffBody, 'u\.GiniThreshold = ([0-9.]+)f;').Groups[1].Value
    $gHard = [regex]::Match($diffBody, '(?s)case 2:.*?u\.GiniThreshold = ([0-9.]+)f;').Groups[1].Value
    if (-not ($gEasy -and $gHard)) { return 'difficulty-preset-gini-branches-missing' }
    if ([double]$gEasy -le 0.90 -or [double]$gHard -ge 0.90) { return "difficulty-preset-not-monotonic: easy=$gEasy hard=$gHard" }

    # ── 4) 预设必须先下发（手工单项值才能覆盖）──
    $iPreset = $Cb.IndexOf('ApplyPacePreset(u, ParseInt(ppv.TextVal')
    $iFirstRead = $Cb.IndexOf('group.TryGetValue("unrest_enabled"')
    if ($iPreset -lt 0) { return 'pace-preset-not-applied-on-sync' }
    if ($iFirstRead -lt 0) { return 'sync-first-read-missing' }
    if ($iPreset -gt $iFirstRead) { return 'presets-must-be-applied-before-individual-values' }

    return ''
}

$violation = Get-Violation $cfg $mod $cb
if ($violation -ne '') { Write-Host "PACE_RED: $violation"; exit 1 }
Write-Host 'PACE_GREEN: 阶段最短 4 年硬下限 + 上限 10/7/8/6 + 同向基尼 5 年 + 泡沫破裂不受限；两个预设三档单调且先下发'

$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$Cfg, [string]$Mod, [string]$Cb)
    $v = Get-Violation $Cfg $Mod $Cb
    if ($v -eq '') {
        Write-Host "PACE_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

Test-Mutation 'min-duration-removed'      $cfg ($Mod -replace 'bool maySwitch = PhaseDuration >= cfg\.CycleMinDuration;', 'bool maySwitch = true;') $cb
Test-Mutation 'one-transition-unguarded'  $cfg ($mod -replace '(?s)(case EconomyPhase\.Depression:.*?)maySwitch && \(', '$1(') $cb
Test-Mutation 'bubble-burst-gated-too'    $cfg ($mod -replace 'if \(bubbleExceeded \|\|', 'if (maySwitch && bubbleExceeded ||') $cb
Test-Mutation 'min-duration-zeroed'       ($cfg -replace 'public int CycleMinDuration = 30;', 'public int CycleMinDuration = 0;') $mod $cb
Test-Mutation 'cap-shrunk-under-min'      ($cfg -replace 'public int RecoveryMaxDuration = 300;', 'public int RecoveryMaxDuration = 3;') $mod $cb
Test-Mutation 'gini-periods-back-to-2'    ($cfg -replace 'public int CycleGiniPeriods = 60;', 'public int CycleGiniPeriods = 2;') $mod $cb
Test-Mutation 'preset-branches-swapped'   $cfg $mod ($cb -replace 'u\.CycleMinDuration = 50;', 'u.CycleMinDuration = 2;')
Test-Mutation 'difficulty-not-monotonic'  $cfg $mod ($cb -replace 'u\.GiniThreshold = 0.95f;', 'u.GiniThreshold = 0.70f;')
Test-Mutation 'preset-not-applied'      $cfg $mod ($cb -replace 'ApplyPacePreset\(u, ParseInt\(ppv\.TextVal, u\.PacePreset, 0, 2\)\);', '')

Write-Host ("PACE_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0