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
# 2. 在**同一个门禁脚本**里找"变量 → 目标源文件"的映射（三种写法都支持，见下方 ① 段）；
# 3. 找所有锚点用法：`-notmatch '<正则>'` / `-match '<正则>'` / `-replace '<正则>', '…'`，
#    逐条对**它自己的目标文件**跑一遍正则；
# 4. 正则匹配不到 ⇒ 打印 `STALE:` 行（锚点已失效 ⇒ 对应断言/变异已经不在守东西）。
#
# ## 语义（三种，必须分开判，混了必出假警报 —— 2026-10-23 旧债 B5 收尾）
#   ① 正向断言：`-notmatch 'R'` + 体内（同行或紧邻后 3 行）有**违规信号**
#        （`return '<违规码>'` / `$failures.Add(…)` / `Bad '…'` / `…_RED` / `exit 1` / `throw`）
#        ⇒ "R 匹配不到才违规" ⇒ **R 必须能匹配上** ⇒ 匹配不到 = STALE（只有这类进入体检）。
#   ② 负向断言 A：`-match 'R'` + 体内有违规信号 ⇒ "R 出现即违规" ⇒ 匹配不到是**健康** ⇒ 跳过。
#   ③ 负向断言 B：
#        · `Assert-True ($x -notmatch 'R') 'msg'`（PowerShell 语义：断言"R 不出现"）
#        · `if ($x -notmatch 'R') { } else { return '<违规码>' }`（空真分支 + else 违规）
#        ⇒ 同样是"R 必须不出现" ⇒ 跳过。
#   ④ `-replace 'R', '…'`（变异锚点）：换不到东西 = 变异等于没做 ⇒ 也进入体检。
#   其余写法（`-match` 无违规信号、`-notmatch` 无违规信号 —— 例如 `$ok = $src -notmatch 'bad'` 这种
#   布尔谓词赋值）**语义不明**：本工具保守跳过并单独计数，**不冒充 STALE**
#   （纪律：宁可少查也不许误报 —— 假警报会让工具失去信任，等于没做）。
#
# ## 另外两条"判据对齐"（不然会误报）
#   · **大小写不敏感**：PowerShell 的 `-match` / `-notmatch` **默认忽略大小写**，本工具过去用
#     `[regex]::IsMatch` 的默认（敏感）⇒ `Path\.Combine\([^)]*"mods"\)` 对 `Path.Combine(game, "Mods")`
#     误报 STALE ✗。现在统一 `IgnoreCase`，与门禁的真实语义一致。
#   · **注释**：不少门禁先 `Strip-Comments` 再断言（`Test-RoyalVenture` 就是）⇒ 锚点只能匹配"去注释后"的文本。
#     因此：门禁里出现 `Strip-Comments` 辅助函数时，本工具**同时**试原文与去注释文本，二者之一匹配即通过 ✓。
#
# ## 自检（自带变异自证，防"工具自己空守"）
# 每次运行都会在临时目录里造一份合成门禁 + 合成源码，验证 6 种情形：正向失效必须报 STALE；
# 三种负向断言必须被跳过；大小写不敏感 / 去注释 两条判据必须真的生效。任一不符 ⇒ `ANCHORS_SELFTEST_RED`。
#
# ## 用法
#   pwsh -File tools\Check-GateAnchors.ps1
#   pwsh -File tools\Check-GateAnchors.ps1 -Quiet     # 只在有 STALE/自检失败时输出
# 退出码：0 = 全部锚点仍然有效（含按语义跳过的负向断言）；1 = 有 STALE。
# ─────────────────────────────────────────────────────────────────────────────

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)

$rxAssign = [regex]'(?m)^\s*\$(?<var>[A-Za-z_][A-Za-z0-9_]*)\s*=\s*.*?(?:ReadAllText|Get-Content)\s*\(?\s*(?:\(Join-Path\s+\$[Rr]oot\s+''(?<rel>[^'']+)''\)|\(Join-Path\s+\$[Rr]oot\s+\$(?<pvar>[A-Za-z_][A-Za-z0-9_]*)\)|''(?<rel2>[^'']+)'')'
$rxAnchor = [regex]"(?m)^(?<line>.*?)-(?<op>notmatch|match|replace)\s+'(?<pat>(?:[^']|'')*)'"
$rxVarUse = [regex]'\$(?<v>[A-Za-z_][A-Za-z0-9_]*)'
$rxViolationBody = [regex]'\$failures\.Add\(|return\s+''|exit\s+1|_RED|Bad\s+''|\bthrow\b'

