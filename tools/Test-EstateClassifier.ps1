param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

$ErrorActionPreference = 'Stop'

# ─────────────────────────────────────────────────────────────────────────────
# R2 阶层分类器门禁（结构）：
#
#   1. 映射表**覆盖 UnitProfession 全部有效值**（King / Leader / Warrior / Unit / Nothing）——
#      `Nothing` 必须落平民，漏一个值就 RED（这是分类器的正确性底线）；
#   2. 全部数值来自 UnrestConfig，源码里**不得出现字面量税率/应税能力**
#      （总纲硬规则：数值进配置）；
#   3. 分类是**年度批处理**（ClassifyAll 由年度入口调），不是每帧；
#   4. 个人财富读 `Actor.money`（**不是 `loot`** —— loot 是战利品）；
#   5. 市民线来自本城 Unit 财富百分位，且**只排本城**（禁止全图排序）；
#   6. 只写每城聚合 4 个 int（EstatePop），**不逐人打 tag**。
#
# 含变异测试：漏 Warrior / 税率写死 / 改成 loot / 全图排序 / 逐人写 tag → 必须 RED。
# ─────────────────────────────────────────────────────────────────────────────

$utf8 = New-Object System.Text.UTF8Encoding($false)

$classifierPath = Join-Path $Root 'Core\Estates\EstateClassifier.cs'
$profilePath    = Join-Path $Root 'Core\Estates\EstateProfile.cs'
if (-not (Test-Path -LiteralPath $classifierPath -PathType Leaf)) {
    Write-Host 'ESTATE_CLASSIFIER_RED: Core\Estates\EstateClassifier.cs not found'
    exit 1
}
if (-not (Test-Path -LiteralPath $profilePath -PathType Leaf)) {
    Write-Host 'ESTATE_CLASSIFIER_RED: Core\Estates\EstateProfile.cs not found'
    exit 1
}
$src  = [System.IO.File]::ReadAllText($classifierPath, $utf8)
$prof = [System.IO.File]::ReadAllText($profilePath, $utf8)

function Get-EstateViolation {
    param([string]$Classifier, [string]$Profile)

    if ([string]::IsNullOrWhiteSpace($Classifier)) { return 'classifier-source-missing' }
    if ([string]::IsNullOrWhiteSpace($Profile))    { return 'profile-source-missing' }

    # ── 1) 映射覆盖 UnitProfession 全部有效值（Baby 已废弃不算）──
    #     ClassifyCity 的分类 switch 与 EstateOf 的判定 switch **各要一份**，
    #     所以每个 case 的出现次数必须是 2（漏掉一处 = 聚合数与逐人判定不一致）。
    if (-not [regex]::IsMatch($Classifier, 'case UnitProfession\.King:'))       { return 'missing-King-branch' }
    if (-not [regex]::IsMatch($Classifier, 'case UnitProfession\.Leader:'))     { return 'missing-Leader-branch' }
    if (-not [regex]::IsMatch($Classifier, 'case UnitProfession\.Warrior:'))    { return 'missing-Warrior-branch' }
    if (-not [regex]::IsMatch($Classifier, 'case UnitProfession\.Unit:'))       { return 'missing-Unit-branch' }
    if (-not [regex]::IsMatch($Classifier, 'default:'))                          { return 'missing-default-branch-for-Nothing' }
    foreach ($c in 'King','Leader','Warrior','Unit') {
        $n = ([regex]::Matches($Classifier, "case UnitProfession\.$c")).Count
        if ($n -ne 2) { return "profession-branch-$c-count-$n-expected-2" }
    }

    # ── 2) 数值全部来自配置（Profile 里不得出现税率/容��度的字面量赋值）──
    if (-not [regex]::IsMatch($Profile, 'UnrestConfig.Instance'))                 { return 'profile-not-reading-config' }
    foreach ($k in 'EstateRateNoble','EstateRateSoldier','EstateRateBurgher','EstateRateCommoner',
                    'EstateCapacityNoble','EstateCapacitySoldier','EstateCapacityBurgher','EstateCapacityCommoner',
                    'EstateToleranceNoble','EstateToleranceSoldier','EstateToleranceBurgher','EstateToleranceCommoner') {
        if (-not [regex]::IsMatch($Profile, [regex]::Escape($k))) { return "profile-missing-config-key-$k" }
    }
    # 分类器本体不得内嵌税率字面量（它只读 Profile）
    if ([regex]::IsMatch($Classifier, '=\s*0\.(05|08|15|20|2|1|7)\s*;')) { return 'hardcoded-rate-literal-in-classifier' }

    # ── 3) 年度批处理 + 开关门控 ──
    if (-not [regex]::IsMatch($Classifier, 'internal static bool ClassifyAll\(\)')) { return 'missing-ClassifyAll-entry' }
    if (-not [regex]::IsMatch($Classifier, 'EconReworkEnabled \|\| !cfg\.EstatesEnabled')) { return 'missing-estates-switch-guard' }
    if (-not [regex]::IsMatch($Classifier, 'catch \(Exception\)'))                { return 'missing-try-catch-discipline' }

    # ── 4) 财富读 Actor.money，不读 loot ──
    if (-not [regex]::IsMatch($Classifier, 'return a\.money;'))                   { return 'wealth-not-read-from-Actor.money' }
    if ([regex]::IsMatch($Classifier, 'a\.loot|\.loot\b'))                      { return 'wealth-must-not-read-loot' }
    if (-not [regex]::IsMatch($Classifier, 'a\.getProfession\(\)'))              { return 'profession-not-read-via-getProfession' }

    # ── 5) 市民线 = 本城 Unit 财富百分位（只排本城）──
    if (-not [regex]::IsMatch($Classifier, 'cfg\.EstateBurgherPercentile'))       { return 'burgher-line-not-from-config' }
    if (-not [regex]::IsMatch($Classifier, 'PercentileOf\(_wealth'))              { return 'missing-percentile-of-local-wealth' }
    if (-not [regex]::IsMatch($Classifier, '_wealth\.Clear\(\)'))                { return 'wealth-buffer-not-cleared-per-city' }

    # ── 6) 只写每城聚合数，不逐人打 tag ──
    if (-not [regex]::IsMatch($Classifier, 'data\.EstatePop\s*='))                { return 'estate-pop-not-written' }
    if ([regex]::IsMatch($Classifier, 'a\.(AddTag|addTrait|AddTrait|traitList)')) { return 'must-not-tag-actors-individually' }

    # ── 7) 实机可观测性（R2 验收项「每城阶层分布」的唯一证据来源）──
    #     2026-10-12 补：R2 首次交付时分类器**没有任何分布日志**，导致验收项无法在实机观测，
    #     只能靠"代码看起来对"——那正是本仓库禁止的验收方式。
    if (-not [regex]::IsMatch($Classifier, 'LogDistribution\(cities\);')) {
        return 'distribution-log-not-called-from-ClassifyAll'
    }
    if (-not [regex]::IsMatch($Classifier, 'if \(!UnrestConfig\.Instance\.LogToWorldLog\) return;')) {
        return 'distribution-log-without-verbose-gate'
    }
    foreach ($label in @('贵族=', '士兵=', '市民=', '平民=')) {
        if (-not $Classifier.Contains($label)) { return "distribution-log-missing-label-$label" }
    }

    return ''
}

