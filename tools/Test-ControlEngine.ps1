param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

$ErrorActionPreference = 'Stop'

# ─────────────────────────────────────────────────────────────────────────────
# R2 控制力门禁（结构）：
#
#   1. 首都和平时恒 1.0、战时只受半额惩罚；全部结果钳制在 [0.05, 1.0]（删任一 clamp → RED）；
#   2. 公式 = **到首都的格距衰减**（不是 BFS 跳数 —— 实机验证 BFS 在同岛 80 格阈值下
#      整张图一个颜色，经济新生已因此废弃 BFS；本工程直接采用距离衰减）；
#   3. 数值全部来自 UnrestConfig（decay / base），源码不得写死；
#   4. 每年每国只算一次 —— 缓存键**含年号**（去年号 → RED）；
#   5. 遍历用队列迭代、逐城 try/catch，不递归；
#   6. F5 进贡公式含控制力因子，且**未算出控制力时不打折**（镜像承诺）；
#   7. 低控制力下移动乱阈值是**乘性**下移，且开关关闭时返回原阈值。
#
# 含变异测试：删 clamp / 缓存键去年号 / 写死 decay / 改回 BFS / 进贡不带控制力 → 必须 RED。
# ─────────────────────────────────────────────────────────────────────────────

$utf8 = New-Object System.Text.UTF8Encoding($false)

$controlPath = Join-Path $Root 'Core\Control\ControlEngine.cs'
$treasuryPath = Join-Path $Root 'Core\Treasury\TreasuryEngine.cs'
$annualPath   = Join-Path $Root 'Core\Treasury\AnnualEconomy.cs'
$unrestPath   = Join-Path $Root 'Core\UnrestEngine.cs'
$pipelinePath = Join-Path $Root 'Core\AnnualPipeline.cs'
foreach ($p in @($controlPath, $treasuryPath, $annualPath, $unrestPath, $pipelinePath)) {
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) {
        Write-Host "CONTROL_ENGINE_RED: missing $p"
        exit 1
    }
}
$ctrl = [System.IO.File]::ReadAllText($controlPath, $utf8)
$trea = [System.IO.File]::ReadAllText($treasuryPath, $utf8)
$ann  = [System.IO.File]::ReadAllText($annualPath,   $utf8)
$unre = [System.IO.File]::ReadAllText($unrestPath,   $utf8)
$pipe = [System.IO.File]::ReadAllText($pipelinePath, $utf8)

