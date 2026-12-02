param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 【热路径性能契约】2026-10-17（用户要求"全面性能优化"）
#
# 实测基线（perf-capture.json，累计 290 年）：
#   Snapshot 2902ms · EconRework 1610ms · Spending 1348ms
#   管线内：Spending.Apply 1425 · Treasury 578 · Estates 336 · Market 297
#
# 本轮优化针对"每角色重复做的固定开销"（不是改机制）：
#   1. **每角色打点**：原来每个富人身上 5~6 次 BeginSub/EndSub（秒表读取 + 字符串查表），
#      现在整段循环只打一个 sub-stage，七类消费用本地计数循环后一次性结算；
#   2. **每角色查法典乘数**：工资乘数 / 消费乘数按王国缓存（同一年内不变），
#      每周期清一次 ⇒ 每角色一次 GetMods 降为每王国一次；
#   3. **每角色字符串 switch**：职业 id → 代码改成字典查表；
#   4. **冗余文明判定**：`AllCivPool` 在 DataCollector 已过滤，周期政策里不再重复判定；
#   5. **零分配前提**：`ActorRecord` / `KingdomFacts` 必须保持 struct；`KingdomSnapshot()`
#      必须是复用缓冲（不许在函数里 new List）。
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

$spend = Read-T 'Core\SpendingEngine.cs'
$labor = Read-T 'Core\LaborEngine.cs'
$cycle = Read-T 'Core\EconomyCycleModulator.cs'
$worker = Read-T 'Core\TradeSimulationWorker.cs'
$helpers = Read-T 'Core\GameHelpers.cs'
$collect = Read-T 'Core\DataCollector.cs'
foreach ($pair in @(@('Core\SpendingEngine.cs', $spend), @('Core\LaborEngine.cs', $labor),
                    @('Core\EconomyCycleModulator.cs', $cycle), @('Core\TradeSimulationWorker.cs', $worker),
                    @('Core\GameHelpers.cs', $helpers), @('Core\DataCollector.cs', $collect))) {
    if ([string]::IsNullOrWhiteSpace($pair[1])) { Write-Host "PERF_RED: missing $($pair[0])"; exit 1 }
}

function Strip-Comments([string]$s) {
    $s = [regex]::Replace($s, '(?s)/\*.*?\*/', '')
    return ($s -replace '(?m)//.*$', '')
}

