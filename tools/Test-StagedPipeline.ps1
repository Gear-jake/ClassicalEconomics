param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

$ErrorActionPreference = 'Stop'

$pipelinePath = Join-Path $Root 'Core\AnnualPipeline.cs'
$mainPath = Join-Path $Root 'EconomyModMain.cs'
$configPath = Join-Path $Root 'Models\UnrestConfig.cs'
$cbPath = Join-Path $Root 'Services\ConfigCallbacks.cs'
$jsonPath = Join-Path $Root 'default_config.json'
$localeDir = Join-Path $Root 'Locales'

function Fail([string]$message) {
    Write-Host "STAGED_PIPELINE_RED: $message"
    exit 1
}

foreach ($p in @($pipelinePath, $mainPath, $configPath, $cbPath, $jsonPath)) {
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) {
        Fail "source file not found: $p"
    }
}

$pipeline = [System.IO.File]::ReadAllText($pipelinePath)
$main = [System.IO.File]::ReadAllText($mainPath)
$config = [System.IO.File]::ReadAllText($configPath)
$cb = [System.IO.File]::ReadAllText($cbPath)
$json = [System.IO.File]::ReadAllText($jsonPath)

$singleline = [System.Text.RegularExpressions.RegexOptions]::Singleline

function Test-Anchor([string]$haystack, [string]$pattern, [string]$label) {
    if (-not [System.Text.RegularExpressions.Regex]::IsMatch($haystack, $pattern, $singleline)) {
        Fail $label
    }
}

# ---- green anchors: pipeline state machine ----

# 1) AnnualStage enum declares the exact original closeout order (EraEvaluate before EraTick,
#    Snapshot strictly last before Done; mirrors the pre-split FinishCycle).
#    【2026-10-12 锚点更新 · 契约未削弱】Events 与 Snapshot 之间新增 EconRework 阶段
#    （R0/R1/R2 年度路径搬离失效的 Harmony postfix，改挂本管线）。
#    契约本质仍是三件事：EraEvaluate 在 EraTick 之前 · Snapshot 紧邻 Done 倒数第一 ·
#    EconRework 排在 Snapshot 之前（否则 MoneyFlow 年界滚动会先于金库结算，内帑基数归零）。
function Test-StageOrder([string]$source) {
    $expectedStages = 'WealthTax,CycleModulator,Unrest,Policy,KingdomMonitor,SocialCrisis,Population,Spending,EraEvaluate,EraTick,Disaster,Banking,Bank,Nation,Events,EconRework,Snapshot,Done'
    $match = [regex]::Match($source, '(?m)^\s*public enum AnnualStage\s*\{([^}]+)\}')
    if (-not $match.Success) { return $false }
    $actual = ($match.Groups[1].Value -replace '\s+', '').TrimEnd(',')
    return ($actual -ceq $expectedStages)
}
if (-not (Test-StageOrder $pipeline)) { Fail 'AnnualStage enum must retain the exact closeout order' }

# 1b) EconRework 阶段必须真正接进 RunStage，且总开关门控 + try/catch ——
#     否则枚举里排了序但 Tick 推进到它时什么都不做（这正是 R0 死占位的原样）。
Test-Anchor $pipeline 'case AnnualStage\.EconRework:' 'EconRework must be wired into RunStage (not a dead enum member)'
Test-Anchor $pipeline 'if \(UnrestConfig\.Instance\.EconReworkEnabled\)\s*\r?\n?\s*Treasury\.AnnualEconomy\.RunYear\(' 'EconRework stage must gate RunYear on the master switch (mirror discipline)'

# 2) frame budget: derived from UnrestConfig.FrameBudgetMs and enforced per frame on **all** stages
#    【W4.6 · 2026-10-18】原 Snapshot 豁免已取消；改为 ranAny 活性保底（首阶段必跑）。
Test-Anchor $pipeline 'int budgetMs = cfg\.FrameBudgetMs' 'Tick must derive the frame budget from UnrestConfig.FrameBudgetMs'
Test-Anchor $pipeline 'ranAny && ElapsedMs\(frameStart\) >= budgetMs' 'Tick must enforce the frame budget on **every** stage (no Snapshot exemption)'
Test-Anchor $pipeline 'bool ranAny = false;' 'Tick must keep a liveness guard (at least one stage per frame)'
Test-Anchor $pipeline 'ranAny = true;' 'Tick must mark the liveness guard after each stage'

# 3) closeout window: CycleWindowMs gates the window; hard cap 5000ms triggers the reduction fallback.
Test-Anchor $pipeline 'totalMs > cfg\.CycleWindowMs' 'Tick must enforce the closeout window via CycleWindowMs'
Test-Anchor $pipeline 'totalMs > HardWindowMs && !_reduced' 'Exceeding the hard window must trigger the reduction fallback'
Test-Anchor $pipeline 'private const long HardWindowMs = 5000L' 'HardWindowMs must be 5000ms'

