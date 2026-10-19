param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot),
    [string]$OutFile = '',
    [switch]$SummaryOnly
)

# ─────────────────────────────────────────────────────────────────────────────
# 硬编码中文审计（2026-10-19，task-4 A 项）
#
# 目的：把源码里所有"含中日韩汉字"的行**逐条分类**，供人工复核与后续修复排期。
#
# 分类口径（按行判定，优先级从上到下）：
#   ① LOG       日志/诊断 —— Debug.Log / LogWarning / LogError / GameHelpers.Log /
#                PerfCounters / 异常消息。**不需要**本地化（开发者看，且日志语言不影响玩家）。
#   ② ID        内部标识 —— 只作为字典键 / 存档键 / asset id / 事件流 type tag / 表名 /
#                反射方法名 / GameObject 名 / 材质名 等，不直接显示给玩家。**不需要**本地化。
#   ③ PLAYER    面向玩家文本 —— 进入 UI 的字符串（面板行、按钮、提示、Notified 气泡、
#                世界日志 LogToWorldLog、事件流展示文案、tooltip…）。**必须**本地化。
#   ④ COMMENT   注释/文档（含 /// 与 /* */ 行）—— 不是代码，单独统计，不参与①②③。
#
# 输出：Markdown 清单（默认 docs/本地化-硬编码中文清单.md），逐行给出
#       文件:行号 / 分类 / 该行原文 / 判定依据。**不是只给总数。**
# ─────────────────────────────────────────────────────────────────────────────

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)
if ([string]::IsNullOrEmpty($OutFile)) { $OutFile = Join-Path $Root 'docs\本地化-硬编码中文清单.md' }

$rxCjk = [regex]'[\u3000-\u303f\u3040-\u30ff\u3400-\u4dbf\u4e00-\u9fff\uf900-\ufaff\uff00-\uffef]'

# 分类依据正则
$rxLog     = [regex]'(Debug\.(Log|LogWarning|LogError|LogFormat)\s*\(|GameHelpers\.Log\s*\(|PerfCounters\.|WarnOnce\s*\(|LogLayout\s*\(|\[NewsDiag\]|\[SkinDiag|\[ScrollSkinDiag\]|sbDiag\.Append\(|throw new [A-Za-z]*Exception\s*\()'
$rxPlayer  = [regex]'(UIHelpers\.Lf?\s*\(|LocalizationService\.Get\s*\(|NotifyLocalized\s*\(|Notify\s*\(|AddLine\s*\(|AddRowButton\s*\(|CreateText\s*\(|CreateWindowTitle\s*\(|CreateButton\s*\(|\.text\s*=|SetText\s*\(|tooltip|Tooltip|LogToWorldLog|WorldLog\.|Record\s*\(|LM\.Add)'
# 【2026-10-19】只写不读的诊断串：MoneyFlow 流水备注（赋值给 note 变量，或 Record(kind, 中文) 的备注参数）
# 证据：全仓库无 .Note 读取点；消费者只用 Aggregate()/AggregateWorld()，返回的 KingdomFlowYear 只有数值和。
# 【2026-10-19】"只喂日志"的辅助串：变量名 logName / SetPhase 的 logName 参数 / ApplyDeflationDrag 的
# 阶段名参数 —— 它们唯一去向是 GameHelpers.Log（Debug.Log），而 HUD 阶段栏另有 cycle_phase_* locale 键。
$rxLogAux = [regex]'\blogName\s*=|SetPhase\(EconomyPhase\.|ApplyDeflationDrag\(|WinnerAttackers\s*\?|RunYear\("|isDepression\s*\? "|\b_source\s*='
$rxDiagNote = [regex]'\bnote\s*=|FlowKind\.[A-Za-z]+\s*,\s*"|DepositCity\s*\('
$rxId      = [regex]'(custom_data|SaveSchema\.|\.set\s*\(|data\.id\s*==|AssetId|asset\.id|id\s*=\s*"|PowerId|TabId|GUID|LayerName|GameObject\s*\(|\.name\s*==|GetMethod\s*\(|GetField\s*\(|new Dictionary|case [A-Z][A-Za-z]*:\s*return "|== "army_suffix"|Localized\(""|string\.Join\("")'

