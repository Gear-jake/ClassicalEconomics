param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 【繁荣期时长契约】2026-10-17（实机反馈："几乎看不见繁荣"）
#
# 实机日志抓到的真相：
#   经济繁荣（第 116 年，上一阶段持续 1 年）→ 经济衰退（第 117 年 …）
#   经济繁荣（第 267 年 → 第 268 年 …）
#   —— 每轮 ~100 年里繁荣只占 **1 年**，所以图表色带上那片绿色几乎看不见。
#
# 两个真因（都在本门禁里钉死，禁止回归）：
#   A. **泡沫阈值口径错**：小世界走 `gdp * 0.1f`（GDP 222 ⇒ 阈值 22 金），
#      而繁荣期一年的实际泡沫累积是几十~几百金 ⇒ 阈值第一年就被越过 ⇒ 繁荣秒爆。
#      正确口径必须与**年累积同单位**：阈值 = max(绝对阈值, 年泡沫 × 繁荣上限年数)。
#   B. **"至少 1 金/人"保底把注资放大成造钱**：GDP 222、文明 513 人 ⇒ 意图 3 金（1.5%），
#      保底后真注入 513 金（**154 倍**）。现在人均向下取整、不足 1 金则不注资，绝不放大。
#   C. 顺带：阶段切换日志原来先清零再打印 ⇒ `上一阶段持续 N 年` 恒为 1（无法核对时长）。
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

$cyc = Read-T 'Core\EconomyCycleModulator.cs'
if ([string]::IsNullOrWhiteSpace($cyc)) { Write-Host 'BOOM_RED: missing Core\EconomyCycleModulator.cs'; exit 1 }

function Strip-Comments([string]$s) {
    $s = [regex]::Replace($s, '(?s)/\*.*?\*/', '')
    return ($s -replace '(?m)//.*$', '')
}
function Get-Violation {
    param([string]$Cyc)
    $Cyc = Strip-Comments $Cyc

    # ── A) 泡沫阈值必须与年累积同单位 ──
    if ($Cyc -notmatch 'float yearBubble = Mathf\.Max\(1f, _lastBoomStimulus\) \* cfg\.BoomBubbleFactor;') {
        return 'bubble-threshold-must-be-derived-from-yearly-accumulation'
    }
    if ($Cyc -notmatch 'float bubbleThreshold = Mathf\.Max\(cfg\.BubbleThreshold, yearBubble \* cfg\.BoomMaxDuration\);') {
        return 'bubble-threshold-must-allow-a-full-boom'
    }
    if ($Cyc -match 'gdp \* 0\.1f') { return 'scale-dependent-tiny-threshold-came-back' }
    if ($Cyc -match 'cfg\.BubbleThreshold / \(cfg\.BubbleThreshold \+ gdp\)') { return 'harmonic-threshold-came-back' }

    # ── A2) 年累积速率要有来源：上一年实际注入额 ──
    if ($Cyc -notmatch 'private static float _lastBoomStimulus;') { return 'missing-last-boom-stimulus-field' }
    if ($Cyc -notmatch '_lastBoomStimulus = actualStimulus;') { return 'boom-policy-must-record-actual-stimulus' }
    if ($Cyc -notmatch '_lastBoomStimulus = 0f;') { return 'world-reset-must-clear-last-boom-stimulus' }

    # ── B) 禁止"至少 1 金/人"的放大保底 ──
    if ($Cyc -match 'Mathf\.Max\(1, Mathf\.RoundToInt\(stimulus') { return 'money-printing-floor-came-back' }
    if ($Cyc -match 'Mathf\.Max\(1f, Mathf\.RoundToInt\(stimulus') { return 'money-printing-floor-came-back' }
    if ($Cyc -notmatch '\(int\)Mathf\.Floor\(stimulus / EconomyEngine\.AliveActorCount\)') {
        return 'per-actor-share-must-round-down'
    }
    if ($Cyc -notmatch '繁荣期刺激跳过：人均不足 1 金') { return 'must-log-the-skip-honestly' }

    # ── C) 日志：先记时长再清零 ──
    if ($Cyc -notmatch 'int lastedYears = PhaseDuration;') { return 'phase-log-must-capture-the-duration' }
    $iPad = $Cyc.IndexOf('int lastedYears = PhaseDuration;')
    $iReset = $Cyc.IndexOf('PhaseDuration = 1;', [Math]::Max(0, $iPad))
    if ($iPad -lt 0 -or $iReset -lt 0 -or $iPad -gt $iReset) { return 'duration-must-be-captured-before-reset' }
    if ($Cyc -notmatch '上一阶段持续 \{lastedYears\} 年') { return 'log-must-print-the-captured-duration' }
    if ($Cyc -match '上一阶段持续 \{PhaseDuration\} 年') { return 'log-still-prints-the-reset-counter' }

    return ''
}

$violation = Get-Violation $cyc
if ($violation -ne '') { Write-Host "BOOM_RED: $violation"; exit 1 }
Write-Host 'BOOM_GREEN: 泡沫阈值 = max(绝对阈值, 年泡沫×繁荣上限)（同单位）+ 人均注资向下取整且不足 1 金不注资（禁止放大造钱）+ 阶段时长先记后清零'

$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$Cyc)
    $v = Get-Violation $Cyc
    if ($v -eq '') {
        Write-Host "BOOM_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

Test-Mutation 'tiny-threshold-came-back'   ($cyc -replace 'float bubbleThreshold = Mathf\.Max\(cfg\.BubbleThreshold, yearBubble \* cfg\.BoomMaxDuration\);', 'float bubbleThreshold = gdp * 0.1f;')
Test-Mutation 'harmonic-threshold-back'    ($cyc -replace 'float bubbleThreshold = Mathf\.Max\(cfg\.BubbleThreshold, yearBubble \* cfg\.BoomMaxDuration\);', 'float bubbleThreshold = gdp * (cfg.BubbleThreshold / (cfg.BubbleThreshold + gdp));')
Test-Mutation 'threshold-ignores-years'    ($cyc -replace 'yearBubble \* cfg\.BoomMaxDuration', 'yearBubble')
Test-Mutation 'no-stimulus-recorded'       ($cyc -replace '_lastBoomStimulus = actualStimulus;', '')
Test-Mutation 'reset-keeps-stale-stimulus' ($cyc -replace '\r?\n\s*_lastBoomStimulus = 0f;', '')
Test-Mutation 'printing-floor-came-back'   ($cyc -replace '\(int\)Mathf\.Floor\(stimulus / EconomyEngine\.AliveActorCount\)', 'Mathf.Max(1, Mathf.RoundToInt(stimulus / EconomyEngine.AliveActorCount))')
Test-Mutation 'no-skip-log'                ($cyc -replace '繁荣期刺激跳过：人均不足 1 金', '')
Test-Mutation 'duration-captured-late'     ($cyc -replace 'int lastedYears = PhaseDuration;', 'int lastedYears = 0;')
Test-Mutation 'log-prints-reset-counter'   ($cyc -replace '上一阶段持续 \{lastedYears\} 年', '上一阶段持续 {PhaseDuration} 年')

Write-Host ("BOOM_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
