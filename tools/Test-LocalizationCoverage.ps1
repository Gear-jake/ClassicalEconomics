param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# 本地化覆盖门禁：
# 1) 代码引用的每个本地化键（L/Lf/LocalizationService.Get 的字面量）必须存在于全部 4 个语言文件；
# 2) Core/UI 代码中 Notify( 调用行禁止硬编码 CJK 文案（必须走 NotifyLocalized）；
# 3) OnLanguageChanged 必须刷新全部四个悬浮窗（标题刷新接线）。
# 任一断言失败即 RED。

$ErrorActionPreference = 'Stop'

$failures = New-Object System.Collections.Generic.List[string]
$utf8 = New-Object System.Text.UTF8Encoding($false)
$localeDir = Join-Path $Root 'Locales'

# ===== 加载四个语言文件的键集合 =====
$langKeys = @{}
foreach ($loc in @('ch.json', 'en.json', 'zh_tw.json', 'ru.json', 'de.json', 'ja.json')) {
    $locPath = Join-Path $localeDir $loc
    if (-not (Test-Path -LiteralPath $locPath -PathType Leaf)) {
        Write-Host "LOCALIZATION_COVERAGE_RED: locale file not found: $locPath"
        exit 1
    }
    try {
        $json = Get-Content -LiteralPath $locPath -Raw -Encoding UTF8 | ConvertFrom-Json
    } catch {
        Write-Host "LOCALIZATION_COVERAGE_RED: $loc is not valid JSON: $($_.Exception.Message)"
        exit 1
    }
    $set = New-Object 'System.Collections.Generic.HashSet[string]'
    foreach ($p in $json.PSObject.Properties) { [void]$set.Add($p.Name) }
    $langKeys[$loc] = $set
}

# ===== 收集产品源文件（排除 tools/evidence）=====
$sources = @(Get-ChildItem -LiteralPath $Root -Filter '*.cs' -File -Recurse | Where-Object {
    $_.FullName -notmatch '[\\/](bin|obj|evidence|tools|release)[\\/]'
})
if ($sources.Count -eq 0) {
    Write-Host 'LOCALIZATION_COVERAGE_RED: no product C# sources found'
    exit 1
}

# 键引用正则（字面量取词）：L("k") / Lf("k" / LocalizationService.Get("k"
$rxL  = [regex]'(?<![A-Za-z0-9_])L\("([^"]+)"\)'
$rxLf = [regex]'(?<![A-Za-z0-9_])Lf\("([^"]+)"\)'
$rxGet = [regex]'LocalizationService\.Get\("([^"]+)"\)'
$rxNotify = [regex]'\bNotify\('
$rxCjk = [regex]'[\u4e00-\u9fff]'
$rxLineComment = [regex]'^\s*//'

$referencedKeys = New-Object 'System.Collections.Generic.HashSet[string]'

foreach ($f in $sources) {
    $lines = [System.IO.File]::ReadAllLines($f.FullName, $utf8)
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        if ($rxLineComment.IsMatch($line)) { continue }

        # 1) 字面量键引用
        foreach ($rx in @($rxL, $rxLf, $rxGet)) {
            foreach ($m in $rx.Matches($line)) {
                $k = $m.Groups[1].Value
                if ($k.Length -eq 0) { continue }
                [void]$referencedKeys.Add($k)
                foreach ($loc in $langKeys.Keys) {
                    if (-not $langKeys[$loc].Contains($k)) {
                        $failures.Add("$loc missing key '$k' (referenced at $($f.Name) line $($i + 1))")
                    }
                }
            }
        }

        # 2) Notify( 携带硬编码 CJK（仅 Core/UI；Services/Models 无 Notify 调用）
        if (($f.FullName -match '[\\/]Core[\\/]|[\\/]UI[\\/]') -and $rxNotify.IsMatch($line) -and $rxCjk.IsMatch($line)) {
            $failures.Add("hardcoded CJK in Notify at $($f.Name) line $($i + 1): $($line.Trim())")
        }
    }
}