# 【2026-10-19 人工裁定表】逐条查证后确认**不需要本地化**的行（避免门禁/清单永远挂着"待复核"）。
# 每条都写了依据；匹配方式：文件名（子串）+ 该行的特征正则。
$adjudicated = @(
    @{ File = 'Core\Patches\PatchStatsRows.cs'; Rx = 'Localized\(';
       Verdict = 'DEAD'; Why = '死代码：TryInstall 首行 return，整个 Postfix 不可达（已停用），且是"键+兜底"包装' },
    @{ File = 'UI\EconomyHUD.cs'; Rx = 'string state = ';
       Verdict = 'LOG'; Why = '只进 Debug.Log（HUD 位置/可见性诊断），不进界面' },
    @{ File = 'Core\PatchInstaller.cs'; Rx = 'sb\.Append\(';
       Verdict = 'LOG'; Why = '诊断掩码日志（ce_diag_mask 打点），不进界面' },
    @{ File = 'UI\CityPanelKit.cs'; Rx = 'string\.Join\("';
       Verdict = 'FMT'; Why = '排版分隔符（全角加号），不是文案；如需按语言换分隔符再抽键（当前无必要）' },
    @{ File = 'Core\Estates\EstateProfile.cs'; Rx = 'case [A-Z][A-Za-z]*:\s*return "';
       Verdict = 'ID'; Why = '枚举→名称映射，实测**无任何调用方**（界面另有 estate 相关 locale 键）' },
    @{ File = 'Core\RulerEngine.cs'; Rx = '\+ "（"';
       Verdict = 'FMT'; Why = '全角括号排版；被包住的 traitStr 本身已走 ruler_trait_* locale 键' }
)
function Get-Adjudication([string]$rel, [string]$text) {
    foreach ($a in $adjudicated) {
        if ($rel.Contains($a.File) -and $text -match $a.Rx) { return $a }
    }
    return $null
}
$files = @(Get-ChildItem -LiteralPath $Root -Filter '*.cs' -File -Recurse | Where-Object {
    $_.FullName -notmatch '[\\/](bin|obj|evidence|tools|release)[\\/]'
})

$rows = New-Object System.Collections.Generic.List[object]
$counts = @{ LOG = 0; ID = 0; PLAYER = 0; COMMENT = 0; DEAD = 0; FMT = 0 }

