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
$rxLog     = [regex]'(Debug\.(Log|LogWarning|LogError|LogFormat)\s*\(|GameHelpers\.Log\s*\(|PerfCounters\.|LogWarning\s*\(|LogError\s*\(|throw new [A-Za-z]*Exception\s*\(|catch \([^)]*\)\s*\{[^}]*Log)'
$rxPlayer  = [regex]'(UIHelpers\.Lf?\s*\(|LocalizationService\.Get\s*\(|NotifyLocalized\s*\(|Notify\s*\(|AddLine\s*\(|AddRowButton\s*\(|CreateText\s*\(|CreateWindowTitle\s*\(|CreateButton\s*\(|\.text\s*=|SetText\s*\(|tooltip|Tooltip|LogToWorldLog|WorldLog\.|Record\s*\(|LM\.Add|LocalizedTextManager)'
$rxId      = [regex]'(custom_data|SaveSchema\.|\.set\s*\(|\.get\s*\(|data\.id\s*==|AssetId|asset\.id|id\s*=\s*"|PowerId|TabId|GUID|LayerName|GameObject\s*\(|\.name\s*==|GetMethod\s*\(|GetField\s*\(|Dictionary<[^>]*>\s*\(|new Dictionary)'

$files = @(Get-ChildItem -LiteralPath $Root -Filter '*.cs' -File -Recurse | Where-Object {
    $_.FullName -notmatch '[\\/](bin|obj|evidence|tools|release)[\\/]'
})

$rows = New-Object System.Collections.Generic.List[object]
$counts = @{ LOG = 0; ID = 0; PLAYER = 0; COMMENT = 0 }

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
        if (-not $rxCjk.IsMatch($code) -and -not $code.Contains('"')) {
            # 行尾注释里的中文：整句已定性时随句归属，否则算注释
            if ($stmtLines.Count -eq 0) {
                $counts['COMMENT']++
                $rows.Add([pscustomobject]@{ File = $rel; Line = $i + 1; Kind = 'COMMENT'; Why = '行尾注释里的中文'; Text = $trim })
                continue
            }
        }

        [void]$stmtLines.Add($i)
        $stmtBuf.Append(' ').Append($code) | Out-Null
        $stmtText = $stmtBuf.ToString()

        # 语句是否结束（够判定了）：出现分号，或本行以 { / } 收尾且已积累内容
        $hasSemi = $stmtText.Contains(';')
        $endsBlock = ($trim.EndsWith('{') -or $trim.EndsWith('}'))
        if ($hasSemi -or $endsBlock) {
            if ($rxLog.IsMatch($stmtText) -and -not $rxPlayer.IsMatch($stmtText)) {
                $stmtKind = 'LOG'; $stmtWhy = '日志/诊断语句（整句判定，含跨行拼接）'
            } elseif ($rxPlayer.IsMatch($stmtText)) {
                $stmtKind = 'PLAYER'; $stmtWhy = '进入 UI/气泡/世界日志的字符串（整句判定）'
            } elseif ($rxId.IsMatch($stmtText)) {
                $stmtKind = 'ID'; $stmtWhy = '内部标识（键/id/存档/反射，整句判定）'
            } else {
                $stmtKind = 'PLAYER'; $stmtWhy = '兜底归入面向玩家（需人工复核）'
            }
            foreach ($li in $stmtLines) {
                if (-not $rxCjk.IsMatch($lines[$li])) { continue }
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
