param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 【W3.1 配置单一来源】2026-10-17
#
# 目标（重构总纲 v3.0）：**新增一个配置键只改 1 处**。原来的"5 处同步"是：
#   ① default_config.json  ② Models/UnrestConfig.cs 字段与默认值
#   ③ Services/ConfigCallbacks.cs 里的逐行 group.TryGetValue(...) 解析
#   ④ ui/locales/ 6 种语言的显示键        ⑤ 门禁表
#
# 本次把 ③ 的 134 条"标量键解析"收敛到 SyncFromModConfig 里的**一个 switch**（生成段）：
#   foreach (var kvp in group) { var v = kvp.Value; switch (kvp.Key) { case "key": ... } }
# 顺序必须保持：预设先落地 → 逐项覆盖（手工改过 config.json 的单项值优先于预设）。
#
# 仍允许手写的只有 10 个"特殊逻辑"键（预设派发 / 多字段联动 / 字符串热键）。
# ─────────────────────────────────────────────────────────────────────────────

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)

function Read-T([string]$rel) {
    $p = Join-Path $Root $rel
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { return $null }
    return [System.IO.File]::ReadAllText($p, $utf8)
}

$cb = Read-T 'Services\ConfigCallbacks.cs'
$unrest = Read-T 'Models\UnrestConfig.cs'
if ([string]::IsNullOrWhiteSpace($cb) -or [string]::IsNullOrWhiteSpace($unrest)) {
    Write-Host 'CONFIG_SINGLE_SOURCE_RED: missing ConfigCallbacks.cs / UnrestConfig.cs'
    exit 1
}

# 允许保留手写的 10 个特殊键
$SpecialKeys = @(
    'pace_preset', 'difficulty_preset',
    'specialty_output_base', 'specialty_scarcity_factor', 'specialty_price_max',
    'national_trade_max_per_city', 'perf_preset',
    'estates_recompute_years', 'market_recompute_years',
    'nation_claim_hotkey'
)

# 必须存在于生成段里的"哨兵键"（覆盖 bool/int/float 三类 + R5 新键）
# 【Wave1 · 1-D】国债/皇店移除后 switch 少 9 条 case（含 royal_venture_* / nation_debt_*），阈值从 130 校准到 125。
# 哨兵键同步去掉 nation_debt_rate / royal_venture_share（它们已随 D6 决策删除），改用仍在的 monopoly_rate 作替代哨兵。
$SentinelKeys = @('econ_rework_enabled', 'labor_wage_base', 'monopoly_rate', 'treasury_enabled', 'specialty_enabled')

function Get-Violation {
    param([string]$Cb, [string]$Unrest)

    if ($Cb -notmatch 'W3\.1 配置单一来源') { return 'single-source-block-marker-missing' }
    if ($Cb -notmatch 'foreach \(var kvp in group\)') { return 'single-source-loop-missing' }
    if ($Cb -notmatch 'switch \(kvp\.Key\)') { return 'single-source-switch-missing' }

    # 顺序：预设必须先落地
    $iPreset = $Cb.IndexOf('ApplyDifficultyPreset(u, ParseInt(dpv.TextVal')
    $iBlock = $Cb.IndexOf('W3.1 配置单一来源')
    if ($iPreset -lt 0) { return 'difficulty-preset-call-missing' }
    if ($iBlock -lt 0) { return 'single-source-block-marker-missing' }
    if ($iPreset -gt $iBlock) { return 'preset-must-be-applied-before-scalar-keys' }

    # case 数量与唯一性
    $cases = [regex]::Matches($Cb, '(?m)^\s*case "(?<k>[a-z0-9_]+)": u\.(?<f>[A-Za-z0-9_]+) =')
    # 【Wave1 · 1-D】国债/皇店移除后 switch 少 9 条 case（含 royal_venture_* / nation_debt_*），阈值从 130 校准到 125。
if ($cases.Count -lt 125) { return "scalar-case-count-too-low: $($cases.Count)" }
    $dup = $cases | ForEach-Object { $_.Groups['k'].Value } | Group-Object | Where-Object { $_.Count -gt 1 } | Select-Object -First 1
    if ($dup) { return "duplicate-case-key: $($dup.Name)" }

    # 每个 case 的字段必须在 UnrestConfig 里真实声明
    foreach ($m in $cases) {
        $f = $m.Groups['f'].Value
        if (-not [regex]::IsMatch($Unrest, 'public\s+[A-Za-z0-9_<>\.\[\]]+\s+' + [regex]::Escape($f) + '\s*(=|;)')) {
            return "case-field-not-declared: $f"
        }
    }

    # 哨兵键必须都在
    foreach ($k in $SentinelKeys) {
        if ($Cb -notmatch ('case "' + [regex]::Escape($k) + '"')) { return "sentinel-case-missing: $k" }
    }

    # 手写 TryGetValue 只允许出现在 10 个特殊键上
    $hand = [regex]::Matches($Cb, 'group\.TryGetValue\("(?<k>[a-z0-9_]+)"')
    foreach ($m in $hand) {
        $k = $m.Groups['k'].Value
        if ($SpecialKeys -notcontains $k) { return "hand-written-parse-not-allowed: $k" }
    }
    return ''
}