foreach ($f in $files) {
    $rel = $f.FullName.Substring($Root.Length + 1)
    $lines = [System.IO.File]::ReadAllLines($f.FullName, $utf8)

    # 【2026-10-19 修·分类口径】必须按**整条语句**判定，不能逐行判：
    # 本工程大量日志是跨行拼接的（`Debug.Log("…" +` / 下一行 `+ " 国库=" + row.Treasury`），
    # 逐行判会让续行看不到 `Log(` 而被误判成"面向玩家" —— 实测把 CabinetEconomy/NationDebt/
    # EstateClassifier/TreasuryEngine/SpendingEngine 的诊断串全部误算进 PLAYER（虚高 ~130 行）。
    # 现在先把语句拼起来（直到出现 `;` 或 `{`/`}` 收尾），按整句分类，再把该分类摊回句内每一行。
    $stmtKind = 'NONE'; $stmtWhy = ''; $stmtLines = New-Object System.Collections.Generic.List[int]
    $stmtBuf = New-Object System.Text.StringBuilder

    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        $trim = $line.TrimStart()

        if (-not $rxCjk.IsMatch($line)) {
            # 无中文的行也要参与"语句边界"判定（否则跨行语句会被截断）
            $stmtBuf.Append(' ').Append($line) | Out-Null
            if ($stmtBuf.ToString().Contains(';') -or $trim.EndsWith('{') -or $trim.EndsWith('}')) {
                $stmtKind = 'NONE'; [void]$stmtBuf.Clear(); $stmtLines.Clear()
            }
            continue
        }

        # 注释行
        if ($trim.StartsWith('//') -or $trim.StartsWith('*') -or $trim.StartsWith('/*')) {
            if ($stmtLines.Count -eq 0) {
                $counts['COMMENT']++
                $rows.Add([pscustomobject]@{ File = $rel; Line = $i + 1; Kind = 'COMMENT'; Why = '注释/文档行'; Text = $trim })
                continue
            }
        }

        $code = [regex]::Replace($line, '(?m)//.*$', '')
        $code = [regex]::Replace($code, '(?s)/\*.*?\*/', '')

        # 【2026-10-19 修·第二处口径】代码里**没有**中文（中文只在行尾注释里）⇒ 这行不是代码中文，
        # 只能算注释。原判据多了一个 `-and -not $code.Contains('"')`（本意是别把 `const string X = "law_x"; // 中文`
        # 当成注释），结果是**所有"常量定义 + 行尾中文注释"的行全被归进 PLAYER** ——
        # LawEngine 的 48 行全是这种（`public const string LawTradeFreedom = "law_trade_freedom"; // 贸易自由`），
        # 它们其实是**内部标识**，一行都不用改。
        # 现在：代码无中文 ⇒ 只可能是注释；但这一行仍要**参与语句拼接**（否则跨行日志会丢掉 `Log(` 上下文）。
        $codeHasCjk = $rxCjk.IsMatch($code)
        if (-not $codeHasCjk) {
            if ($stmtLines.Count -eq 0) {
                $counts['COMMENT']++
                $whyC = if ($trim.StartsWith('//') -or $trim.StartsWith('*') -or $trim.StartsWith('/*')) { '注释/文档行' } else { '行尾注释里的中文（代码本身无中文）' }
                $rows.Add([pscustomobject]@{ File = $rel; Line = $i + 1; Kind = 'COMMENT'; Why = $whyC; Text = $trim })
            }
            $stmtBuf.Append(' ').Append($code) | Out-Null
            if ($stmtBuf.ToString().Contains(';') -or $trim.EndsWith('{') -or $trim.EndsWith('}')) {
                $stmtKind = 'NONE'; [void]$stmtBuf.Clear(); $stmtLines.Clear()
            }
            continue
        }

        [void]$stmtLines.Add($i)
        $stmtBuf.Append(' ').Append($code) | Out-Null
        $stmtText = $stmtBuf.ToString()

        # 语句是否结束（够判定了）：出现分号，或本行以 { / } 收尾且已积累内容
        $hasSemi = $stmtText.Contains(';')
        $endsBlock = ($trim.EndsWith('{') -or $trim.EndsWith('}'))
        if ($hasSemi -or $endsBlock) {
            if ($rxLogAux.IsMatch($stmtText)) {
                $stmtKind = 'LOG'; $stmtWhy = '只喂 GameHelpers.Log 的辅助串（HUD 阶段栏另有 cycle_phase_* locale 键）'
            } elseif ($rxDiagNote.IsMatch($stmtText)) {
                # 【2026-10-19】MoneyFlow 的 note 参数是**只写不读**的诊断串：全仓库无 Note 读取点，
                # 消费者只用 Aggregate()/AggregateWorld()，而 KingdomFlowYear 只有数值和 ⇒ 不进 UI。
                $stmtKind = 'LOG'; $stmtWhy = 'MoneyFlow/流水 note（只写不读的诊断串，已实测无读取点）'
            } elseif ($rxLog.IsMatch($stmtText)) {
                $stmtKind = 'LOG'; $stmtWhy = '日志/诊断语句（整句判定，含跨行拼接）'
            } elseif ($rxPlayer.IsMatch($stmtText)) {
                $stmtKind = 'PLAYER'; $stmtWhy = '进入 UI/气泡/世界日志的字符串（整句判定）'
            } elseif ($rxId.IsMatch($stmtText)) {
                $stmtKind = 'ID'; $stmtWhy = '内部标识（键/id/存档/反射，整句判定）'
            } else {
                $stmtKind = 'PLAYER'; $stmtWhy = '兜底归入面向玩家（需人工复核）'
            }
            foreach ($li in $stmtLines) {
                $liCode = [regex]::Replace($lines[$li], '(?m)//.*$', '')
                if (-not $rxCjk.IsMatch($liCode)) { continue }
                $counts[$stmtKind]++
                $rows.Add([pscustomobject]@{ File = $rel; Line = $li + 1; Kind = $stmtKind; Why = $stmtWhy; Text = $lines[$li].Trim() })
            }
            [void]$stmtBuf.Clear(); $stmtLines.Clear(); $stmtKind = 'NONE'; $stmtWhy = ''
        }
    }
}

