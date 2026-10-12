# Test-SpendHeavyBudget.ps1 —— 昂贵消费类限流契约（性能）
# 背景：开战时 PickSpendKindByContext 把"买武器/造军械/批发武器"权重 ×3/×2/×2，而这三类都会走
# 原版物品生成与装备穿戴（真实状态变更 + 分配）⇒ 多年来"一开战就卡"的直接原因。
# 契约：① 年度预算常量存在且为正值；② 每年开头清零；③ 超预算必须**降级**（改成更便宜的消费类），
#       而不是直接放弃（放弃会让经济流水出现空洞）；④ 三类都必须被覆盖。
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$enc = New-Object System.Text.UTF8Encoding($false)
$fail = 0
function Bad([string]$m) { Write-Host "SPEND_HEAVY_BUDGET_FAIL: $m"; $script:fail++ }
$src = [System.IO.File]::ReadAllText((Join-Path $root 'Core\SpendingEngine.cs'), $enc)

if ($src -notmatch 'HeavySpendBudgetPerYear\s*=\s*(\d+)') { Bad '缺年度预算常量' }
elseif ([int]$Matches[1] -le 0) { Bad '预算常量必须为正' }

if ($src -notmatch '_heavySpentThisYear\s*=\s*0;') { Bad '每年开头没有清零计数' }
foreach ($k in @('SpendKind\.BuyWeapon', 'SpendKind\.CraftArsenal', 'SpendKind\.WholesaleWeapons')) {
    if ($src -notmatch $k) { Bad "预算未覆盖 $k" }
}
if ($src -notmatch '_heavySpentThisYear >= HeavySpendBudgetPerYear\)\s*kind\s*=\s*SpendKind\.PayTax;') {
    Bad '超预算未降级为缴税（或降级目标不是便宜的消费类）'
}
if ($src -notmatch 'else _heavySpentThisYear\+\+;') { Bad '未在使用时累加预算计数' }

# 预算必须明显小于年度处理上限，否则限流形同虚设
$capM = [regex]::Match($src, 'SpendingCapPerYear')
if (-not $capM.Success) { Bad '找不到年度处理上限（cap）参照' }
if ($src -match 'HeavySpendBudgetPerYear\s*=\s*(\d+)') {
    $budget = [int]$Matches[1]
    if ($budget -gt 2000) { Bad "昂贵类预算 $budget 过大（应与 cap 同量级且更小）" }
}

if ($fail -gt 0) { Write-Host "SPEND_HEAVY_BUDGET_RED: $fail"; exit 1 }
Write-Host 'SPEND_HEAVY_BUDGET_GREEN: 昂贵类限流 + 降级 + 计数齐备'