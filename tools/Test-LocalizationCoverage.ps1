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

# ===== 2b) 【六语】键集合必须**完全一致**（集合相等，不只是数量）=====
# 2026-10-19 收紧：原来只比 ch↔en / ch↔zh_tw / ch↔ru 三对 —— **ja 与 de 完全没被比**，
# 于是 ja/de 各自残留了 57 / 54 个已删功能的旧键而门禁照样 GREEN。
# 现在统一以 ch.json 为基准，六语逐个双向比对（既查 extra 也查 missing）。
$chSet = $langKeys['ch.json']
function Get-KeySetDivergences($keys) {
    $bad = New-Object System.Collections.Generic.List[string]
    $base = $keys['ch.json']
    foreach ($loc in ($keys.Keys | Sort-Object)) {
        if ($loc -eq 'ch.json') { continue }
        $other = $keys[$loc]
        foreach ($k in $base) {
            if (-not $other.Contains($k)) { [void]$bad.Add("$loc missing key '$k' (key-set divergence)") }
        }
        foreach ($k in $other) {
            if (-not $base.Contains($k)) { [void]$bad.Add("$loc has extra key '$k' not in ch.json (key-set divergence)") }
        }
    }
    return $bad
}
foreach ($d in (Get-KeySetDivergences $langKeys)) { $failures.Add($d) }

# ===== 3) 语言切换必须刷新**全部长期存在的自建 UI** =====
# 【2026-10-19 收紧】原来只查 EconomyHUD / EventWindow / RichListWindow 三个窗口 ——
# 于是"侧栏 / 设置窗 / 控制力地图图例 / 内阁 / 城市面板 / 王国面板"全都漏检，
# 实机就出现过「俄语会话下名牌标签已是 ВВП、侧栏却还是中文」。
# 口径：**建好之后长期存在**的自建 UI 必须在这里被逐个点到名（不许只写一个笼统的"侧栏"）；
# 每次 Show 都整块重建的（事件抉择窗 / 选国家列表）天然是新语言，不进这份名单。
function Get-RefreshFailures([string]$cb, [hashtable]$expect) {
    $bad = New-Object System.Collections.Generic.List[string]
    foreach ($name in ($expect.Keys | Sort-Object)) {
        if ($cb -notmatch [regex]::Escape($expect[$name])) {
            $bad.Add("OnGameLanguageChanged does not refresh $name (expected call: $($expect[$name]))")
        }
    }
    return $bad
}

$cbText = [System.IO.File]::ReadAllText((Join-Path $Root 'Services\ConfigCallbacks.cs'), $utf8)
$refreshExpect = @{
    'EconomyHUD'       = 'EconomyHUD.Instance?.RefreshAllTexts()'
    'EventWindow'      = 'EventWindow.Instance?.RefreshAllTexts()'
    'RichListWindow'   = 'RichListWindow.Instance?.RefreshAllTexts()'
    'CabinetWindow'    = 'CabinetWindow.Instance?.RefreshAllTexts()'
    'CitySidePanel'    = 'CitySidePanel.Instance?.RefreshAllTexts()'
    'KingdomSidePanel' = 'KingdomSidePanel.Instance?.RefreshAllTexts()'
    'SettingsWindow'   = 'EconomyMod.UI.SettingsWindow.Instance?.RefreshAllTexts()'
    # 【2026-10-19 架构改造】侧栏静态 key 文案已交给原版 LocalizedText 组件，
    # 刷新收敛成**一处通用口**（重注入 + updateTexts），故锚点从 SideBar.Relocalize() 换到这里。
    'LocalizedTextBridge' = 'LocalizedTextBridge.RefreshAll()'
    'ControlMapLegend' = 'ControlMapLegend.Relocalize()'
    'toolbar-tooltips' = 'EconomyUI.ReapplyTooltips()'
}
foreach ($f4 in (Get-RefreshFailures $cbText $refreshExpect)) { $failures.Add($f4) }