Write-Host ("HARDCODED_CJK_AUDIT: 扫描 {0} 个 .cs；分类计数 = " -f $files.Count)
Write-Host ("  LOG={0}  ID={1}  PLAYER={2}  COMMENT={3}" -f $counts['LOG'], $counts['ID'], $counts['PLAYER'], $counts['COMMENT'])

# 每文件的 PLAYER 数（修复排期用）
$byFile = $rows | Where-Object { $_.Kind -eq 'PLAYER' } | Group-Object File |
          Sort-Object Count -Descending | Select-Object -First 25
Write-Host '  面向玩家（PLAYER）Top 25 文件：'
foreach ($g in $byFile) { Write-Host ("    {0,4}  {1}" -f $g.Count, $g.Name) }

if ($SummaryOnly) { exit 0 }

$sb = New-Object System.Text.StringBuilder
[void]$sb.AppendLine('# 硬编码中文 · 逐条分类清单')
[void]$sb.AppendLine()
[void]$sb.AppendLine('> 由 `tools\Audit-HardcodedCjk.ps1` 生成（可重跑）。分类口径见脚本头部注释。')
[void]$sb.AppendLine('> `PLAYER` = **必须**本地化（改 locale 键 + 六语补齐）；`LOG` / `ID` = 不需要；`COMMENT` = 注释，不参与。')
[void]$sb.AppendLine()
[void]$sb.AppendLine('## 总计')
[void]$sb.AppendLine()
[void]$sb.AppendLine('| 分类 | 行数 | 处置 |')
[void]$sb.AppendLine('|---|---:|---|')
[void]$sb.AppendLine("| PLAYER（面向玩家） | $($counts['PLAYER']) | **改 locale 键 + 六语补齐** |")
[void]$sb.AppendLine("| LOG（日志/诊断） | $($counts['LOG']) | 不需要本地化 |")
[void]$sb.AppendLine("| ID（内部标识） | $($counts['ID']) | 不需要本地化 |")
[void]$sb.AppendLine("| COMMENT（注释） | $($counts['COMMENT']) | 不是代码 |")
[void]$sb.AppendLine()
[void]$sb.AppendLine('## PLAYER 按文件分布（修复排期）')
[void]$sb.AppendLine()
[void]$sb.AppendLine('| 文件 | PLAYER 行数 |')
[void]$sb.AppendLine('|---|---:|')
foreach ($g in ($rows | Where-Object { $_.Kind -eq 'PLAYER' } | Group-Object File | Sort-Object Count -Descending)) {
    [void]$sb.AppendLine("| ``$($g.Name)`` | $($g.Count) |")
}
[void]$sb.AppendLine()
foreach ($kind in @('PLAYER', 'LOG', 'ID')) {
    [void]$sb.AppendLine("## $kind 逐条")
    [void]$sb.AppendLine()
    [void]$sb.AppendLine('| 文件:行 | 判定依据 | 原文 |')
    [void]$sb.AppendLine('|---|---|---|')
    foreach ($r in ($rows | Where-Object { $_.Kind -eq $kind })) {
        $txt = $r.Text -replace '\|', '\|'
        [void]$sb.AppendLine("| ``$($r.File):$($r.Line)`` | $($r.Why) | ``$txt`` |")
    }
    [void]$sb.AppendLine()
}
[System.IO.File]::WriteAllText($OutFile, $sb.ToString(), $utf8)
Write-Host "HARDCODED_CJK_AUDIT_WROTE: $OutFile"
exit 0