function Get-Violation {
    param([string]$Spend, [string]$Labor, [string]$Cycle, [string]$Worker, [string]$Helpers, [string]$Collect)

    # ── 1) 消费循环：整段只打一个 sub-stage，循环内不许再 BeginSub/EndSub ──
    $iLoop = $Spend.IndexOf('while (_applyIndex < _applyActors.Count)')
    if ($iLoop -lt 0) { return 'spending-loop-not-found' }
    # 【W4.8】跨帧摊派契约：预算常量 + 每帧续做入口 + 每帧被调用
    if ($Spend -notmatch 'private const int ApplyFrameBudgetMs = 3;') { return 'spending-must-have-a-frame-budget' }
    if ($Spend -notmatch 'public static void TickFrame\(\)') { return 'spending-must-expose-a-frame-tick' }
    if ($Spend -notmatch 'watch\.ElapsedMilliseconds >= pBudgetMs') { return 'slice-must-honor-the-budget' }
    $mainText = [System.IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\EconomyModMain.cs'))
    if ($mainText -notmatch 'SpendingEngine\.TickFrame\(\);') { return 'frame-tick-must-be-hooked-every-frame' }
    $iEnd = $Spend.IndexOf('PerfCounters.EndSub("Spending.Apply", subApply);', $iLoop)
    if ($iEnd -lt 0) { return 'spending-loop-must-be-wrapped-by-one-sub-stage' }
    $loopBody = $Spend.Substring($iLoop, $iEnd - $iLoop)
    if ($loopBody -match 'PerfCounters\.BeginSub\(\)') { return 'no-per-actor-BeginSub-inside-the-spending-loop' }
    if ($loopBody -match 'PerfCounters\.EndSub\(') { return 'no-per-actor-EndSub-inside-the-spending-loop' }
    if ($Spend -notmatch 'int\[\] kindCounts = _applyKindCounts \?\? new int\[8\];') { return 'kind-counts-must-be-a-local-array' }
    if ($Spend -notmatch 'for \(int i = 0; i < kindCounts\.Length; i\+\+\)') { return 'kind-counts-must-be-settled-after-the-loop' }
    if ($Spend -notmatch 'int threshold = SpendingEngine\.WealthyThreshold;') { return 'wealth-threshold-must-be-hoisted' }

    # ── 2) 消费乘数按王国缓存 ──
    if ($Spend -notmatch 'private static readonly Dictionary<long, float> _consumeMultCache') { return 'consume-mult-cache-missing' }
    if ($Spend -notmatch 'float consumeMult = ConsumeMult\(actor\.kingdom\);') { return 'consume-mult-must-use-the-cache' }
    if ($Spend -notmatch '(?s)public static void ClearWorldReferences\(\)\s*\{[^}]*_consumeMultCache\.Clear\(\);') {
        return 'consume-mult-cache-must-be-cleared-each-year'
    }

    # ── 3) 工资乘数按王国缓存 + 每周期清 ──
    if ($Labor -notmatch 'private static readonly Dictionary<long, float> _wageMultCache') { return 'wage-mult-cache-missing' }
    if ($Labor -notmatch 'if \(_wageMultCache\.TryGetValue\(kid, out cached\)\) return cached;') { return 'wage-mult-must-use-the-cache' }
    if ($Labor -notmatch 'internal static bool BeginCycle\(bool applySideEffects\)') { return 'wage-mult-cache-must-have-a-cycle-reset' }
    if ($Collect -notmatch 'bool payWages = LaborEngine\.BeginCycle\(applySideEffects\);') { return 'collector-must-reset-the-wage-cache-each-cycle' }

    # ── 4) 职业码：字典查表 ──
    if ($Labor -notmatch 'private static readonly Dictionary<string, byte> _jobCodes') { return 'job-code-table-missing' }
    if ($Labor -match 'switch \(job\.id\)') { return 'job-code-must-not-be-a-per-actor-string-switch' }

    # ── 5) 周期政策里不许重复文明判定 ──
    if ($Cycle -match 'IsCivilizedActor\(actor\)') { return 'cycle-loops-must-not-re-check-civilized' }

    # ── 6) 零分配前提 ──
    if ($Worker -notmatch 'public struct ActorRecord') { return 'ActorRecord-must-stay-a-struct' }
    if ($Worker -notmatch 'public struct KingdomFacts') { return 'KingdomFacts-must-stay-a-struct' }
    if ($Helpers -notmatch '(?s)public static List<Kingdom> KingdomSnapshot\(\)\s*\{[^}]*var list = _kingdomSnapshot;') {
        return 'kingdom-snapshot-must-reuse-its-buffer'
    }
    return ''
}

$v = Get-Violation (Strip-Comments $spend) (Strip-Comments $labor) (Strip-Comments $cycle) (Strip-Comments $worker) (Strip-Comments $helpers) (Strip-Comments $collect)
if ($v -ne '') { Write-Host "PERF_RED: $v"; exit 1 }
Write-Host 'PERF_GREEN: 消费循环整段一个 sub-stage（无每角色打点）+ 工资/消费乘数按王国缓存并每周期清 + 职业码字典 + 周期政策无冗余文明判定 + 记录结构体零分配 + 王国快照复用缓冲'

$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$Spend, [string]$Labor, [string]$Cycle, [string]$Worker, [string]$Helpers, [string]$Collect)
    $vv = Get-Violation (Strip-Comments $Spend) (Strip-Comments $Labor) (Strip-Comments $Cycle) (Strip-Comments $Worker) (Strip-Comments $Helpers) (Strip-Comments $Collect)
    if ($vv -eq '') {
        Write-Host "PERF_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $vv"
}