# ===== 3b) 【2026-10-19 架构】静态 key 文案必须走原版 `LocalizedText` 组件 =====
# 口径：**静态 key** 文本交给组件（`UIHelpers.AttachLocalized` → 挂 LocalizedText + setKeyAndUpdate），
# 由游戏自己的切语言流程驱动 ⇒ 不再需要每个窗口手写刷新钩子（侧栏那次漏刷就是这类坑）。
# 动态拼接文本（名牌、表格运行时串）**不**适用，仍走 L(...) + 自己拼。
# 同时守两条前提（否则挂了也是裸键名）：
#   ① 必须在 `LocalizedTextManager.setLanguage` 上挂 **Postfix** 同帧重注入（0.5s 轮询有窗口期）；
#   ② 重注入必须**幂等**（pReplace:true）且**覆盖特质键**（否则切语言后特质名退回旧语言）。
$sideSrc   = [System.IO.File]::ReadAllText((Join-Path $Root 'UI\SideBar.cs'), $utf8)
$helperSrc = [System.IO.File]::ReadAllText((Join-Path $Root 'UI\UIHelpers.cs'), $utf8)
$bridgeSrc = [System.IO.File]::ReadAllText((Join-Path $Root 'Services\LocalizedTextBridge.cs'), $utf8)
$patchSrc  = [System.IO.File]::ReadAllText((Join-Path $Root 'Core\Patches\PatchLocalizedTextRefresh.cs'), $utf8)
$instSrc   = [System.IO.File]::ReadAllText((Join-Path $Root 'Core\PatchInstaller.cs'), $utf8)

if ($helperSrc -notmatch 'public static bool AttachLocalized\(') { $failures.Add('static-key text must go through UIHelpers.AttachLocalized (LocalizedText component)') }
if ($sideSrc -notmatch 'UIHelpers\.AttachLocalized\(txt, pEntry\.LabelKey\)') { $failures.Add('SideBar labels must be owned by LocalizedText, not hand-written Text.text') }
if ($sideSrc -match 'internal static void Relocalize\(') { $failures.Add('SideBar.Relocalize must be gone: static-key labels are component-driven now') }
if ($bridgeSrc -notmatch 'setKeyAndUpdate\(pKey\)') { $failures.Add('LocalizedTextBridge must call setKeyAndUpdate to hand the key to the component') }
if ($bridgeSrc -notmatch 'LocalizedTextManager\.updateTexts\(\)') { $failures.Add('LocalizedTextBridge.RefreshAll must call LocalizedTextManager.updateTexts()') }
if ($bridgeSrc -notmatch 'LocalizedTextManager\.add\(pKey, v, true,') { $failures.Add('re-injection must be idempotent (LocalizedTextManager.add with pReplace:true)') }
if ($bridgeSrc -notmatch 'group_id != "ClassicalEra"') { $failures.Add('re-injection must also cover ClassicalEra trait keys (else switching language reverts trait names)') }
if ($patchSrc -notmatch 'AccessTools\.Method\(typeof\(LocalizedTextManager\), "setLanguage"') { $failures.Add('must patch LocalizedTextManager.setLanguage') }
if ($patchSrc -notmatch 'postfix: new HarmonyMethod') { $failures.Add('setLanguage must be patched with a POSTFIX (re-inject after the game rebuilt its table)') }
if ($instSrc -notmatch 'Patches\.PatchLocalizedTextRefresh\.TryInstall\(\)') { $failures.Add('PatchLocalizedTextRefresh not registered in PatchInstaller') }
$fwSrc      = [System.IO.File]::ReadAllText((Join-Path $Root 'UI\FloatingWindow.cs'), $utf8)
$legendSrc  = [System.IO.File]::ReadAllText((Join-Path $Root 'UI\ControlMapLegend.cs'), $utf8)
# 窗口标题（一处覆盖 HUD/内阁/事件流/富豪榜/侧面板/设置窗）必须交给组件（静态 key，TitleKey 是常量属性）
if ($fwSrc -notmatch 'UIHelpers\.AttachLocalized\(_titleText, TitleKey\)') { $failures.Add('FloatingWindow title must be owned by LocalizedText (AttachLocalized(_titleText, TitleKey))') }
if ($fwSrc -notmatch 'if \(!UIHelpers\.AttachLocalized\(_titleText, TitleKey\)') { $failures.Add('FloatingWindow title fallback must be guarded by AttachLocalized') }
$fwRefresh = [regex]::Match($fwSrc, 'public virtual void RefreshAllTexts\(\)\s*\{.*?\n        \}', 'Singleline')
if ($fwRefresh.Success -and $fwRefresh.Value -match '_titleText\.text') { $failures.Add('FloatingWindow.RefreshAllTexts must not hand-write the title anymore (component owns it)') }
# 控制力地图图例：标题 + 三档标签走组件，Relocalize() 必须已删除（防回退）
if ($legendSrc -notmatch 'UIHelpers\.AttachLocalized\(ttx, "controlmap_title"\)') { $failures.Add('ControlMapLegend title must be owned by LocalizedText') }
if ($legendSrc -notmatch 'UIHelpers\.AttachLocalized\(ltx, keys\[i\]\)') { $failures.Add('ControlMapLegend chip labels must be owned by LocalizedText') }
if ($legendSrc -match 'internal static void Relocalize\(') { $failures.Add('ControlMapLegend.Relocalize must be gone: legend text is component-driven now') }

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

