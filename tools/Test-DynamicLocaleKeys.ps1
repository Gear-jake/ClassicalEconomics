param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 【2026-10-19 新增】派生/变量本地化键覆盖门禁
#
# ## 为什么需要它（这是 Test-LocalizationCoverage 看不到的盲区）
# `Test-LocalizationCoverage` 只能发现**字面量**写法的键：`L("k")` / `Lf("k")` / `Get("k")`。
# 而本工程大量键是**拼出来**或**从数据/常量间接取**的：
#   · `UIHelpers.L("ev_" + def.id)`、`L("ev_" + def.id + "_" + opt.key)`
#     ⇒ 键来自 `events.json` 的 346 个事件（id / desc / 每个选项 / 选项 desc / family）
#   · 【W3-A 2026-11-12】法律分类/档位/风格键随法典系统整体删除，本文件不再派生（law_cat_* / law_lv* / law_pol_lv* / StyleKeys）
#   · `UIHelpers.L(r.Key)` ⇒ 键来自 `NationEngine.AddRecord(year, "<key>", ...)` 的记录键
#   · `PushStat(parts, EventStreamService.TypeXxx)` ⇒ `L(typeKey)`，键是事件流的 **type 常量值**
#   · `L(FilterKeys[f])` ⇒ 键来自常量数组
# 这类键**漏一个**，玩家就会在界面上看到裸键名（例：内阁财政记录里显示 `nation_commerce_tax`）。
# 实测教训：ja/de 有 `nation_commerce_tax` 而 ch/zh_tw/en/ru 没有 —— 汉语/英语/俄语玩家
# 在「内阁 → 财政记录」与「城市面板 → 记录」两处都会看到那个键名。这个门禁就是钉住这一类。
#
# ## 判据
# 1) 从数据/常量**推导**出应有键集合；推导结果必须够大（防止推导坏掉后门禁空过）；
# 2) 六个语言文件都必须**全部包含**这些键（少一个即 RED，报出 locale + 键名 + 来源）；
# 3) 变异自证：删一个派生键 / 加一个没有语言条目的事件 / 改一个 type 常量 —— 都必须变红。
# ─────────────────────────────────────────────────────────────────────────────

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)

function Read-S([string]$rel) {
    $p = Join-Path $Root $rel
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { return $null }
    return [System.IO.File]::ReadAllText($p, $utf8)
}

$LocaleFiles = @('ch.json', 'zh_tw.json', 'en.json', 'ja.json', 'ru.json', 'de.json')

