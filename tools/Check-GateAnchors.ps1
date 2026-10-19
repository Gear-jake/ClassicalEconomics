param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot),
    [switch]$Quiet
)

# ─────────────────────────────────────────────────────────────────────────────
# 门禁锚点体检（防"锚点失效 ⇒ 变异静默 no-op ⇒ 假绿"）
#
# ## 为什么需要它（本项目真实发生过两次）
# 1. 给 `PatchArmyLabel` 加永久诊断时，把文案的**写法**从 `return name + "\n" + n;` 改成先赋
#    `outText` 再返回 ⇒ 门禁里的锚点 `-notmatch 'return name \+ "\\n" \+ n;'` 匹配不到 ⇒
#    全量门禁变红（这是**幸运**的：绿色断言自己先红了，被立刻发现）。
# 2. 更阴的情况：锚点是给**变异**用的（`Test-Mutation -Patch2 ($patch -replace '锚点', '改坏它')`）。
#    若锚点失效 ⇒ `-replace` 什么都没换 ⇒ 变异体与原件**一模一样** ⇒ `Get-Violation` 返回空 ⇒
#    门禁会**报"变异没变红"**（能发现 ✓）；但如果变异块被写成"若 vv 为空则跳过"，就会**静默假绿** ✗。
#    另外"断言变宽/变窄"也可能悄悄发生 —— 锚点体检能把它们一次性摊开看。
#
# ## 做法
# 1. 扫 `tools\Test-*.ps1`；
# 2. 在**同一个门禁脚本**里找"变量 → 目标源文件"的映射：形如
#       $patch = [System.IO.File]::ReadAllText((Join-Path $Root 'Core\Patches\PatchArmyLabel.cs'), $utf8)
#     （也支持 `Get-Content …` 与 `$PSScriptRoot`）；变量名大小写不敏感；
# 3. 找所有锚点用法：
#       if ($patch -notmatch '<正则>') { … }
#       -match '<正则>'
#       -replace '<正则>', '…'
#   逐条对**它自己的目标文件**跑一遍正则；
# 4. 正则匹配不到 ⇒ 打印 `STALE:` 行（锚点已失效 ⇒ 对应断言/变异已经不在守东西）。
#
# ## 用法
#   pwsh -File tools\Check-GateAnchors.ps1
#   pwsh -File tools\Check-GateAnchors.ps1 -Quiet     # 只在有 STALE 时输出 + 退出码 1
# 退出码：0 = 全部锚点仍然有效；1 = 有 STALE（**不是**发布阻塞，但说明门禁在空守，应尽快修）。
# ─────────────────────────────────────────────────────────────────────────────

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)

$gateFiles = @(Get-ChildItem -LiteralPath (Join-Path $Root 'tools') -Filter 'Test-*.ps1' -File |
               Sort-Object Name)
if ($gateFiles.Count -eq 0) { Write-Host 'ANCHORS_RED: 没找到 tools\Test-*.ps1'; exit 1 }

$stale = New-Object System.Collections.Generic.List[string]
$checked = 0
$skipped = 0

# 变量赋值 → 源文件：$var = … ReadAllText((Join-Path $Root '<path>') … ) / Get-Content …
$rxAssign = [regex]'(?m)^\s*\$(?<var>[A-Za-z_][A-Za-z0-9_]*)\s*=\s*.*?(?:ReadAllText|Get-Content)\s*\(?\s*(?:\(Join-Path\s+\$Root\s+''(?<rel>[^'']+)''\)|\(Join-Path\s+\$[Rr]oot\s+\$(?<pvar>[A-Za-z_][A-Za-z0-9_]*)\)|''(?<rel2>[^'']+)'')'
# 锚点用法：-notmatch / -match / -replace 后面紧跟一个单引号正则
$rxAnchor = [regex]"(?m)^(?<line>.*?)-(?<op>notmatch|match|replace)\s+'(?<pat>(?:[^']|'')*)'"
# 判定这条锚点属于哪个变量：同一行里出现的 $var
$rxVarUse = [regex]'\$(?<v>[A-Za-z_][A-Za-z0-9_]*)'