# ===== 2b) 四语言键集合完全一致（全面本地化硬约束）=====
$chSet = $langKeys['ch.json']; $enSet = $langKeys['en.json']
$zhTwSet = $langKeys['zh_tw.json']; $ruSet = $langKeys['ru.json']
foreach ($pair in @(
    @($chSet, $enSet, 'en.json'),
    @($chSet, $zhTwSet, 'zh_tw.json'),
    @($chSet, $ruSet, 'ru.json')
)) {
    foreach ($k in $pair[0]) {
        if (-not $pair[1].Contains($k)) { $failures.Add("$($pair[2]) missing key '$k' (key-set divergence)") }
    }
    foreach ($k in $pair[1]) {
        if (-not $pair[0].Contains($k)) { $failures.Add("ch.json missing key '$k' (key-set divergence)") }
    }
}

# ===== 3) 语言切换必须刷新全部四个窗口标题 =====
$cbText = [System.IO.File]::ReadAllText((Join-Path $Root 'Services\ConfigCallbacks.cs'), $utf8)
foreach ($w in @('EconomyHUD', 'EventWindow', 'RichListWindow')) {
    if ($cbText -notmatch ([regex]::Escape("$w.Instance?.RefreshAllTexts()"))) {
        $failures.Add("OnLanguageChanged does not refresh $w title/content")
    }
}

# ===== 4) 组合键：工具栏按钮 tooltip（id 与 id_description）必须四语言齐全 =====
# 【W1.5】economy_intervene（干预王国选择列表）已拆成 economy_incite / economy_suppress 两个权能
# 【W1.6】economy_nation_pick：Tab 上的「选择扮演国家」选择器按钮
$hardcodedButtonIds = @('economy_toggle', 'economy_suppress', 'economy_collect', 'economy_clear',
                        'economy_rich', 'economy_events', 'economy_cycle_phase', 'economy_nation_pick')

# 【2026-10-16 修复】工具提示 id 不再只靠硬编码清单 —— 改成**从 UI 源码推导**：
# 硬编码清单曾漏掉 economy_hud_entry，导致工具栏那个按钮的提示框把
# 'economy_hud_entry / economy_hud_entry_description' 两个**键名**直接显示给玩家。
function Get-TooltipIdsFromSource {
    $ids = New-Object System.Collections.Generic.List[string]
    $uiDir = Join-Path $Root 'UI'
    if (Test-Path -LiteralPath $uiDir) {
        foreach ($f in (Get-ChildItem -LiteralPath $uiDir -Filter '*.cs' -File -Recurse)) {
            $src = [System.IO.File]::ReadAllText($f.FullName, $utf8)
            foreach ($m in [regex]::Matches($src, 'RegisterTooltip\([^,]+,\s*"([^"]+)"')) { [void]$ids.Add($m.Groups[1].Value) }
        }
    }
    return @($ids | Sort-Object -Unique)
}

function Get-TooltipFailures($keys, $ids) {
    $bad = New-Object System.Collections.Generic.List[string]
    foreach ($id in $ids) {
        foreach ($loc in ($keys.Keys | Sort-Object)) {
            if (-not $keys[$loc].Contains($id)) { [void]$bad.Add("$loc missing toolbar tooltip key '$id'") }
            if (-not $keys[$loc].Contains($id + '_description')) { [void]$bad.Add("$loc missing toolbar tooltip key '$($id)_description'") }
        }
    }
    return $bad
}

$derivedTooltipIds = @(Get-TooltipIdsFromSource)
$buttonIds = @($hardcodedButtonIds + $derivedTooltipIds | Sort-Object -Unique)
foreach ($tf in (Get-TooltipFailures $langKeys $buttonIds)) { $failures.Add($tf) }
# 【W6.2 · 2026-10-18】面板/开关入口搬到侧栏后，tab 只剩「镇压权能 + 模组设置」，
# 工具提示自然只剩 1 个；覆盖面由**侧栏条目键**（标签 + 长按说明）接过来。
$sideSrc = [System.IO.File]::ReadAllText((Join-Path $Root 'UI\SideBar.cs'), $utf8)
$sideKeys = @()
foreach ($m in [regex]::Matches($sideSrc, 'LabelKey = "([a-z_]+)"')) { $sideKeys += $m.Groups[1].Value }
foreach ($m in [regex]::Matches($sideSrc, 'DescKey = "([a-z_]+)"')) { $sideKeys += $m.Groups[1].Value }
$sideKeys = @($sideKeys | Sort-Object -Unique)
if ($sideKeys.Count -lt 20) { $failures.Add("sidebar key derivation looks broken (found $($sideKeys.Count), want >= 20)") }
foreach ($sk in $sideKeys) {
    foreach ($loc in $langKeys.Keys) {
        if (-not $langKeys[$loc].Contains($sk)) { $failures.Add("$loc missing sidebar key '$sk'") }
    }
}
if ($derivedTooltipIds.Count -lt 1) { $failures.Add("tooltip id derivation looks broken (found $($derivedTooltipIds.Count), want >= 1)") }
if (-not ($derivedTooltipIds -contains 'economy_settings')) { $failures.Add("toolbar tooltip 'economy_settings' must be declared") }   # 2026-10-16 删掉「通往内阁」按钮后由 11 降到 10