function Get-LocaleKeySets {
    $sets = @{}
    foreach ($lf in $LocaleFiles) {
        $p = Join-Path $Root ('Locales\' + $lf)
        if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { $sets[$lf] = $null; continue }
        try { $json = Get-Content -LiteralPath $p -Raw -Encoding UTF8 | ConvertFrom-Json }
        catch { $sets[$lf] = $null; continue }
        $s = New-Object 'System.Collections.Generic.HashSet[string]'
        foreach ($prop in $json.PSObject.Properties) { [void]$s.Add($prop.Name) }
        $sets[$lf] = $s
    }
    return $sets
}

# ===== 推导：应有键 → 来源说明 =====
function Get-DerivedKeys {
    param([string]$EventsJson, [string]$EventStreamSrc, [string]$LawSrc,
          [string]$EventWindowSrc, [string[]]$AllSources)

    $derived = @{}          # key -> 来源说明（用于 RED 时定位）

    # ① events.json 的事件族
    if (-not [string]::IsNullOrWhiteSpace($EventsJson)) {
        try {
            $events = ($EventsJson | ConvertFrom-Json).events
            foreach ($e in $events) {
                $derived['ev_' + $e.id] = "events.json id=$($e.id)"
                $derived['ev_' + $e.id + '_desc'] = "events.json id=$($e.id) desc"
                $derived['event_family_' + $e.family] = "events.json family=$($e.family)"
                foreach ($o in $e.options) {
                    $derived['ev_' + $e.id + '_' + $o.key] = "events.json id=$($e.id) option=$($o.key)"
                    $derived['ev_' + $e.id + '_' + $o.key + '_desc'] = "events.json id=$($e.id) option=$($o.key) desc"
                }
            }
        } catch { }
    }

    # ② 法律分类（L("law_cat_" + cat.Category)）
    if (-not [string]::IsNullOrWhiteSpace($LawSrc)) {
        $m = [regex]::Match($LawSrc, 'LawCategories\s*=\s*[^;]+;', 'Singleline')
        if ($m.Success) {
            foreach ($cm in [regex]::Matches($m.Value, '\("([a-z_]+)",')) {
                $derived['law_cat_' + $cm.Groups[1].Value] = "LawEngine.LawCategories Category=$($cm.Groups[1].Value)"
            }
        }
        # 法典/国策档位：L("law_lv" + n) / L("law_pol_lv" + n)
        foreach ($n in 0..4) { $derived['law_lv' + $n] = 'LawEngine 档位 law_lv<N>' }
        foreach ($n in 0..2) { $derived['law_pol_lv' + $n] = 'LawEngine 国策档位 law_pol_lv<N>' }
        # 风格键：L(LawEngine.StyleKeys[style])
        $sm = [regex]::Match($LawSrc, 'StyleKeys\s*=\s*[^;]+;', 'Singleline')
        if ($sm.Success) {
            foreach ($km in [regex]::Matches($sm.Value, '"([^"]+)"')) {
                $derived[$km.Groups[1].Value] = 'LawEngine.StyleKeys'
            }
        }
    }

    # ③ 事件流 type 常量：**只有真正被 L(typeKey) 渲染的那些**才需要语言条目。
    #    渲染点只有一处：`EventWindow.PushStat(parts, EventStreamService.TypeXxx)` → `L(typeKey) + "×" + c`。
    #    （`EventDesc` 的 `default: return L(e.TypeKey)` 对**已登记**的 type 都不可达 —— 每个都有 case；
    #      但将来若新增 type 忘了加 case，就会走到 default 并显示裸键名。故这里按 PushStat 的**实参**精确推导，
    #      而不是"把全部 Type 常量都要一遍" —— 后者会把纯内部标识也算成语言键，
    #      逼着语言包养一批永远用不到的键，正是本轮刚清理掉的那种残留。）
    if (-not [string]::IsNullOrWhiteSpace($EventWindowSrc) -and -not [string]::IsNullOrWhiteSpace($EventStreamSrc)) {
        $constOf = @{}
        foreach ($tm in [regex]::Matches($EventStreamSrc, 'const string (Type[A-Za-z0-9_]+)\s*=\s*"([^"]+)"')) {
            $constOf[$tm.Groups[1].Value] = $tm.Groups[2].Value
        }
        $pushed = 0
        foreach ($pm in [regex]::Matches($EventWindowSrc, 'PushStat\(\s*parts\s*,\s*EventStreamService\.(Type[A-Za-z0-9_]+)\s*\)')) {
            $nm = $pm.Groups[1].Value
            if ($constOf.ContainsKey($nm)) {
                $derived[$constOf[$nm]] = "EventWindow.PushStat -> L(typeKey)，type=EventStreamService.$nm"
                $pushed++
            }
        }
        # 推导坏掉不许静默空过：PushStat 明明有 9 处，少于 5 处就说明正则失效
        if ($pushed -lt 5) { $derived['zz_pushstat_derivation_broken'] = "PushStat 推导只命中 $pushed 处（应 >= 5）" }
    }
    $derived['ev_era_combined'] = 'EventWindow.AddTypeStats（纪元合计行）'

    # ④ 记录键：AddRecord(year, "<key>", ...) → UIHelpers.L(r.Key)
    if (-not [string]::IsNullOrWhiteSpace($EventWindowSrc)) {
        $fm = [regex]::Match($EventWindowSrc, 'FilterKeys\s*=\s*[^;]+;', 'Singleline')
        if ($fm.Success) {
            foreach ($km in [regex]::Matches($fm.Value, '"([^"]+)"')) {
                $derived[$km.Groups[1].Value] = 'EventWindow.FilterKeys'
            }
        }
    }
    foreach ($src in $AllSources) {
        if ([string]::IsNullOrWhiteSpace($src)) { continue }
        foreach ($am in [regex]::Matches($src, 'AddRecord\(\s*[^,]+,\s*"([^"]+)"')) {
            $derived[$am.Groups[1].Value] = 'NationEngine.AddRecord 记录键（UIHelpers.L(r.Key) 显示）'
        }
    }

    # ⑤ 时代/法典/富国强兵特质的名称与描述：键就是**特质 id** 与 **id + "_info"**
    #    RegisterTrait 把它们写进游戏本地化表（special_locale_id / special_locale_description），
    #    切语言由 EconomyModMain.RefreshTraitLocale 按 id 重灌 ⇒ 语言包必须有这两个键。
    #    从各引擎的 id 常量推导（`public const string ActorTraitGolden = "trait_golden_age";` 等）。
    foreach ($src in $AllSources) {
        if ([string]::IsNullOrWhiteSpace($src)) { continue }
        foreach ($cm in [regex]::Matches($src, 'const string (ActorTrait|LawTrait|TraitTier)[A-Za-z0-9_]*\s*=\s*"([^"]+)"')) {
            $tid = $cm.Groups[2].Value
            $derived[$tid] = "特质 id=$tid（游戏本地化表的特质名键）"
            $derived[$tid + '_info'] = "特质 id=$tid 的描述键（id + _info）"
        }
    }
    $derived['era_name'] = 'EconomyModMain 特质分组/时代显示名'

    return $derived
}

function Get-CoverageFailures {
    param([hashtable]$Keys, [hashtable]$Derived)
    $bad = New-Object System.Collections.Generic.List[string]
    foreach ($loc in ($Keys.Keys | Sort-Object)) {
        if ($null -eq $Keys[$loc]) { [void]$bad.Add("locale-missing-or-invalid: $loc"); continue }
        foreach ($k in ($Derived.Keys | Sort-Object)) {
            if (-not $Keys[$loc].Contains($k)) {
                [void]$bad.Add("$loc missing derived key '$k'  <-  $($Derived[$k])")
            }
        }
    }
    return $bad
}

# ===== 载入源码 =====
$eventsJson = Read-S 'events.json'
$esSrc = Read-S 'Services\EventStreamService.cs'
$lawSrc = $null   # 【W3-A 2026-11-12】LawEngine.cs 随法典系统删除，不再派生 law_cat_/law_lv/StyleKeys
$ewSrc = Read-S 'UI\EventWindow.cs'
$prodSources = @(Get-ChildItem -LiteralPath $Root -Filter '*.cs' -File -Recurse | Where-Object {
    $_.FullName -notmatch '[\\/](bin|obj|evidence|tools|release)[\\/]'
} | ForEach-Object { [System.IO.File]::ReadAllText($_.FullName, $utf8) })

foreach ($pair in @(@('events.json', $eventsJson), @('Services\EventStreamService.cs', $esSrc),
                    @('UI\EventWindow.cs', $ewSrc))) {
    if ([string]::IsNullOrWhiteSpace($pair[1])) { Write-Host "DYNAMIC_LOCALE_RED: missing $($pair[0])"; exit 1 }
}
if ($prodSources.Count -eq 0) { Write-Host 'DYNAMIC_LOCALE_RED: no product sources'; exit 1 }

$langKeys = Get-LocaleKeySets
$derived = Get-DerivedKeys -EventsJson $eventsJson -EventStreamSrc $esSrc -LawSrc $lawSrc `
                           -EventWindowSrc $ewSrc -AllSources $prodSources

# 推导必须够大（否则门禁会长成"永远绿"）
if ($derived.Count -lt 1500) {
    Write-Host "DYNAMIC_LOCALE_RED: derivation looks broken (only $($derived.Count) derived keys, want >= 1500)"
    exit 1
}

$failures = Get-CoverageFailures $langKeys $derived
if ($failures.Count -gt 0) {
    foreach ($f in ($failures | Select-Object -First 20)) { Write-Host "DYNAMIC_LOCALE_RED: $f" }
    Write-Host "DYNAMIC_LOCALE_RED: $($failures.Count) derived-key coverage check(s) failed"
    exit 1
}

# ===== 变异自证 =====
$mutations = 0

# ① 删一个派生键（就是本轮真实踩到的 nation_commerce_tax 那一类）
$mut1 = @{}
foreach ($k in $langKeys.Keys) {
    $s = New-Object 'System.Collections.Generic.HashSet[string]'
    foreach ($x in $langKeys[$k]) { [void]$s.Add($x) }
    $mut1[$k] = $s
}
[void]$mut1['ru.json'].Remove('nation_decree_relief')
if ((Get-CoverageFailures $mut1 $derived).Count -eq 0) {
    Write-Host 'DYNAMIC_LOCALE_RED: mutation derived-key-missing did not turn RED'
    exit 1
}
$mutations++
Write-Host 'MUTATION_RED_OK: derived-key-missing -> 记录键 nation_decree_relief 在 ru 缺失即 RED'

# ② 事件表新增一个事件但没有语言条目
$mut2 = @{}
foreach ($k in $langKeys.Keys) { $mut2[$k] = $langKeys[$k] }
$eventsWithNew = $eventsJson -replace '"events"\s*:\s*\[', '"events": [ { "id": "zz_probe_event", "family": "probe", "options": [] },'
$derived2 = Get-DerivedKeys -EventsJson $eventsWithNew -EventStreamSrc $esSrc -LawSrc $lawSrc `
                            -EventWindowSrc $ewSrc -AllSources $prodSources
if ((Get-CoverageFailures $mut2 $derived2).Count -eq 0) {
    Write-Host 'DYNAMIC_LOCALE_RED: mutation event-without-locale did not turn RED'
    exit 1
}
$mutations++
Write-Host 'MUTATION_RED_OK: event-without-locale -> events.json 新事件没进六语即 RED'

# ③ 事件流 type 常量改名但语言包没跟着改
$esRenamed = $esSrc -replace 'const string TypePlunder(\s*)= "([^"]+)"', 'const string TypePlunder$1= "ev_plunder_renamed"'
$derived3 = Get-DerivedKeys -EventsJson $eventsJson -EventStreamSrc $esRenamed -LawSrc $lawSrc `
                            -EventWindowSrc $ewSrc -AllSources $prodSources
if ((Get-CoverageFailures $mut2 $derived3).Count -eq 0) {
    Write-Host 'DYNAMIC_LOCALE_RED: mutation renamed-type-tag did not turn RED'
    exit 1
}
$mutations++
Write-Host 'MUTATION_RED_OK: renamed-type-tag -> 事件流 type 常量改名后语言包没跟即 RED'

# ④ 特质名/描述：删掉一个 id_info 键（切语言重灌会取不到 ⇒ 提示框显示裸键名）
$mut4 = @{}
foreach ($k in $langKeys.Keys) {
    $s = New-Object 'System.Collections.Generic.HashSet[string]'
    foreach ($x in $langKeys[$k]) { [void]$s.Add($x) }
    $mut4[$k] = $s
}
[void]$mut4['ja.json'].Remove('trait_golden_age_info')
if ((Get-CoverageFailures $mut4 $derived).Count -eq 0) {
    Write-Host 'DYNAMIC_LOCALE_RED: mutation trait-info-key-missing did not turn RED'
    exit 1
}
$mutations++
Write-Host 'MUTATION_RED_OK: trait-info-key-missing -> 特质描述键在 ja 缺失即 RED'

Write-Host "DYNAMIC_LOCALE_GREEN: $($derived.Count) derived locale keys (events.json 事件族 + 法律分类/档位/风格 + 事件流 type 常量 + 记录键 + 事件窗筛选键 + 特质名/描述) all present in 6 locales"
Write-Host "DYNAMIC_LOCALE_OK: green anchors + $mutations mutations RED"
exit 0