$violation = Get-EstateViolation $src $prof
if ($violation -ne '') {
    Write-Host "ESTATE_CLASSIFIER_RED: $violation"
    exit 1
}

function Test-Mutation {
    param([string]$Name, [string]$Classifier, [string]$Profile)
    $v = Get-EstateViolation $Classifier $Profile
    if ($v -eq '') {
        Write-Host "ESTATE_CLASSIFIER_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

# 变异 1：漏掉 Warrior 分支（士兵全部掉进 default → 平民）；锚点允许 soldier++; 同行带池化写入（A-1 单遍化后）
Test-Mutation 'warrior-branch-dropped' ($src -replace 'case UnitProfession\.Warrior:\s*\r?\n\s*soldier\+\+;[^\r\n]*\r?\n\s*continue;', '') $prof

# 变异 2：税率写死成字面量
Test-Mutation 'rate-hardcoded' $src ($prof -replace 'cfg\.EstateRateNoble', '0.05f')

# 变异 3：财富读成 loot（战利品）—— 分类会全盘错乱
Test-Mutation 'wealth-reads-loot' ($src -replace 'return a\.money;', 'return a.loot;') $prof

# 变异 4：市民线写成全图排序（违背性能纪律）
Test-Mutation 'burgher-line-ignores-config' ($src -replace 'cfg\.EstateBurgherPercentile', '0.7f') $prof

# 变异 5：把阶层 tag 打到小人身上
Test-Mutation 'per-actor-tagging' ($src -replace 'data\.EstatePop\s*=', 'a.AddTag("estate"); data.EstatePop =') $prof

# 变异 6：去掉 estates_enabled 开关门控
Test-Mutation 'switch-guard-removed' ($src -replace '!cfg\.EconReworkEnabled \|\| !cfg\.EstatesEnabled', 'false') $prof

# 变异 7：拿掉阶层分布日志（R2 验收项重新变成"不可观测"）
Test-Mutation 'distribution-log-removed' ($src -replace 'LogDistribution\(cities\);', '') $prof

Write-Host 'ESTATE_CLASSIFIER_GREEN: full profession mapping + config-driven profile + local percentile + aggregate-only + observable distribution log (7 mutations RED)'
exit 0