function Get-ControlViolation {
    param([string]$Ctrl, [string]$Trea, [string]$Ann, [string]$Unre, [string]$Pipe)

    if ([string]::IsNullOrWhiteSpace($Ctrl)) { return 'control-source-missing' }

    # ── 1) 首都恒 1.0 + 双向钳制 ──
    if (-not [regex]::IsMatch($Ctrl, 'internal const float MaxControl = 1\.0f'))     { return 'missing-max-control-const' }
    if (-not [regex]::IsMatch($Ctrl, 'internal const float MinControl = 0\.05f'))    { return 'missing-min-control-const' }
    if ($Ctrl -notmatch 'float warMul = WarControlMultiplier\(kingdom, cfg\);') { return 'war-multiplier-not-wired' }
    if ($Ctrl -notmatch 'if\s*\(c == kingdom\.capital\)\s*\{\s*float capitalMul = 1f - \(1f - warMul\) \* 0\.5f;\s*SetControl\(c, MaxControl \* capitalMul\);\s*continue;') { return 'capital-must-use-half-war-penalty' }
    if ($Ctrl -notmatch 'if \(wars <= 0\) return 1f;') { return 'peace-must-keep-capital-at-max' }
    if ($Ctrl -notmatch 'v \*= warMul;\s*if \(v > MaxControl\) v = MaxControl;\s*if \(v < MinControl\) v = MinControl;\s*SetControl\(c, v\);') { return 'noncapital-must-apply-war-penalty-then-clamp' }
    if (-not [regex]::IsMatch($Ctrl, 'if \(control > MaxControl\) control = MaxControl')) { return 'missing-upper-clamp' }
    if (-not [regex]::IsMatch($Ctrl, 'if \(control < MinControl\) control = MinControl')) { return 'missing-lower-clamp' }
    # 【2026-10-19】线性 proximity 中间量已随指数曲线删除；改为断言"base 也要被钳进 [0,1]"（同一条不变量，
    # 只换锚点不删断言：控制力的两个输入都必须落在合法区间，否则 exp 曲线会越界）。
    if (-not [regex]::IsMatch($Ctrl, 'if \(baseControl > MaxControl\) baseControl = MaxControl')) { return 'missing-base-upper-clamp' }
    if (-not [regex]::IsMatch($Ctrl, 'if \(baseControl < 0f\) baseControl = 0f'))                 { return 'missing-base-lower-clamp' }
    # λ 也不许是 0/NaN/∞（否则 exp(-dist/0) 直接炸成 0 或 NaN）
    if (-not [regex]::IsMatch($Ctrl, 'if \(float\.IsNaN\(lambda\) \|\| float\.IsInfinity\(lambda\)\) lambda = s;')) { return 'lambda-must-be-guarded-against-nan-inf' }

    # ── 2) 距离衰减公式（不是 BFS）──
    if (-not [regex]::IsMatch($Ctrl, 'Math\.Exp\(-dist / lambda\)'))                { return 'missing-exponential-decay-formula' }
    if (-not [regex]::IsMatch($Ctrl, 'Toolbox\.DistTile\('))                        { return 'not-measuring-tile-distance' }
    if ([regex]::IsMatch($Ctrl, 'Queue<string>'))                                    { return 'must-not-use-bfs-queue' }
    # 【2026-10-19 用户：「不要下限62%，而是放缓控制力衰减，让大地图相聚千格的城市不至于跌的太狠」】
    # 旧式线性截断 `proximity = 100 − dist×decay` 超过 100 格恒 0 ⇒ 62% 城市焊死在地板 base。
    # 契约：指数曲线 `control = base + (1−base)·exp(−dist/λ)`，**永不归零、永不硬截断**。
    if ([regex]::IsMatch($Ctrl, '100f - dist \* decay'))                            { return 'must-not-use-linear-truncation' }
    if (-not [regex]::IsMatch($Ctrl, 'baseControl \+ \(MaxControl - baseControl\) \* \(float\)Math\.Exp')) { return 'control-must-decay-exponentially-from-base-to-max' }
    # λ 必须锚定到本国跨度，使最远城市落在中段值（而非地板）
    if (-not [regex]::IsMatch($Ctrl, 'internal static float LambdaTiles\(float span'))  { return 'missing-span-anchored-lambda' }
    if (-not [regex]::IsMatch($Ctrl, 'internal const float TargetFarthest = 0\.50f;')) { return 'missing-target-farthest-const' }
    if (-not [regex]::IsMatch($Ctrl, 'float s = span > MinSpanTiles \? span : MinSpanTiles;')) { return 'span-must-be-floored' }
    if (-not [regex]::IsMatch($Ctrl, 'float lambda = LambdaTiles\(maxDist, cfg\);')) { return 'per-kingdom-lambda-not-computed' }
    if (-not [regex]::IsMatch($Ctrl, 'ControlFromDistance\(dist, lambda, cfg\)'))    { return 'control-must-take-the-per-kingdom-lambda' }
    # 不得依赖相邻性（相邻性是"不相邻就失真"的病根）
    if ([regex]::IsMatch($Ctrl, '\.neighbours|\.neighbors|getNeighbours|getNeighbors|isNeighbour')) { return 'control-must-not-depend-on-adjacency' }
    if ([regex]::IsMatch($Ctrl, '\.zones\b'))                                       { return 'control-must-not-walk-zones' }
    if ([regex]::IsMatch($Ctrl, 'Mathf\.Round\(dist'))                               { return 'distance-must-not-be-quantised' }

    # ── 2b) 【2026-10-19 半径自适应 · 用户「控制力计算改成离首都距离吧」】──
    # 口径本来就是距离（`Toolbox.DistTile` 欧氏格距），真缺陷是**衰减半径写死 100 格**：
    # 实机 46 城那局 622 条进贡样本里 388 条(62%) 撞到地板 ControlBase=0.20 ⇒ 配色"首都一圈、其余同色"。
    # 修法契约：半径 = max(配置半径, 本国最大城市距离)；decay = 100 / radius。
    # ① 不得依赖相邻性：不许出现 zone 邻接/邻居读取（相邻性是"不相邻就失真"的病根）
    if ([regex]::IsMatch($Ctrl, '\.neighbours|\.neighbors|getNeighbours|getNeighbors|isNeighbour')) { return 'control-must-not-depend-on-adjacency' }
    if ([regex]::IsMatch($Ctrl, '\.zones\b'))                                       { return 'control-must-not-walk-zones' }
    # ⑤ 严格单调：公式形状必须是 100 − dist×decay（decay>0 ⇒ dist 越小 control 越大），且不许在距离上做取整/分档
    if ([regex]::IsMatch($Ctrl, 'Mathf\.Round\(dist'))                               { return 'distance-must-not-be-quantised' }

    # ── 3) 数值来自配置 ──
    if (-not [regex]::IsMatch($Ctrl, 'cfg\.ControlDecayPerTile'))                     { return 'decay-not-from-config' }
    if (-not [regex]::IsMatch($Ctrl, 'cfg\.ControlBase'))                            { return 'base-not-from-config' }
    if (-not [regex]::IsMatch($Ctrl, '!cfg\.EconReworkEnabled \|\| !cfg\.ControlEnabled')) { return 'missing-control-switch-guard' }

    # ── 4) 每年每国只算一次：缓存键含年号 ──
    if (-not [regex]::IsMatch($Ctrl, 'private static int _lastYear'))                 { return 'missing-year-cache' }
    if (-not [regex]::IsMatch($Ctrl, 'if \(year == _lastYear\) return true'))        { return 'missing-year-cache-hit' }
    if (-not [regex]::IsMatch($Ctrl, '_lastYear = year'))                             { return 'missing-year-cache-write' }

    # ── 5) 全程 try/catch（不炸游戏）──
    if (-not [regex]::IsMatch($Ctrl, 'catch \(Exception\)'))                         { return 'missing-try-catch-discipline' }

    # ── 6) F5 进贡 × 控制力 + 未算出时不打折（镜像）──
    if (-not [regex]::IsMatch($Trea, 'controlComputed \? ControlOf\(city\) : 1f'))    { return 'tribute-missing-control-factor-or-fallback' }
    if (-not [regex]::IsMatch($Trea, 'internal static void Settle\(bool controlComputed\)')) { return 'Settle-does-not-take-control-flag' }
    # 年度主体必须**先算控制力再结算**，否则读到 R0 占位值 1.0
    # （锚定**带参数的实调用**，避开文件头注释里的 <see cref="TreasuryEngine.Settle"/>）
    if (-not [regex]::IsMatch($Ann, 'ControlEngine\.ComputeAll\(\)'))               { return 'annual-entry-does-not-compute-control' }
    $mCompute = [regex]::Match($Ann, 'TreasuryEngine\.Settle\(controlComputed\)')
    $mControl = [regex]::Match($Ann, 'ControlEngine\.ComputeAll\(\)')
    if (-not $mCompute.Success) { return 'annual-entry-does-not-pass-control-flag-to-Settle' }
    if ($mControl.Index -gt $mCompute.Index) { return 'control-must-be-computed-before-Settle' }

    # ── 6b) 【2026-10-12 架构契约】年度路径必须挂在 AnnualPipeline 的 EconRework 阶段。
    #        当时的理由是"年界 postfix 装了不执行"——**该理由事后被推翻**：那次实机是在镜像态
    #        （总开关关闭）下跑的，观察到的正是设计中的"关闭＝静默"；年界 postfix 有 31 个年度
    #        快照的实测记录。现在两条触发链都保留（任一条活着就结算），由 AnnualEconomy 的
    #        **幂等年戳**保证一年只结算一次；本断言的价值在于"管线接线必须存在且门控"。
    if (-not [regex]::IsMatch($pipe, 'case AnnualStage\.EconRework:'))               { return 'econ-rework-stage-not-wired-into-pipeline' }
    if (-not [regex]::IsMatch($pipe, 'Treasury\.AnnualEconomy\.RunYear\('))       { return 'pipeline-does-not-call-RunYear' }
    if (-not [regex]::IsMatch($pipe, 'if \(UnrestConfig\.Instance\.EconReworkEnabled\)')) { return 'pipeline-econ-rework-stage-missing-master-switch' }
    # 阶段顺序：EconRework 必须在 Snapshot 之前（否则 MoneyFlow 年界滚动先于结算，内帑基数归零）
    $mEcon = [regex]::Match($pipe, 'EconRework,')
    $mSnap = [regex]::Match($pipe, 'Snapshot,')
    if (-not $mEcon.Success -or -not $mSnap.Success) { return 'cannot-locate-stage-order' }
    if ($mEcon.Index -gt $mSnap.Index) { return 'econ-rework-stage-must-precede-Snapshot' }

    # ── 7) 低控制力下移动乱阈值：乘性 + 开关守卫 ──
    if (-not [regex]::IsMatch($Unre, 'EffectiveGiniThreshold'))                        { return 'unrest-not-reading-effective-threshold' }
    if (-not [regex]::IsMatch($Unre, 'cfg\.ControlUnrestFactor'))                     { return 'unrest-factor-not-from-config' }
    if (-not [regex]::IsMatch($Unre, 'cfg\.ControlUnrestThreshold'))                  { return 'unrest-threshold-not-from-config' }
    if (-not [regex]::IsMatch($Unre, 'baseThreshold \* \(1f - factor\)'))            { return 'unrest-threshold-shift-not-multiplicative' }
    if (-not [regex]::IsMatch($Unre, 'if \(!cfg\.EconReworkEnabled \|\| !cfg\.ControlEnabled\) return baseThreshold')) { return 'missing-unrest-switch-guard' }

    return ''
}