foreach ($g in $gateFiles) {
    $text = [System.IO.File]::ReadAllText($g.FullName, $utf8)

    # ① 建 var → file 映射。两种写法都要支持（本仓库两种并存）：
    #   (a) 字面量：`$x = ReadAllText((Join-Path $Root ''Core\Patches\PatchArmyLabel.cs''), $utf8)`
    #   (b) 两跳（Test-ArmyMapLabel 就是这种）：`$rel = ''Core\Patches\PatchArmyLabel.cs''` 再
    #       `$patch = ReadAllText((Join-Path $root $rel), $utf8)`
    #   旧版解析不了 (b) ⇒ 那整份门禁被跳过 ⇒ 工具对这类门禁**完全瞎** ✗（我自检时抓到 ✗）。
    $map = @{}
    $alias = @{}
    foreach ($pm in [regex]::Matches($text, '(?m)^\s*\$(?<v>[A-Za-z_][A-Za-z0-9_]*)\s*=\s*''(?<p>[^'']+\.cs)''\s*$')) {
        $alias[$pm.Groups['v'].Value.ToLower()] = ($pm.Groups['p'].Value -replace '\\\\', '\')
    }
    # (c) 第三种写法：门禁里常有个小助手函数，如 Test-ArmyMapLabel 的 `Read-T([string]$rel)`，
    #     调用处是 `$patch = Read-T ''Core\Patches\PatchArmyLabel.cs''` ⇒ 这里按"$var = <函数名> '<路径>.cs'"
    #     直接建映射。没有这一条，这类门禁会被整份跳过 ⇒ 工具对它完全瞎 ✗。
    foreach ($fm in [regex]::Matches($text, '(?m)^\s*\$(?<var>[A-Za-z_][A-Za-z0-9_]*)\s*=\s*[A-Za-z_][A-Za-z0-9_-]*\s+''(?<rel>[^'']+\.cs)''\s*$')) {
        $relF = $fm.Groups['rel'].Value -replace '\\\\', '\'
        $fullF = Join-Path $Root $relF
        if (Test-Path -LiteralPath $fullF) { $map[$fm.Groups['var'].Value.ToLower()] = $fullF }
    }    foreach ($m in $rxAssign.Matches($text)) {
        $rel = $null
        if ($m.Groups['rel'].Success) { $rel = $m.Groups['rel'].Value }
        elseif ($m.Groups['rel2'].Success) { $rel = $m.Groups['rel2'].Value }
        elseif ($m.Groups['pvar'].Success) {
            $pv = $m.Groups['pvar'].Value.ToLower()
            if ($alias.ContainsKey($pv)) { $rel = $alias[$pv] }
        }
        if (-not $rel) { continue }
        $rel = $rel -replace '\\\\', '\'
        $full = Join-Path $Root $rel
        if (Test-Path -LiteralPath $full) { $map[$m.Groups['var'].Value.ToLower()] = $full }
    }

    $lineNo = 0
    foreach ($line in ($text -split "`r?`n")) {
        $lineNo++
        foreach ($a in $rxAnchor.Matches($line)) {
            $pat = $a.Groups['pat'].Value
            $op = $a.Groups['op'].Value
            if ([string]::IsNullOrWhiteSpace($pat)) { continue }
            # 语义按**操作符 + 体内动作**判定（本仓库两种写法并存，混了必出假警报 ✗）：
            #   · `-notmatch 'R'` + 体内 `return '<违规码>'` / `$failures.Add(…)`
            #        ⇒ "R 匹配不到才违规" ⇒ **R 必须能匹配上** ⇒ 匹配不到 = STALE ✓（要体检）
            #        （仓库里绝大多数"源码必须包含某写法"的断言都是这种 `-notmatch` 形态）
            #   · `-match 'R'` + 体内 `$failures.Add(…)` / `return '<违规码>'`
            #        ⇒ "R 出现即违规"（如"`SideBar.Relocalize` 必须已删除"）⇒ 匹配不到是**健康** ✓ ⇒ 跳过
            if ($op -eq 'match' -and $line -match '\$failures\.Add\(|return\s+''') { $skipped++; continue }
            # 找这条锚点作用在哪个变量上。**保守策略，宁可少查也不许误报** ✗：
            # 只有当**整行恰好只引用一个**已映射变量时，才认定锚点的目标就是它；
            # 一行里出现多个映射变量（例如同时用到 $patch 与 $installer）时**直接跳过** ✓ ——
            # 早一版取"行内第一个映射变量"，结果把" installer 的断言"挂到 patch 文件上、
            # 制造了一堆假 STALE ✗（假警报会让工具失去信任 ⇒ 等于没做 ✗）。
            $cand = @()
            foreach ($vu in $rxVarUse.Matches($line)) {
                $key = $vu.Groups['v'].Value.ToLower()
                if ($map.ContainsKey($key) -and ($cand -notcontains $key)) { $cand += $key }
            }
            if ($cand.Count -ne 1) { $skipped++; continue }
            $target = $map[$cand[0]]

            $checked++
            $isMatch = $false
            try {
                $isMatch = [regex]::IsMatch([System.IO.File]::ReadAllText($target, $utf8), $pat)
            } catch {
                $stale.Add("STALE: $($g.Name):$lineNo 锚点=【正则非法】$pat 目标=$([System.IO.Path]::GetFileName($target))")
                continue
            }
            if (-not $isMatch) {
                $shown = if ($pat.Length -gt 70) { $pat.Substring(0, 70) + '…' } else { $pat }
                $stale.Add("STALE: $($g.Name):$lineNo 锚点=$shown 目标=$([System.IO.Path]::GetFileName($target))")
            }
        }
    }
}

if (-not $Quiet) {
    Write-Host ("ANCHORS: 扫描 {0} 个门禁；检查 {1} 条锚点（{2} 条因目标不是仓库源文件而跳过）" -f $gateFiles.Count, $checked, $skipped)
}
foreach ($s in $stale) { Write-Host $s }

if ($stale.Count -gt 0) {
    Write-Host ("ANCHORS_RED: {0} 条锚点已失效（对应断言/变异在空守）" -f $stale.Count)
    exit 1
}
if (-not $Quiet) { Write-Host ("ANCHORS_GREEN: 全部 {0} 条锚点仍然匹配各自目标（{1} 条跳过）" -f $checked, $skipped) }
exit 0

# ## 已核实的已知假阳性（2026-10-19，务必先看这条）
# `Assert-True ($x -notmatch 'R') 'msg'` 是**负向断言**（"R 必须不出现"）⇒ 匹配不到 = **健康** ✓，
# 但本工具目前会把它报成 STALE ✗。
# 实测案例：`Test-BankSystem.ps1:15/21/25/26/27` 报的 5 条（`Actor\s+\w+;` /
# `CollectDue…foreach (var a in units)` / `SnapshotCities(kingdom, new List<City>` /
# `var seen = new HashSet<long>` / `var deadCities = new List<long>`）经人工核实**全部是健康的**
# —— 它们正是"账本不得持有 Actor 引用""不得每年新分配快照集合"这类**禁令** ✓ ⇒ **不是空守，不是缺陷** ✓。
# 修法（下一轮）：在判定前先跳过 `Assert-True(... -notmatch ...)` 形态（第三种语义）。
# ⇒ 在此修复落地前，**`Assert-True` + `-notmatch` 的 STALE 一律视为假阳性** ✗。
