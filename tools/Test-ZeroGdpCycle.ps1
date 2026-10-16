$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$source = [System.IO.File]::ReadAllText((Join-Path $root 'Core\EconomyCycleModulator.cs'))
# 【2026-10-16】阶段推进改为"先过最短年限才允许按基尼/上限切换；泡沫破裂不受此限"，
# 本门禁的意图不变：①零 GDP 不得被判成"立即爆泡"（阈值 >0 的守卫在）；
# ②泡沫破裂这条危机路径不受阶段最短年限限制（否则危机会被硬拖住）。
# 三条独立断言（顺序无关）：
#   ① 阶段最短年限门存在；② 零 GDP 不得被判成"立即爆泡"（阈值 >0 的守卫在）；
#   ③ 泡沫破裂这条危机路径不受阶段最短年限限制（否则危机会被硬拖住）。
$checks = @(
    'bool maySwitch = PhaseDuration >= cfg\.CycleMinDuration;',
    'bool bubbleExceeded = bubbleThreshold > 0f && BubbleValue >= bubbleThreshold;',
    'if \(bubbleExceeded \|\|'
)
$okAll = $true
foreach ($c in $checks) { if (-not [Regex]::IsMatch($source, $c)) { $okAll = $false } }

if (-not $okAll) {
    Write-Host 'ZERO_GDP_CYCLE_RED: zero GDP is treated as an immediately burst bubble'
    exit 1
}

Write-Host 'ZERO_GDP_CYCLE_GREEN: empty economies do not trigger a zero-threshold bubble burst'
exit 0