$violation = Get-ControlViolation $ctrl $trea $ann $unre $pipe
if ($violation -ne '') {
    Write-Host "CONTROL_ENGINE_RED: $violation"
    exit 1
}

function Test-Mutation {
    param([string]$Name, [string]$Ctrl, [string]$Trea, [string]$Ann, [string]$Unre, [string]$Pipe)
    $v = Get-ControlViolation $Ctrl $Trea $Ann $Unre $Pipe
    if ($v -eq '') {
        Write-Host "CONTROL_ENGINE_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

Test-Mutation 'capital-ignores-war' ($ctrl -replace 'SetControl\(c, MaxControl \* capitalMul\)', 'SetControl(c, MaxControl)') $trea $ann $unre $pipe
Test-Mutation 'capital-full-war-penalty' ($ctrl -replace '\(1f - warMul\) \* 0\.5f', '(1f - warMul)') $trea $ann $unre $pipe
Test-Mutation 'peacetime-penalty' ($ctrl -replace 'if \(wars <= 0\) return 1f;', 'if (wars <= 0) return 0.9f;') $trea $ann $unre $pipe
Test-Mutation 'noncapital-ignores-war' ($ctrl -replace 'v \*= warMul;', '') $trea $ann $unre $pipe

# 变异 1：删下钳制（边疆城市控制力可跌破 0）
Test-Mutation 'lower-clamp-removed' ($ctrl -replace 'if \(control < MinControl\) control = MinControl;', '') $trea $ann $unre $pipe

# 变异 2：缓存键去年号（每年重复计算 / 跨世界沿用）
Test-Mutation 'year-cache-key-dropped' ($ctrl -replace 'if \(year == _lastYear\) return true', 'if (false) return true') $trea $ann $unre $pipe

# 变异 3：decay 写死
Test-Mutation 'decay-hardcoded' ($ctrl -replace 'cfg\.ControlDecayPerTile', '1.0f') $trea $ann $unre $pipe

# 变异 4：改回 BFS（实机已验证失效：同岛 80 格阈值下整张图同色）
Test-Mutation 'bfs-reintroduced' ($ctrl -replace 'float dist = 0f;', 'var q = new Queue<string>(); q.Enqueue(""); float dist = 0f;') $trea $ann $unre $pipe

# 变异 4b：【2026-10-19】曲线改回"线性 + 截断" —— 正是用户不要的"62% 撞地板"
Test-Mutation 'linear-truncation-restored' ($ctrl -replace 'float control = baseControl \+ \(MaxControl - baseControl\) \* \(float\)Math\.Exp\(-dist / lambda\);', 'float prox = 100f - dist * (100f / lambda); if (prox < 0f) prox = 0f; float control = prox * ProximitySlope + baseControl;') $trea $ann $unre $pipe

# 变异 4c：λ 不锚定本国跨度（写死）⇒ 大地图远端重新焊到地板
Test-Mutation 'lambda-not-span-anchored' ($ctrl -replace 'float lambda = LambdaTiles\(maxDist, cfg\);', 'float lambda = 100f;') $trea $ann $unre $pipe

# 变异 4d：依赖相邻性（读 zone 邻居）—— 用户报的那个病根，必须变红
Test-Mutation 'adjacency-dependency-added' ($ctrl -replace 'float dist = 0f;', 'var nb = t.zone != null ? t.zone.neighbours : null; float dist = 0f;') $trea $ann $unre $pipe

# 变异 5：进贡不带控制力因子（R1 行为 —— 进贡永不打折）
Test-Mutation 'tribute-ignores-control' $ctrl ($trea -replace 'controlComputed \? ControlOf\(city\) : 1f', '1f') $ann $unre $pipe

# 变异 6：结算先于控制力计算（读到 R0 占位值 1.0，控制力形同虚设）
Test-Mutation 'settle-before-control' $ctrl $trea ($ann -replace '(?s)(ControlEngine\.ComputeAll\(\).*?)(\s*TreasuryEngine\.Settle)', '$2$1') $unre $pipe

# 变异 7：动荡阈值改成加性下移（量纲与法典抑制乘数不一致）
Test-Mutation 'unrest-shift-not-multiplicative' $ctrl $trea $ann ($unre -replace 'baseThreshold \* \(1f - factor\)', 'baseThreshold - 0.1f') $pipe

# 变异 8：【回归防护】把管线接线拆掉（退回只靠 Harmony postfix）——
# 这正是实机静默失效的原因，R0/R1/R2 的年度日志会重新变成 0 行。
Test-Mutation 'pipeline-rewired-away' $ctrl $trea $ann $unre ($pipe -replace 'case AnnualStage\.EconRework:', 'case AnnualStage\.NeverRuns:')

Write-Host 'CONTROL_ENGINE_GREEN: 指数衰减（base→1 平滑收敛，永不饱和）+ λ 按本国跨度锚定（最远城≈0.50）+ 双钳制 + 年缓存 + 进贡因子 + 乘性动荡下移 + 管线接线（15 mutations RED）'
exit 0
