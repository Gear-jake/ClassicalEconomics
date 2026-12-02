# Test-StatsRows.ps1 —— 城市窗口统计行补丁：**已删除状态契约**（2026-10-23 收尾）
#
# 历史（2026-10-14 整体重写时代的四条血泪教训，全部有实机日志）：
#   1) 触发重入：在 showStatsRows 里调 updateStatsRows()（内部 SetActive(false→true)）会重入本方法 ⇒ 无限递归 ⇒ 闪退；
#   2) 追加的行默认【未激活】⇒ 原版已激活完所有行，没人管我们这行 ⇒ 永不渲染（日志：激活=False）；
#   3) 追加的行不参与已完成的布局 ⇒ 需 ForceRebuildLayoutImmediate 重排容器（纯布局，安全）；
#   4) 必须用 DeclaredMethod 取 CityWindow 自己的 showStatsRows，否则会挂到基类、代码永不执行。
#
# 【2026-10-23 本门禁改写：从"补丁必须停用"升级为"补丁必须保持已删除"】
# `Core\Patches\PatchStatsRows.cs` 已**整体删除**（含 `PatchInstaller.Registry` 条目与 `docs/patches.md` 章节）：
#   · 它自 2026-10-15 起 `TryInstall()` 首行就 `return;`（从不安装）⇒ 删前删后**运行时行为完全一致**；
#   · "特产 / 控制力"这两行信息现在只由我们自己的「城市详情」面板（`UI\CityPanelKit.cs`）呈现 ⇒ 没有丢功能面。
# 本门禁因此改守四件事（每条都能变红）：
#   A) 补丁文件必须**不存在**（谁把它加回来，就必须同时改本门禁 + 通用红线，不许偷偷复活）；
#   B) `PatchInstaller.Registry` 不得再登记 `PatchStatsRows`（防"文件删了但登记还在"⇒ 启动日志里挂一个装不上的补丁）；
#   C) `docs/patches.md` 不得再有它的**章节**（`### N. PatchStatsRows`）——正文里留一行"已删除"的说明是允许的；
#   D) 活路径仍在：`UI\CityPanelKit.cs` 必须真的画特产行与控制力行（否则"删补丁"就变成了"删功能"）。
# 通用红线（任何源码都不得触碰原版窗口统计行方法）由 `tools\Test-NoVanillaWindowTouch.ps1` 守，这里再留一份窄版防单点失效。
$root = Split-Path -Parent $PSScriptRoot
$enc  = New-Object System.Text.UTF8Encoding($false)
$bad  = New-Object System.Collections.Generic.List[string]

function Get-Code([string]$path) {
    $t = [System.IO.File]::ReadAllText($path, $enc)
    $t = [regex]::Replace($t, '(?s)/\*.*?\*/', '')
    return ($t -replace '(?m)//.*$', '')
}

$patchRel = 'Core\Patches\PatchStatsRows.cs'
$patchPath = Join-Path $root $patchRel
$regPath = Join-Path $root 'Core\PatchInstaller.cs'
$docPath = Join-Path $root 'docs\patches.md'
$kitPath = Join-Path $root 'UI\CityPanelKit.cs'

# ── A) 补丁文件必须已删除 ──
if (Test-Path -LiteralPath $patchPath) { $bad.Add('PatchStatsRows.cs 必须保持已删除（它自 2026-10-15 起就不装补丁；复活必须重跑本门禁与通用红线）') }

# ── B) Registry 不得再登记 ──
if (-not (Test-Path -LiteralPath $regPath)) { $bad.Add('PatchInstaller 缺失') } else {
    $reg = Get-Code $regPath
    if ($reg -match 'PatchStatsRows') { $bad.Add('PatchInstaller.Registry 仍在登记 PatchStatsRows（文件已删 ⇒ 启动日志会挂一个装不上的补丁）') }
}

# ── C) 文档不得再有章节 ──
if (-not (Test-Path -LiteralPath $docPath)) { $bad.Add('docs/patches.md 缺失') } else {
    if ([System.IO.File]::ReadAllText($docPath, $enc) -match '(?m)^#{2,3}\s*\d*\.?\s*PatchStatsRows\s*$') {
        $bad.Add('docs/patches.md 仍保留 PatchStatsRows 章节（应改为一行"已删除"说明）')
    }
}

# ── D) 活路径：城市详情面板仍画特产 / 控制力 ──
if (-not (Test-Path -LiteralPath $kitPath)) { $bad.Add('缺 UI\CityPanelKit.cs') } else {
    $kit = Get-Code $kitPath
    if ($kit -notmatch 'CityEconomy\.GetSpecialty\(') { $bad.Add('城市详情面板必须仍读特产（CityEconomy.GetSpecialty）') }
    if ($kit -notmatch 'SpecialtyCatalog\.Lookup\(') { $bad.Add('城市详情面板必须仍显示特产名（SpecialtyCatalog.Lookup）') }
    if ($kit -notmatch 'cabinet_city_control') { $bad.Add('城市详情面板必须仍显示控制力行（cabinet_city_control）') }
    if ($kit -notmatch 'specialty_compat_na') { $bad.Add('兼容模式下特产改为一行口径说明（specialty_compat_na）—— 不许静默消失') }
}