Test-Mutation 'per-actor-stage-mark-back'   ($spend -replace 'SpendKind kind = PickSpendKindByContext\(actor\);', 'long subKind = PerfCounters.BeginSub(); SpendKind kind = PickSpendKindByContext(actor);') $labor $cycle $worker $helpers $collect
Test-Mutation 'kind-counts-dropped'         ($spend -replace 'int\[\] kindCounts = _applyKindCounts \?\? new int\[8\];', '') $labor $cycle $worker $helpers $collect
Test-Mutation 'consume-cache-dropped'       ($spend -replace 'float consumeMult = ConsumeMult\(actor\.kingdom\);', 'float consumeMult = actor.kingdom != null ? LawEngine.GetMods(actor.kingdom.data.id).Consumer : 1f;') $labor $cycle $worker $helpers $collect
Test-Mutation 'consume-cache-not-cleared'   ($spend -replace '_consumeMultCache\.Clear\(\);', '') $labor $cycle $worker $helpers $collect
Test-Mutation 'wage-cache-dropped'          $spend ($labor -replace 'if \(_wageMultCache\.TryGetValue\(kid, out cached\)\) return cached;', '') $cycle $worker $helpers $collect
Test-Mutation 'wage-cache-no-reset'         $spend ($labor -replace 'internal static bool BeginCycle\(bool applySideEffects\)\r?\n\s*\{', 'public static void BeginCycleX() {') $cycle $worker $helpers $collect
Test-Mutation 'collector-skips-reset'       $spend $labor $cycle $worker $helpers ($collect -replace 'bool payWages = LaborEngine\.BeginCycle\(applySideEffects\);', '')
Test-Mutation 'job-code-switch-back'        $spend ($labor -replace 'return _jobCodes\.TryGetValue\(job\.id, out code\) \? code : CodeOther;', 'switch (job.id) { default: return CodeOther; }') $cycle $worker $helpers $collect
Test-Mutation 'civilized-recheck-back'      $spend $labor ($cycle -replace 'var actors = DataCollector\.AllCivPool;', 'var actors = DataCollector.AllCivPool; foreach (var actor in actors) { if (!GameHelpers.IsCivilizedActor(actor)) continue; }') $worker $helpers $collect
Test-Mutation 'actorrecord-becomes-class'   $spend $labor $cycle ($worker -replace 'public struct ActorRecord', 'public class ActorRecord') $helpers $collect
Test-Mutation 'snapshot-allocates-again'    $spend $labor $cycle $worker ($helpers -replace 'var list = _kingdomSnapshot;', 'var list = new List<Kingdom>(8);') $collect

# ── 7) 实时刷新节流（EconomyModMain）：暂停即跳过 + 间隔下限 ──
$main = Read-T 'EconomyModMain.cs'
if ([string]::IsNullOrWhiteSpace($main)) { Write-Host 'PERF_RED: missing EconomyModMain.cs'; exit 1 }

function Get-RtViolation([string]$M) {
    $c = Strip-Comments $M
    if ($c -notmatch '&& World\.world != null && !Config\.paused\)') { return 'realtime-must-skip-when-paused' }
    if ($c -notmatch 'private const float MinRealTimeInterval = 1f;') { return 'realtime-interval-floor-missing' }
    if ($c -notmatch 'if \(rtInterval < MinRealTimeInterval\) rtInterval = MinRealTimeInterval;') { return 'realtime-interval-floor-not-applied' }
    if ($c -notmatch 'float rtInterval = cfg\.RealTimeInterval;') { return 'realtime-interval-must-be-read-once' }
    if ($c -notmatch 'private const float SecondsPerRefreshUnit = 0\.0025f;') { return 'realtime-adaptive-interval-constant-missing' }
    if ($c -notmatch 'float scaleFloor = unitsNow \* SecondsPerRefreshUnit;') { return 'realtime-interval-must-scale-with-units' }
    if ($c -notmatch 'if \(rtInterval < scaleFloor\) rtInterval = scaleFloor;') { return 'realtime-adaptive-interval-not-applied' }
    return ''
}

$rtv = Get-RtViolation $main
if ($rtv -ne '') { Write-Host "PERF_RED: $rtv"; exit 1 }
Write-Host 'PERF_GREEN(2): 实时刷新在暂停时直接跳过（世界停着数据不变，原来每秒仍做一次 O(N) 采集）+ 间隔下限 1 秒'

function Test-RtMutation {
    param([string]$Name, [string]$M)
    $vv = Get-RtViolation $M
    if ($vv -eq '') {
        Write-Host "PERF_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $vv"
}

Test-RtMutation 'realtime-runs-while-paused' ($main -replace '&& World\.world != null && !Config\.paused\)', '&& World.world != null)')
Test-RtMutation 'realtime-floor-removed'     ($main -replace 'private const float MinRealTimeInterval = 1f;', 'private const float MinRealTimeInterval = 0f;')
Test-RtMutation 'realtime-floor-unused'      ($main -replace 'if \(rtInterval < MinRealTimeInterval\) rtInterval = MinRealTimeInterval;', '')
Test-RtMutation 'realtime-fixed-interval-back' ($main -replace 'if \(rtInterval < scaleFloor\) rtInterval = scaleFloor;', '')
Test-RtMutation 'realtime-adaptive-const-zero' ($main -replace 'private const float SecondsPerRefreshUnit = 0\.0025f;', 'private const float SecondsPerRefreshUnit = 0f;')

Write-Host ("PERF_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