function Clear-Comments([string]$s) {
    if ([string]::IsNullOrEmpty($s)) { return '' }
    $t = [regex]::Replace($s, '(?s)/\*.*?\*/', '')
    return [regex]::Replace($t, '(?m)//.*$', '')
}

# 扫描一组门禁脚本，返回统计对象（同时供正式体检与自检复用）
function Invoke-AnchorScan {
    param([string]$ScanRoot, [string[]]$GatePaths)

    $checked = 0
    $skippedMulti = 0
    $skippedNegative = 0
    $skippedUnclear = 0
    $stale = New-Object System.Collections.Generic.List[string]

    foreach ($gp in $GatePaths) {
        $gName = Split-Path $gp -Leaf
        $text = [System.IO.File]::ReadAllText($gp, $utf8)
        $gateStrips = ($text -match 'function\s+Strip-Comments|function\s+Clear-Comments')

        # ① 建 var → file 映射。三种写法都要支持（本仓库三种并存）：
        #   (a) 字面量：`$x = ReadAllText((Join-Path $Root ''Core\Patches\PatchArmyLabel.cs''), $utf8)`
        #   (b) 两跳：`$rel = ''…''` 再 `$x = ReadAllText((Join-Path $root $rel), $utf8)`
        #   (c) 助手函数：`$x = Read-T ''Core\Patches\PatchArmyLabel.cs''`
        $map = @{}
        $alias = @{}
        foreach ($pm in [regex]::Matches($text, '(?m)^\s*\$(?<v>[A-Za-z_][A-Za-z0-9_]*)\s*=\s*''(?<p>[^'']+\.cs)''\s*$')) {
            $alias[$pm.Groups['v'].Value.ToLower()] = ($pm.Groups['p'].Value -replace '\\\\', '\')
        }
        foreach ($fm in [regex]::Matches($text, '(?m)^\s*\$(?<var>[A-Za-z_][A-Za-z0-9_]*)\s*=\s*[A-Za-z_][A-Za-z0-9_-]*\s+''(?<rel>[^'']+\.cs)''\s*$')) {
            $relF = $fm.Groups['rel'].Value -replace '\\\\', '\'
            $fullF = Join-Path $ScanRoot $relF
            if (Test-Path -LiteralPath $fullF) { $map[$fm.Groups['var'].Value.ToLower()] = $fullF }
        }
        foreach ($m in $rxAssign.Matches($text)) {
            $rel = $null
            if ($m.Groups['rel'].Success) { $rel = $m.Groups['rel'].Value }
            elseif ($m.Groups['rel2'].Success) { $rel = $m.Groups['rel2'].Value }
            elseif ($m.Groups['pvar'].Success) {
                $pv = $m.Groups['pvar'].Value.ToLower()
                if ($alias.ContainsKey($pv)) { $rel = $alias[$pv] }
            }
            if (-not $rel) { continue }
            $rel = $rel -replace '\\\\', '\'
            $full = Join-Path $ScanRoot $rel
            if (Test-Path -LiteralPath $full) { $map[$m.Groups['var'].Value.ToLower()] = $full }
        }

        $lines = $text -split "`r?`n"
        for ($lineIdx = 0; $lineIdx -lt $lines.Count; $lineIdx++) {
            $line = $lines[$lineIdx]
            $lineNo = $lineIdx + 1
            foreach ($a in $rxAnchor.Matches($line)) {
                $pat = $a.Groups['pat'].Value
                $op = $a.Groups['op'].Value
                if ([string]::IsNullOrWhiteSpace($pat)) { continue }
                # PowerShell 单引号字符串里的 `''` 是转义的一个单引号 ⇒ 还原后再当正则用
                $pat = $pat -replace "''", "'"

                # 体内（同行 + 紧邻后 3 行）是否出现"违规信号"
                $body = $line
                for ($k = 1; $k -le 3 -and (($lineIdx + $k) -lt $lines.Count); $k++) { $body = $body + "`n" + $lines[$lineIdx + $k] }
                $hasViolationSignal = $rxViolationBody.IsMatch($body)

                # 语义 ③：负向断言（`Assert-True (... -notmatch ...)` / `-notmatch ... ) { }` + else 违规）
                if ($op -ne 'match') {
                    if ($line -match 'Assert-True') { $skippedNegative++; continue }
                    if ($line -match '\{\s*\}' -and ($line -match 'else\s*\{' -or (($lineIdx + 1) -lt $lines.Count -and $lines[$lineIdx + 1] -match 'return\s+'''))) {
                        $skippedNegative++
                        continue
                    }
                    # 语义 ③-c：布尔谓词赋值 `$flag = $x -notmatch 'R'`，下游用 `-not $flag` 触发违规
                    #   ⇒ "R 不出现才健康"（Test-CivilizationEligibility 就是这种）⇒ 负向断言
                    if ($line -match '^\s*\$\w+\s*=\s*.*-notmatch') {
                        $flagName = ([regex]::Match($line, '^\s*\$(?<n>\w+)\s*=')).Groups['n'].Value
                        if ($flagName -ne '' -and $body -match ('-\s*not\s+\$' + [regex]::Escape($flagName) + '\b')) {
                            $skippedNegative++
                            continue
                        }
                    }
                }
                if ($op -ne 'replace') {
                    # 语义 ②：`-match` + 违规信号 ⇒ "R 出现即违规" ⇒ 匹配不到是健康
                    if ($op -eq 'match' -and $hasViolationSignal) { $skippedNegative++; continue }
                    # 只有"`-notmatch` + 体内违规信号"这一种写法**唯一确定**"R 必须匹配"（语义 ①）。
                    # 其余（`-match` 恒负向；`-notmatch` 无违规信号 ⇒ 布尔谓词赋值等语义不明）一律跳过 ——
                    # 本工具的纪律是「宁可少查也不许误报」，语义不明的锚点单独计数，不冒充 STALE。
                    if ($op -eq 'match' -or -not $hasViolationSignal) { $skippedUnclear++; continue }
                }

                # 找这条锚点作用在哪个变量上。**保守策略，宁可少查也不许误报**：
                # 只有整行恰好只引用一个已映射变量时才认定目标；多变量行直接跳过。
                $cand = @()
                foreach ($vu in $rxVarUse.Matches($line)) {
                    $key = $vu.Groups['v'].Value.ToLower()
                    if ($map.ContainsKey($key) -and ($cand -notcontains $key)) { $cand += $key }
                }
                if ($cand.Count -ne 1) { $skippedMulti++; continue }
                $target = $map[$cand[0]]

                $checked++
                $isMatch = $false
                try {
                    $targetRaw = [System.IO.File]::ReadAllText($target, $utf8)
                    $opts = [System.Text.RegularExpressions.RegexOptions]::IgnoreCase
                    $isMatch = [regex]::IsMatch($targetRaw, $pat, $opts)
                    if (-not $isMatch -and $gateStrips) {
                        $isMatch = [regex]::IsMatch((Clear-Comments $targetRaw), $pat, $opts)
                    }
                } catch {
                    $stale.Add("STALE: $gName`:$lineNo 锚点=【正则非法】$pat 目标=$(Split-Path $target -Leaf)")
                    continue
                }
                if (-not $isMatch) {
                    $shown = if ($pat.Length -gt 70) { $pat.Substring(0, 70) + '…' } else { $pat }
                    $stale.Add("STALE: $gName`:$lineNo 锚点=$shown 目标=$(Split-Path $target -Leaf)")
                }
            }
        }
    }

    return [pscustomobject]@{
        Checked          = $checked
        SkippedMulti     = $skippedMulti
        SkippedNegative  = $skippedNegative
        SkippedUnclear   = $skippedUnclear
        Stale            = $stale
    }
}

# ── 自检：合成一个"门禁 + 源码"最小环境，验证 6 种语义（工具自己不许空守）──
function Invoke-SelfTest {
    $tmp = Join-Path ([System.IO.Path]::GetTempPath()) ('ce_anchor_' + [guid]::NewGuid().ToString('N').Substring(0, 8))
    try {
        $toolsDir = Join-Path $tmp 'tools'
        $coreDir = Join-Path $tmp 'Core'
        New-Item -ItemType Directory -Path $toolsDir -Force | Out-Null
        New-Item -ItemType Directory -Path $coreDir -Force | Out-Null
        # 合成源码：① 有 RoyalVenture, // 注释行（只有去注释后才能被行尾锚点匹配）；② 有 Hello( 调用（大小写差异）
        $probe = "namespace P`n{`n    enum E`n    {`n        RoyalVenture, // trailing note`n    }`n    class C`n    {`n        void A() { Hello(); }`n    }`n}`n"
        [System.IO.File]::WriteAllText((Join-Path $coreDir 'Probe.cs'), $probe, $utf8)
        $gate = @'
$Root = $PSScriptRoot
function Strip-Comments([string]$s) { return [regex]::Replace($s, '(?m)//.*$', '') }
$p = [System.IO.File]::ReadAllText((Join-Path $Root 'Core\Probe.cs'))
if ($p -notmatch 'NotThere') { return 'positive-dead' }
Assert-True ($p -notmatch 'NotThere') 'negative-form-a'
if ($p -notmatch 'NotThere') { } else { return 'negative-form-b' }
if ($p -match 'NotThere') {
    return 'negative-form-c'
}
if ($p -notmatch 'hello\(') { return 'case-insensitive-should-pass' }
if ($p -notmatch '(?m)^\s*RoyalVenture,\s*$') { return 'comment-strip-should-pass' }
'@
        $gatePath = Join-Path $toolsDir 'Test-Probe.ps1'
        [System.IO.File]::WriteAllText($gatePath, $gate, $utf8)
        $r = Invoke-AnchorScan -ScanRoot $tmp -GatePaths @($gatePath)
        $problems = @()
        if ($r.Stale.Count -ne 1) { $problems += ("stale-count=" + $r.Stale.Count + "（期望 1：只有正向失效那条）") }
        elseif ($r.Stale[0] -notmatch 'NotThere') { $problems += ('stale-reason-shape=' + $r.Stale[0]) }
        if ($r.SkippedNegative -ne 3) { $problems += ("skipped-negative=" + $r.SkippedNegative + "（期望 3：Assert-True / 空真分支 / 跨行 -match）") }
        if ($r.Checked -ne 3) { $problems += ("checked=" + $r.Checked + "（期望 3：正向失效 + 大小写 + 去注释）") }
        if ($problems.Count -gt 0) { return ('ANCHORS_SELFTEST_RED: ' + ($problems -join '; ')) }
        return 'ANCHORS_SELFTEST_OK: 正向失效报 STALE / 三种负向断言跳过 / 大小写不敏感 / 去注释文本 四类判据均生效'
    } finally {
        if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue }
    }
}

