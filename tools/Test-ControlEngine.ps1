param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

$ErrorActionPreference = 'Stop'

# ─────────────────────────────────────────────────────────────────────────────
# R2 控制力门禁（结构）：
#
#   1. 首都恒 1.0；全部结果钳制在 [0.05, 1.0]（删任一 clamp → RED）；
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
foreach ($p in @($controlPath, $treasuryPath, $annualPath, $unrestPath)) {
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) {
        Write-Host "CONTROL_ENGINE_RED: missing $p"
        exit 1
    }
}
$ctrl = [System.IO.File]::ReadAllText($controlPath, $utf8)
$trea = [System.IO.File]::ReadAllText($treasuryPath, $utf8)
$ann  = [System.IO.File]::ReadAllText($annualPath,   $utf8)
$unre = [System.IO.File]::ReadAllText($unrestPath,   $utf8)

function Get-ControlViolation {
    param([string]$Ctrl, [string]$Trea, [string]$Ann, [string]$Unre)

    if ([string]::IsNullOrWhiteSpace($Ctrl)) { return 'control-source-missing' }

    # ── 1) 首都恒 1.0 + 双向钳制 ──
    if (-not [regex]::IsMatch($Ctrl, 'internal const float MaxControl = 1\.0f'))     { return 'missing-max-control-const' }
    if (-not [regex]::IsMatch($Ctrl, 'internal const float MinControl = 0\.05f'))    { return 'missing-min-control-const' }
    if (-not [regex]::IsMatch($Ctrl, 'SetControl\(c, MaxControl\)'))               { return 'capital-not-forced-to-max-control' }
    if (-not [regex]::IsMatch($Ctrl, 'if \(control > MaxControl\) control = MaxControl')) { return 'missing-upper-clamp' }
    if (-not [regex]::IsMatch($Ctrl, 'if \(control < MinControl\) control = MinControl')) { return 'missing-lower-clamp' }
    # proximity 也要钳到 [0,100]
    if (-not [regex]::IsMatch($Ctrl, 'if \(proximity > 100f\) proximity = 100f'))  { return 'missing-proximity-upper-clamp' }
    if (-not [regex]::IsMatch($Ctrl, 'if \(proximity < 0f\) proximity = 0f'))      { return 'missing-proximity-lower-clamp' }

    # ── 2) 距离衰减公式（不是 BFS）──
    if (-not [regex]::IsMatch($Ctrl, 'float proximity = 100f - dist \* decay'))    { return 'missing-distance-decay-formula' }
    if (-not [regex]::IsMatch($Ctrl, 'Toolbox\.DistTile\('))                        { return 'not-measuring-tile-distance' }
    if ([regex]::IsMatch($Ctrl, 'Queue<string>'))                                    { return 'must-not-use-bfs-queue' }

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
    # 年度入口必须**先算控制力再结算**，否则读到 R0 占位值 1.0
    # （锚定**带参数的实调用**，避开文件头注释里的 <see cref="TreasuryEngine.Settle"/>）
    if (-not [regex]::IsMatch($Ann, 'ControlEngine\.ComputeAll\(\)'))               { return 'annual-entry-does-not-compute-control' }
    $mCompute = [regex]::Match($Ann, 'TreasuryEngine\.Settle\(controlComputed\)')
    $mControl = [regex]::Match($Ann, 'ControlEngine\.ComputeAll\(\)')
    if (-not $mCompute.Success) { return 'annual-entry-does-not-pass-control-flag-to-Settle' }
    if ($mControl.Index -gt $mCompute.Index) { return 'control-must-be-computed-before-Settle' }

    # ── 7) 低控制力下移动乱阈值：乘性 + 开关守卫 ──
    if (-not [regex]::IsMatch($Unre, 'EffectiveGiniThreshold'))                        { return 'unrest-not-reading-effective-threshold' }
    if (-not [regex]::IsMatch($Unre, 'cfg\.ControlUnrestFactor'))                     { return 'unrest-factor-not-from-config' }
    if (-not [regex]::IsMatch($Unre, 'cfg\.ControlUnrestThreshold'))                  { return 'unrest-threshold-not-from-config' }
    if (-not [regex]::IsMatch($Unre, 'baseThreshold \* \(1f - factor\)'))            { return 'unrest-threshold-shift-not-multiplicative' }
    if (-not [regex]::IsMatch($Unre, 'if \(!cfg\.EconReworkEnabled \|\| !cfg\.ControlEnabled\) return baseThreshold')) { return 'missing-unrest-switch-guard' }

    return ''
}

$violation = Get-ControlViolation $ctrl $trea $ann $unre
if ($violation -ne '') {
    Write-Host "CONTROL_ENGINE_RED: $violation"
    exit 1
}

function Test-Mutation {
    param([string]$Name, [string]$Ctrl, [string]$Trea, [string]$Ann, [string]$Unre)
    $v = Get-ControlViolation $Ctrl $Trea $Ann $Unre
    if ($v -eq '') {
        Write-Host "CONTROL_ENGINE_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

# 变异 1：删下钳制（边疆城市控制力可跌破 0）
Test-Mutation 'lower-clamp-removed' ($ctrl -replace 'if \(control < MinControl\) control = MinControl;', '') $trea $ann $unre

# 变异 2：缓存键去年号（每年重复计算 / 跨世界沿用）
Test-Mutation 'year-cache-key-dropped' ($ctrl -replace 'if \(year == _lastYear\) return true', 'if (false) return true') $trea $ann $unre

# 变异 3：decay 写死
Test-Mutation 'decay-hardcoded' ($ctrl -replace 'cfg\.ControlDecayPerTile', '1.0f') $trea $ann $unre

# 变异 4：改回 BFS（实机已验证失效：同岛 80 格阈值下整张图同色）
Test-Mutation 'bfs-reintroduced' ($ctrl -replace 'float proximity = 100f - dist \* decay', 'var q = new Queue<string>(); q.Enqueue(""); float proximity = 100f - q.Count * decay') $trea $ann $unre

# 变异 5：进贡不带控制力因子（R1 行为 —— 进贡永不打折）
Test-Mutation 'tribute-ignores-control' $ctrl ($trea -replace 'controlComputed \? ControlOf\(city\) : 1f', '1f') $ann $unre

# 变异 6：结算先于控制力计算（读到 R0 占位值 1.0，控制力形同虚设）
Test-Mutation 'settle-before-control' $ctrl $trea ($ann -replace '(?s)(ControlEngine\.ComputeAll\(\).*?)(\s*TreasuryEngine\.Settle)', '$2$1') $unre

# 变异 7：动荡阈值改成加性下移（量纲与法典抑制乘数不一致）
Test-Mutation 'unrest-shift-not-multiplicative' $ctrl $trea $ann ($unre -replace 'baseThreshold \* \(1f - factor\)', 'baseThreshold - 0.1f')

Write-Host 'CONTROL_ENGINE_GREEN: distance decay + dual clamp + year cache + tribute factor + multiplicative unrest shift (7 mutations RED)'
exit 0