# ── 通用红线窄版：任何产品源码都不得出现原版窗口统计行方法名 ──
function Get-StatRowViolation([string]$rel, [string]$code) {
    # 【Wave6 · 2026-11-15】按帝盒 KingdomWindowPatch 的做法接管王国窗口统计行 —— 只放行这一个文件，并附三条硬约束。
    if ($rel -eq 'Core\Patches\PatchTechKingdomWindow.cs') {
        if ($code -notmatch 'TechKingdomWindowEnabled') { return ('王国窗口科技行必须由 TechKingdomWindowEnabled 开关门控：' + $rel) }
        if ($code -match 'updateStatsRows\b') { return ('王国窗口科技行不得调用 updateStatsRows（重入源）：' + $rel) }
        if ($code -notmatch 'HarmonyId') { return ('王国窗口科技行必须自带独立 HarmonyId：' + $rel) }
        return ''
    }
    if ($code -match 'showStatRow\b|showStatsRows\b|updateStatsRows\b') { return ('禁止触碰原版窗口统计行方法：' + $rel) }
    return ''
}
$productCs = @(Get-ChildItem -LiteralPath $root -Filter '*.cs' -File -Recurse -ErrorAction SilentlyContinue | Where-Object {
    $_.FullName -notmatch '[\\/](bin|obj|evidence|tools|release)[\\/]'
})
if ($productCs.Count -eq 0) { $bad.Add('通用红线无法执行：没找到任何产品 C# 源文件') }
foreach ($f in $productCs) {
    $rel = $f.FullName.Substring($root.Length + 1)
    $v = Get-StatRowViolation $rel (Get-Code $f.FullName)
    if ($v -ne '') { $bad.Add($v) }
}

if ($bad.Count -gt 0) { foreach ($b in $bad) { Write-Host ("STATS_ROWS_FAIL: " + $b) }; Write-Host ("STATS_ROWS_RED: " + $bad.Count); exit 1 }
Write-Host 'STATS_ROWS_GREEN: 统计行补丁保持已删除（文件 / Registry / 文档章节三处一致）+ 城市详情面板仍画特产与控制力 + 无源码触碰原版窗口统计行方法'

# ── 变异自证：把补丁复活、把登记加回、把活路径删掉，必须 RED ──
$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [bool]$FileExists, [string]$Reg, [string]$Doc, [string]$Kit, [string]$ExtraCode = '')
    $mBad = New-Object System.Collections.Generic.List[string]
    if ($FileExists) { $mBad.Add('PatchStatsRows.cs 必须保持已删除') }
    if ($Reg -match 'PatchStatsRows') { $mBad.Add('Registry 仍在登记 PatchStatsRows') }
    if ($Doc -match '(?m)^#{2,3}\s*\d*\.?\s*PatchStatsRows\s*$') { $mBad.Add('docs 仍保留章节') }
    if ($Kit -notmatch 'CityEconomy\.GetSpecialty\(') { $mBad.Add('缺特产读取') }
    if ($Kit -notmatch 'cabinet_city_control') { $mBad.Add('缺控制力行') }
    if ($ExtraCode -ne '' -and (Get-StatRowViolation 'Core\Patches\X.cs' $ExtraCode) -ne '') { $mBad.Add('源码触碰统计行方法') }
    if ($mBad.Count -eq 0) {
        Write-Host ("STATS_ROWS_RED: mutation '" + $Name + "' did not turn RED (gate not sensitive)")
        exit 1
    }
    $script:MutationCount++
    Write-Host ("MUTATION_RED_OK: " + $Name + " -> " + $mBad[0])
}

$regText = if (Test-Path -LiteralPath $regPath) { Get-Code $regPath } else { '' }
$docText = if (Test-Path -LiteralPath $docPath) { [System.IO.File]::ReadAllText($docPath, $enc) } else { '' }
$kitText = if (Test-Path -LiteralPath $kitPath) { Get-Code $kitPath } else { '' }

Test-Mutation -Name 'patch-file-came-back'      -FileExists $true  -Reg $regText -Doc $docText -Kit $kitText
Test-Mutation -Name 'registry-entry-came-back'  -FileExists $false -Reg ($regText + "`n            (`"PatchStatsRows`", `"x`", () => Patches.PatchStatsRows.TryInstall()),") -Doc $docText -Kit $kitText
Test-Mutation -Name 'doc-section-came-back'     -FileExists $false -Reg $regText -Doc ($docText + "`n### 9. PatchStatsRows`n") -Kit $kitText
Test-Mutation -Name 'live-specialty-row-dropped' -FileExists $false -Reg $regText -Doc $docText -Kit ($kitText -replace 'CityEconomy\.GetSpecialty\(', 'CityEconomy.GetOther(')
Test-Mutation -Name 'live-control-row-dropped'  -FileExists $false -Reg $regText -Doc $docText -Kit ($kitText -replace 'cabinet_city_control', 'cabinet_city_x')
Test-Mutation -Name 'stat-row-method-came-back' -FileExists $false -Reg $regText -Doc $docText -Kit $kitText -ExtraCode 'window.updateStatsRows();'

Write-Host ("STATS_ROWS_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