$selfTest = Invoke-SelfTest
if ($selfTest -notmatch '_OK') { Write-Host $selfTest; exit 1 }

$gateFiles = @(Get-ChildItem -LiteralPath (Join-Path $Root 'tools') -Filter 'Test-*.ps1' -File | Sort-Object Name)
if ($gateFiles.Count -eq 0) { Write-Host 'ANCHORS_RED: 没找到 tools\Test-*.ps1'; exit 1 }

$report = Invoke-AnchorScan -ScanRoot $Root -GatePaths @($gateFiles.FullName | ForEach-Object { $_ })

if (-not $Quiet) {
    Write-Host ("ANCHORS: 扫描 {0} 个门禁；检查 {1} 条锚点（{2} 条 -match/负向断言按语义跳过；{3} 条 -notmatch 但体内无违规信号、语义不明，保守跳过；{4} 条因目标不唯一/不是仓库源文件而跳过）" -f $gateFiles.Count, $report.Checked, $report.SkippedNegative, $report.SkippedUnclear, $report.SkippedMulti)
}
foreach ($s in $report.Stale) { Write-Host $s }

if ($report.Stale.Count -gt 0) {
    Write-Host ("ANCHORS_RED: {0} 条锚点已失效（对应断言/变异在空守）" -f $report.Stale.Count)
    exit 1
}
if (-not $Quiet) {
    Write-Host $selfTest
    Write-Host ("ANCHORS_GREEN: 全部 {0} 条锚点仍然匹配各自目标（{1} 条负向断言 + {2} 条目标不明确已跳过）" -f $report.Checked, $report.SkippedNegative, $report.SkippedMulti)
}
exit 0