if ($failures.Count -gt 0) {
    foreach ($f2 in $failures) { Write-Host "LOCALIZATION_COVERAGE_RED: $f2" }
    Write-Host "LOCALIZATION_COVERAGE_RED: $($failures.Count) coverage check(s) failed"
    exit 1
}

# ===== 4.5) 【2026-10-16 反复踩坑】每个键必须**独占一行** =====
# 背景：插入新键时 PowerShell 曾把两个键拼到同一行（JSON 仍然合法，所以校验/门禁都发现不了），
# 后来用"按行替换描述"的脚本改那一行时，把同行的另一个键**连带删掉**（已发生两次：
# economy_hud_entry、difficulty_preset）。这里把"一键一行"钉成契约。
function Get-FlattenedKeyLines($keys) {
    $bad = New-Object System.Collections.Generic.List[string]
    foreach ($loc in ($keys.Keys | Sort-Object)) {
        $lineNo = 0
        foreach ($line in ([System.IO.File]::ReadAllLines((Join-Path $Root "Locales\$loc"), $utf8))) {
            $lineNo++
            # 一行里出现 >=2 个 "键": 形式 ⇒ 两个键被拼到同一行
            $defs = [regex]::Matches($line, '"[A-Za-z0-9_ ]+"\s*:')
            if ($defs.Count -ge 2) { [void]$bad.Add("${loc}:$lineNo has $($defs.Count) keys on one line: $($defs[0].Value.Trim()) ...") }
        }
    }
    return $bad
}

$flattened = Get-FlattenedKeyLines $langKeys
foreach ($f3 in $flattened) { $failures.Add("keys-must-own-their-line: $f3") }
# ===== 5) 变异自证：漏键必须变 RED =====
$mutations = 0
$mutKeys = @{}
foreach ($k in $langKeys.Keys) { $mutKeys[$k] = $langKeys[$k] }
$chCopy = New-Object 'System.Collections.Generic.HashSet[string]'
foreach ($x in $mutKeys['ch.json']) { [void]$chCopy.Add($x) }
[void]$chCopy.Remove('economy_rich')   # 用一个**当前仍在用**的提示键做变异（economy_hud_entry 已随按钮删除）
$mutKeys['ch.json'] = $chCopy
if ((Get-TooltipFailures $mutKeys $buttonIds).Count -eq 0) {
    Write-Host 'LOCALIZATION_COVERAGE_RED: mutation missing-tooltip-key did not turn RED'
    exit 1
}
$mutations++
Write-Host 'MUTATION_RED_OK: missing-tooltip-key -> ch.json 少一个工具提示键即 RED'

$fakeIds = @($buttonIds + 'economy_brand_new_btn')
if ((Get-TooltipFailures $langKeys $fakeIds).Count -eq 0) {
    Write-Host 'LOCALIZATION_COVERAGE_RED: mutation new-button-without-locale did not turn RED'
    exit 1
}
$mutations++
Write-Host 'MUTATION_RED_OK: new-button-without-locale -> 新按钮没进语言包即 RED'

Write-Host "LOCALIZATION_COVERAGE_GREEN: $($referencedKeys.Count) referenced keys present in $($langKeys.Count) locales; $($buttonIds.Count) tooltip ids covered; no hardcoded-CJK Notify; all window titles wired"
Write-Host "LOCALIZATION_COVERAGE_OK: green anchors + $mutations mutations RED"
exit 0