# 4) fallback reduction order: spending first（W3-A：原第二步 banking 随银行系统删除）; tax path never reduced.
Test-Anchor $pipeline 'case AnnualStage\.Spending:.*if \(!_reduced\) SpendingEngine\.RunOncePerYear\(\)' 'Fallback reduction must skip SpendingEngine first'
# 【W3-A 2026-11-12】Banking/Bank 两个阶段已随银行系统删除（RunStage 不再处理，落入 default 无操作）；
#   阶段枚举值仍保留在 AnnualStage 里（上面第 1 条顺序断言照旧逐字冻结）。

# 5) snapshot/UI only after all stages: Snapshot is the final stage and calls the completion hook.
Test-Anchor $pipeline 'case AnnualStage\.Snapshot:.*EconomyMod\.EconomyModMain\.WriteCycleSnapshot' 'Snapshot stage must call EconomyModMain.WriteCycleSnapshot'
Test-Anchor $main 'public static void WriteCycleSnapshot\(int year\)' 'EconomyModMain must expose WriteCycleSnapshot(int year)'
Test-Anchor $main 'WriteCycleSnapshot\(int year\).*HistoryService\.AppendSnapshot\(snapshot\).*EconomyUI\.RefreshOverview\(\)' 'Snapshot/UI tail must live inside WriteCycleSnapshot'
Test-Anchor $main 'HistoryService\.AppendSnapshot\(snapshot\)' 'WriteCycleSnapshot must append the annual snapshot to history'

# ---- green anchors: pipeline wiring in EconomyModMain ----

Test-Anchor $pipeline 'public static bool IsSettling' 'AnnualPipeline must expose IsSettling'
Test-Anchor $main 'if \(AnnualPipeline\.IsSettling\)\s*\{?\s*long annualStamp = Core\.PerfSections\.Begin\(\);\s*try\s*\{\s*if \(Core\.PerfSwitches\.On\("pipeline"\)\)\s*AnnualPipeline\.Tick\(\)' 'Update must tick the pipeline while IsSettling'
Test-Anchor $main '!TradeSimulationWorker\.IsBusy\(\) && !AnnualPipeline\.IsSettling' 'ManualCollect must guard against in-flight settlement'
Test-Anchor $main 'TradeSimulationWorker\.IsBusy\(\) \|\| AnnualPipeline\.IsSettling' 'RealTimeRefresh must guard against in-flight settlement'
Test-Anchor $main '!AnnualPipeline\.IsSettling\s+&& World\.world != null' 'Update realtime path must skip during in-flight settlement'
Test-Anchor $main 'if \(AnnualPipeline\.IsSettling\) return false;' 'RunOneCycle must reject submissions while settlement is in flight'
Test-Anchor $main '_pendingYear = -1;\s*AnnualPipeline\.Abort\(\)' 'World-null branch must abort the pipeline'
# 【W4.4】回退分支现在同时清 _rtCyclePending，故锚点后移到它之后；契约不变：回退必须中止管线。
Test-Anchor $main '_rtCyclePending = false;\s*AnnualPipeline\.Abort\(\)' 'Year-rollback branch must abort the pipeline'

# ---- green anchors: config chain ----

Test-Anchor $config 'public int FrameBudgetMs = 4;' 'UnrestConfig must default FrameBudgetMs to 4'
Test-Anchor $config 'public int CycleWindowMs = 2000;' 'UnrestConfig must default CycleWindowMs to 2000'
Test-Anchor $cb 'public static void OnFrameBudgetChanged\(string pValue\)' 'ConfigCallbacks must expose OnFrameBudgetChanged(string)'
Test-Anchor $cb 'public static void OnCycleWindowChanged\(string pValue\)' 'ConfigCallbacks must expose OnCycleWindowChanged(string)'
Test-Anchor $cb 'u\.FrameBudgetMs = ParseInt\(v\.TextVal, u\.FrameBudgetMs, 1, 100\)' 'SyncFromModConfig must bound FrameBudgetMs to 1..100'
Test-Anchor $cb 'u\.CycleWindowMs = ParseInt\(v\.TextVal, u\.CycleWindowMs, 100, 10000\)' 'SyncFromModConfig must bound CycleWindowMs to 100..10000'
# 【2026-10-16 设置精简】frame_budget_ms / cycle_window_ms 已改为内部调参（设置界面不再暴露），
# 因此不再断言它们在 AllConfigIds / default_config.json 里；上面 4 条（内部默认值 + 解析 + 回调）仍然生效。

# ---- green anchors: locales (4 keys in all 4 files) ----

foreach ($localeFile in @('ch.json', 'en.json', 'zh_tw.json', 'ru.json')) {
    $lp = Join-Path $localeDir $localeFile
    if (-not (Test-Path -LiteralPath $lp -PathType Leaf)) {
        Fail "locale file not found: $lp"
    }
    $loc = [System.IO.File]::ReadAllText($lp)
    foreach ($key in @('frame_budget_ms', 'frame_budget_ms Description', 'cycle_window_ms', 'cycle_window_ms Description')) {
        Test-Anchor $loc ('"' + [System.Text.RegularExpressions.Regex]::Escape($key) + '"') "$localeFile must define $key"
    }
}

