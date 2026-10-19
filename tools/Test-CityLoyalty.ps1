param([string]$Root = (Split-Path -Parent $PSScriptRoot))

# ─────────────────────────────────────────────────────────────────────────────
# 忠诚度 → 城市（task-10）门禁
#
# 用户红线：**忠诚度是原版系统**（`City.getLoyalty()` → `LoyaltyCalculator.calculate`），
# 我们**只读**：绝不写、绝不打补丁。本门禁守三件事：
#   ① 我们**没有**写忠诚度（`_loyalty_cached` / `_loyalty_last_time` 赋值、`setLoyalty`、`.loyalty =`）；
#   ② 我们**没有**对忠诚度相关成员下 Harmony 补丁（`LoyaltyCalculator` / `getLoyalty` /
#      `getCachedLoyalty` / `LoyaltyAsset`）；
#   ③ 忠诚度**真的接进了城市**（税收乘子存在、且乘子在 `tax` 拆分**之前**——
#      守恒靠"补数形式"构造保证：`toTreasury + leaderCut == tax`）。
# 变异 3 条，全部必须能变红。
# ─────────────────────────────────────────────────────────────────────────────

$utf8 = New-Object System.Text.UTF8Encoding($false)
function Read-Src([string]$rel) {
    $p = Join-Path $Root $rel
    if (-not (Test-Path -LiteralPath $p)) { return '' }
    return [System.IO.File]::ReadAllText($p, $utf8)
}
# 我们自己的全部源码（Core / UI / Services / Models），用于"不得出现"类静态断言
function Get-OurSources {
    $acc = New-Object System.Text.StringBuilder
    foreach ($dir in @('Core','UI','Services','Models')) {
        $full = Join-Path $Root $dir
        if (-not (Test-Path -LiteralPath $full)) { continue }
        foreach ($f in (Get-ChildItem -LiteralPath $full -Recurse -Filter '*.cs' -File)) {
            [void]$acc.AppendLine([System.IO.File]::ReadAllText($f.FullName, $utf8))
        }
    }
    return $acc.ToString()
}

$loyalty = Read-Src 'Core\CityLoyalty.cs'
$taxflow = Read-Src 'Core\Patches\PatchTaxFlow.cs'
$all     = Get-OurSources

function Get-Violation([string]$pLoyalty, [string]$pTaxflow, [string]$pAll) {
    # ① 契约：桥接层必须存在，且必须**只读**原版入口
    if ($pLoyalty -notmatch 'internal static class CityLoyalty') { return 'cityloyalty-missing' }
    if ($pLoyalty -notmatch 'getCachedLoyalty\(\)') { return 'must-read-vanilla-getCachedLoyalty' }
    if ($pLoyalty -notmatch 'isNeutral\(\)') { return 'must-treat-neutral-kingdom-as-neutral' }
    if ($pLoyalty -notmatch 'MinSamples') { return 'must-not-punish-with-insufficient-samples' }
    if ($pLoyalty -notmatch '0\.85f') { return 'tax-multiplier-lower-bound-missing' }
    if ($pLoyalty -notmatch '1\.15f') { return 'tax-multiplier-upper-bound-missing' }

    # ② 硬约束：绝不写忠诚度 / 绝不打补丁（对**我们全部源码**扫）
    if ($pAll -match '_loyalty_cached\s*=[^=]') { return 'must-never-write-loyalty-cache' }
    if ($pAll -match '_loyalty_last_time\s*=[^=]') { return 'must-never-write-loyalty-timestamp' }
    if ($pAll -match 'setLoyalty\s*\(') { return 'must-never-call-setLoyalty' }
    if ($pAll -match '\.loyalty\s*=[^=]') { return 'must-never-assign-loyalty-field' }
    foreach ($t in @('LoyaltyCalculator', 'getLoyalty', 'getCachedLoyalty', 'LoyaltyAsset')) {
        if ($pAll -match ('HarmonyPatch\s*\([^)]*' + [regex]::Escape($t))) { return "must-never-patch-loyalty-member:$t" }
        if ($pAll -match ('AccessTools\.Method\s*\([^)]*' + [regex]::Escape($t))) { return "must-never-patch-loyalty-member-AccessTools:$t" }
    }

    # ③ 真接上了：税收乘子在 tax 之后、拆分之前
    if ($pTaxflow -notmatch 'CityLoyalty\.TaxMultiplier\(') { return 'tax-seam-not-wired' }
    $iTax   = $pTaxflow.IndexOf('int tax = (int)(loot * rate);')
    $iMul   = $pTaxflow.IndexOf('CityLoyalty.TaxMultiplier(')
    $iSplit = $pTaxflow.IndexOf('int leaderCut = (int)(tax * LeaderCut());')
    if ($iTax -lt 0 -or $iMul -lt 0 -or $iSplit -lt 0) { return 'tax-seam-anchors-missing' }
    if (-not ($iTax -lt $iMul -and $iMul -lt $iSplit)) { return 'multiplier-must-be-applied-before-split' }
    # 守恒：拆分仍必须是补数形式
    if ($pTaxflow -notmatch 'int toTreasury = tax - leaderCut;') { return 'split-must-stay-complement-form' }
    return ''
}

$vv = Get-Violation $loyalty $taxflow $all
if ($vv -ne '') { Write-Host "LOYALTY_RED: $vv"; exit 1 }
Write-Host 'LOYALTY_GREEN: 只读原版 getCachedLoyalty（不写、不补丁）+ 中立/样本不足不惩罚 + 税收乘子 0.85~1.15 接在 tax 拆分之前（补数守恒不变）'

# ── 变异（3 条，必须全部变红）──
$script:Mut = 0
function Test-Mut([string]$name, [string]$loy, [string]$tax, [string]$all) {
    $v = Get-Violation $loy $tax $all
    if ($v -eq '') { Write-Host "LOYALTY_RED: mutation '$name' did not turn RED"; exit 1 }
    $script:Mut++
    Write-Host "MUTATION_RED_OK: $name -> $v"
}

# ① 插一行写忠诚度缓存（模拟"手痒去改原版值"）
Test-Mut 'write-loyalty-cache' $loyalty $taxflow ($all + "`n        city._loyalty_cached = 100;`n")

# ② 给 LoyaltyCalculator 挂补丁（模拟"干涉原版计算"）
Test-Mut 'patch-loyalty-calculator' $loyalty $taxflow ($all + "`n    [HarmonyPatch(typeof(LoyaltyCalculator), `"calculate`")]`n")

# ③ 把忠诚度从税收乘子里去掉（接了但没真生效）
Test-Mut 'loyalty-not-in-tax-multiplier' $loyalty ($taxflow -replace 'CityLoyalty\.TaxMultiplier\(city\)', '1f') $all

Write-Host ("LOYALTY_OK: green anchors + {0} mutations RED" -f $script:Mut)
exit 0