$v = Get-Violation $cb $unrest
if ($v -ne '') { Write-Host "CONFIG_SINGLE_SOURCE_RED: $v"; exit 1 }

$caseCount = ([regex]::Matches($cb, '(?m)^\s*case "[a-z0-9_]+": u\.[A-Za-z0-9_]+ =')).Count
$handCount = ([regex]::Matches($cb, 'group\.TryGetValue\("[a-z0-9_]+"')).Count
Write-Host "CONFIG_SINGLE_SOURCE_GREEN: 标量键 $caseCount 条收敛进单一 switch；手写仅 $handCount 处（均为特殊逻辑键）；预设先于逐项；字段全部真实声明"

$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$Cb2, [string]$Unrest2)
    $vv = Get-Violation $Cb2 $Unrest2
    if ($vv -eq '') {
        Write-Host "CONFIG_SINGLE_SOURCE_RED: mutation '$Name' did not turn RED"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $vv"
}

Test-Mutation 'block-marker-removed'   ($cb -replace 'W3\.1 配置单一来源', 'removed marker') $unrest
Test-Mutation 'switch-removed'         ($cb -replace 'switch \(kvp\.Key\)', 'switch (kvp.Value)') $unrest
Test-Mutation 'sentinel-case-removed'  ($cb -replace '(?m)^\s*case "labor_wage_base":.*$', '') $unrest
Test-Mutation 'field-renamed-to-ghost' ($cb -replace '(?m)^(\s*case "labor_wage_base": u\.)LaborWageBase', '${1}NoSuchFieldXyz') $unrest
Test-Mutation 'duplicate-case-key'     ($cb -replace '(?m)^(\s*case "treasury_enabled":)', '                    case "labor_wage_base": u.LaborWageBase = 1f; break;\n$1') $unrest
$mOrder = $cb -replace '(?m)^(\s*)public static void SyncFromModConfig\(\)', ('$1public static void SyncFromModConfig()' + "`r`n" + '$1    // W3.1 配置单一来源（故意提前，模拟把 switch 放到预设之前）')
Test-Mutation 'block-before-preset'    $mOrder $unrest
$mHand = $cb -replace '(?m)^(\s*var u = UnrestConfig\.Instance;)', ('                if (group.TryGetValue("brand_new_key", out var bnk)) u.LaborWageBase = 1f;' + "`r`n" + '$1')
Test-Mutation 'new-hand-written-key'   $mHand $unrest
# 【Wave1 · 1-D】royal_venture_share 已随皇店移除；改用仍存在的 monopoly_rate 做同一变异。
Test-Mutation 'case-field-undeclared'  ($cb -replace '(?m)^(\s*case "monopoly_rate": u\.)MonopolyRate', '${1}GhostField') $unrest

Write-Host ("CONFIG_SINGLE_SOURCE_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