# ---- green anchors: fallback-order comments preserved in EconomyModMain (audit 10e) ----

Test-Anchor $main 'consumption\(spending\) -> other' 'Fallback-order comment (consumption -> other; W3-A 银行已删) must stay in EconomyModMain'
Test-Anchor $main 'over-budget fallback reduction order: spending caps -> other stages' 'English fallback-order comment must stay in EconomyModMain'
Test-Anchor $main 'the wealth-tax/redistribution path is never reduced \(tax conservation\)' 'Tax-conservation comment must stay in EconomyModMain'

Write-Host 'STAGED_PIPELINE_GREEN: all anchors match'

# ---- mutation suite: every mutation must turn RED ----

function Test-PipelineContent([string]$content) {
    if (-not (Test-StageOrder $content)) { return $false }
    if (-not [System.Text.RegularExpressions.Regex]::IsMatch($content, 'int budgetMs = cfg\.FrameBudgetMs', $singleline)) { return $false }
    if (-not [System.Text.RegularExpressions.Regex]::IsMatch($content, 'ranAny && ElapsedMs\(frameStart\) >= budgetMs', $singleline)) { return $false }
    if (-not [System.Text.RegularExpressions.Regex]::IsMatch($content, 'bool ranAny = false;', $singleline)) { return $false }   # 【W4.6】活性保底
    if (-not [System.Text.RegularExpressions.Regex]::IsMatch($content, 'ranAny = true;', $singleline)) { return $false }
    if (-not [System.Text.RegularExpressions.Regex]::IsMatch($content, 'totalMs > cfg\.CycleWindowMs', $singleline)) { return $false }
    if (-not [System.Text.RegularExpressions.Regex]::IsMatch($content, 'totalMs > HardWindowMs && !_reduced', $singleline)) { return $false }
    if (-not [System.Text.RegularExpressions.Regex]::IsMatch($content, 'case AnnualStage\.Spending:.*if \(!_reduced\) SpendingEngine\.RunOncePerYear\(\)', $singleline)) { return $false }
    if (-not [System.Text.RegularExpressions.Regex]::IsMatch($content, 'case AnnualStage\.Snapshot:.*EconomyMod\.EconomyModMain\.WriteCycleSnapshot', $singleline)) { return $false }
    return $true
}

function Test-Mutation([string]$name, [string]$mutated) {
    if (Test-PipelineContent $mutated) {
        Fail "mutation '$name' did not turn RED (gate not sensitive)"
    }
    Write-Host "MUTATION_RED_OK: $name"
}

if (-not (Test-PipelineContent $pipeline)) {
    Fail 'green pipeline content fails pipeline-side anchors'
}

# M1: stage order broken (Banking and Disaster swapped in the enum)
$orderMutation = [regex]::Replace($pipeline, '(?m)^([ \t]*)Disaster,\r?\n[ \t]*Banking,', '$1Banking, Disaster,')
if ($orderMutation -ceq $pipeline) { Fail 'stage-order fixture did not change' }
if (-not ($orderMutation -match 'Banking, Disaster,')) { Fail 'stage-order fixture did not swap' }
Test-Mutation 'stage-order' $orderMutation

# M2: frame budget removed (per-frame slice condition dropped)
Test-Mutation 'frame-budget' ($pipeline -replace 'ranAny && ElapsedMs\(frameStart\) >= budgetMs', 'ElapsedMs(frameStart) >= budgetMs')
Test-Mutation 'snapshot-exempt-again' ($pipeline -replace 'if \(ranAny && ElapsedMs\(frameStart\) >= budgetMs\)', 'if (_cursor != AnnualStage.Snapshot && ElapsedMs(frameStart) >= budgetMs)')
Test-Mutation 'liveness-guard-removed' ($pipeline -replace 'bool ranAny = false;', 'bool ranAny = true;')

# M3: closeout window deadline removed
Test-Mutation 'window-deadline' ($pipeline -replace 'totalMs > cfg\.CycleWindowMs', 'totalMs > 999999999')

# M4: snapshot moved before completion (Snapshot case renamed to Banking)
Test-Mutation 'snapshot-not-last' ($pipeline -replace 'case AnnualStage\.Snapshot:', 'case AnnualStage.Banking:')

# M5: fallback reduction removed (spending never skipped)
$m5 = $pipeline -replace 'if \(!_reduced\) SpendingEngine\.RunOncePerYear\(\);', 'SpendingEngine.RunOncePerYear();'
Test-Mutation 'fallback-reduction' $m5

Write-Host 'STAGED_PIPELINE_OK: green anchors + 7 mutations RED'
exit 0