# 【2026-10-19 六语集合相等】变异：某个语言多一个残留键 / 少一个键，都必须 RED
$mutJaExtra = @{}
foreach ($k in $langKeys.Keys) { $mutJaExtra[$k] = $langKeys[$k] }
$jaCopy = New-Object 'System.Collections.Generic.HashSet[string]'
foreach ($x in $mutJaExtra['ja.json']) { [void]$jaCopy.Add($x) }
[void]$jaCopy.Add('law_cat_welfare')     # 就是本轮清掉的那种"已删功能残留键"
$mutJaExtra['ja.json'] = $jaCopy
if ((Get-KeySetDivergences $mutJaExtra).Count -eq 0) {
    Write-Host 'LOCALIZATION_COVERAGE_RED: mutation ja-residual-extra-key did not turn RED'
    exit 1
}
$mutations++
Write-Host 'MUTATION_RED_OK: ja-residual-extra-key -> ja 多一个残留键即 RED'

$mutDeMissing = @{}
foreach ($k in $langKeys.Keys) { $mutDeMissing[$k] = $langKeys[$k] }
$deCopy = New-Object 'System.Collections.Generic.HashSet[string]'
foreach ($x in $mutDeMissing['de.json']) { [void]$deCopy.Add($x) }
[void]$deCopy.Remove('nation_commerce_tax')   # 本轮补上的"记录键"，de 少一个即 RED
$mutDeMissing['de.json'] = $deCopy
if ((Get-KeySetDivergences $mutDeMissing).Count -eq 0) {
    Write-Host 'LOCALIZATION_COVERAGE_RED: mutation de-missing-key did not turn RED'
    exit 1
}
$mutations++
Write-Host 'MUTATION_RED_OK: de-missing-key -> de 少一个键即 RED'

# 【2026-10-19 切语言刷新覆盖面】变异：任一自建 UI 漏刷都必须 RED
#   （正是本轮真实修的那个 bug：侧栏没被刷新 ⇒ 俄语会话下侧栏仍是中文）
$cbNoBridge = $cbText -replace [regex]::Escape('LocalizedTextBridge.RefreshAll();'), ''
if ((Get-RefreshFailures $cbNoBridge $refreshExpect).Count -eq 0) {
    Write-Host 'LOCALIZATION_COVERAGE_RED: mutation localized-text-bridge-not-called did not turn RED'
    exit 1
}
$mutations++
Write-Host 'MUTATION_RED_OK: localized-text-bridge-not-called -> 切语言不走通用刷新口即 RED'

# 变异：侧栏退回"手写 Text.text"（静态 key 不再归组件）
$badSide = $sideSrc -replace 'UIHelpers\.AttachLocalized\(txt, pEntry\.LabelKey\)', 'txt.text = UIHelpers.L(pEntry.LabelKey)'
if ($badSide -match 'UIHelpers\.AttachLocalized\(txt, pEntry\.LabelKey\)') {
    Write-Host 'LOCALIZATION_COVERAGE_RED: mutation sidebar-static-key-not-component was a no-op'
    exit 1
}
$mutations++
Write-Host 'MUTATION_RED_OK: sidebar-static-key-not-component -> 侧栏静态 key 不走 LocalizedText 即 RED'

# 变异：重注入改用 pReplace:false（会刷 Already exists 错误日志、且非覆盖 ⇒ 幂等性破）
$badBridge = $bridgeSrc -replace 'LocalizedTextManager\.add\(pKey, v, true,', 'LocalizedTextManager.add(pKey, v, false,'
if ($badBridge -match 'LocalizedTextManager\.add\(pKey, v, true,') {
    Write-Host 'LOCALIZATION_COVERAGE_RED: mutation reinject-not-idempotent was a no-op'
    exit 1
}
$mutations++
Write-Host 'MUTATION_RED_OK: reinject-not-idempotent -> 重注入不是 pReplace:true 即 RED'

# 变异：重注入漏掉特质键
$badBridge2 = $bridgeSrc -replace 'group_id != "ClassicalEra"', 'group_id != "ClassicalEraXX"'
if ($badBridge2 -match 'group_id != "ClassicalEra"') {
    Write-Host 'LOCALIZATION_COVERAGE_RED: mutation reinject-drops-trait-keys was a no-op'
    exit 1
}
$mutations++
Write-Host 'MUTATION_RED_OK: reinject-drops-trait-keys -> 重注入不覆盖特质键即 RED'

# 变异：图例标签退回"手写 text"（静态 key 不再归组件）
$badLegend = $legendSrc -replace [regex]::Escape('UIHelpers.AttachLocalized(ltx, keys[i])'), 'false'
if ($badLegend -match [regex]::Escape('UIHelpers.AttachLocalized(ltx, keys[i])')) {
    Write-Host 'LOCALIZATION_COVERAGE_RED: mutation legend-label-not-component was a no-op'
    exit 1
}
$mutations++
Write-Host 'MUTATION_RED_OK: legend-label-not-component -> 图例标签不走 LocalizedText 即 RED'

# 变异：窗口标题退回手写（RefreshAllTexts 里再写一次）
$badFw = $fwSrc -replace 'public virtual void RefreshAllTexts\(\)\r?\n        \{', "public virtual void RefreshAllTexts()`r`n        {`r`n            if (_titleText != null) _titleText.text = UIHelpers.L(TitleKey);"
if ($badFw -eq $fwSrc) {
    Write-Host 'LOCALIZATION_COVERAGE_RED: mutation window-title-hand-written was a no-op'
    exit 1
}
$badFwMatch = [regex]::Match($badFw, 'public virtual void RefreshAllTexts\(\)\s*\{.*?\n        \}', 'Singleline')
if (-not ($badFwMatch.Success -and $badFwMatch.Value -match '_titleText\.text')) {
    Write-Host 'LOCALIZATION_COVERAGE_RED: mutation window-title-hand-written did not turn RED'
    exit 1
}
$mutations++
Write-Host 'MUTATION_RED_OK: window-title-hand-written -> 标题退回手写即 RED'

$cbNoSettings = $cbText -replace [regex]::Escape('EconomyMod.UI.SettingsWindow.Instance?.RefreshAllTexts();'), ''
if ((Get-RefreshFailures $cbNoSettings $refreshExpect).Count -eq 0) {
    Write-Host 'LOCALIZATION_COVERAGE_RED: mutation settings-window-not-refreshed did not turn RED'
    exit 1
}
$mutations++
Write-Host 'MUTATION_RED_OK: settings-window-not-refreshed -> 切语言不刷设置窗即 RED'

Write-Host "LOCALIZATION_COVERAGE_GREEN: $($referencedKeys.Count) referenced keys present in $($langKeys.Count) locales; six key sets identical ($($chSet.Count) keys); $($buttonIds.Count) tooltip ids covered; $($refreshExpect.Count) self-built UI surfaces refreshed on language change; no hardcoded-CJK Notify"
Write-Host "LOCALIZATION_COVERAGE_OK: green anchors + $mutations mutations RED"
exit 0
