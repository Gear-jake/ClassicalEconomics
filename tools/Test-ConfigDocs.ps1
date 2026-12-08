param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 【设置面契约】2026-10-16 立规 → 2026-12-08 用户改口后重写
#
# 【2026-12-08 用户要求（原话）】「我说的模组设置不是这个自己做的设置，是 nml 带的模组设置，你把所有设置
# 都并入到 nml 的里面去，还有，经济的各种泡沫多少，时期多长等等旧版本的设置内容也做入 nml 模组设置里的高级设置」。
# 于是旧规「设置面 ≤ 10 项、多一个即 RED」作废，改成**分组契约 + 逐键五处齐备**：
#   1. 只许两个分组：economy_general（一级门面，≤ 12 项）与 economy_advanced（高级设置，不限项数）；
#      分组 id 即界面上的分组标题本地化键（NML 侧 title.text = LM.Get(groupId)）；
#   2. 每个暴露键必须**五处齐备**：json 项（类型/回调名）+ UnrestConfig 字段（从回调体解析出来的那个）+ 
#      AllConfigIds + 有界解析（case 或 TryGetValue）+ 回调方法 + 六语言（键与描述）+ 两个 README 提到该键；
#   3. **内部调参不许被删**：UnrestConfig 字段总数仍然 ≥ 142（只是不再出现在设置界面）。
#      2026-11-12 Wave1：国债/皇店整块移除后，9 个专属字段（NationDebt*/RoyalVenture*）按 D6 决策
#      一并删掉，阈值随之从 150 校准到 142 —— 这是**有意的功能性删除**，不是调参被误删。
#
# 含变异自证。
# ─────────────────────────────────────────────────────────────────────────────

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)
$Q = [char]34

function Read-T([string]$rel) {
    $p = Join-Path $Root $rel
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { return $null }
    return [System.IO.File]::ReadAllText($p, $utf8)
}

$jsonText = Read-T 'default_config.json'
$unrest   = Read-T 'Models\UnrestConfig.cs'
$cb       = Read-T 'Services\ConfigCallbacks.cs'
$readme   = Read-T 'README.md'
$readmeEn = Read-T 'README_en.md'
foreach ($pair in @(@('default_config.json', $jsonText), @('Models\UnrestConfig.cs', $unrest), @('Services\ConfigCallbacks.cs', $cb))) {
    if ([string]::IsNullOrWhiteSpace($pair[1])) { Write-Host "CONFIG_DOCS_RED: missing $($pair[0])"; exit 1 }
}

$langs = @{}
foreach ($loc in @('ch.json', 'en.json', 'zh_tw.json', 'ru.json', 'de.json', 'ja.json')) {
    $langs[$loc] = [System.IO.File]::ReadAllText((Join-Path $Root "Locales\$loc"), $utf8)
}

# 暴露集（唯一真源 = default_config.json 本身）
#
# 【2026-12-08 · 用户要求「把所有设置都并入 NML 模组设置」】
# 旧版这里是一张 12 行硬编码表，外加「设置面 ≤ 10/12 项」的硬上限。用户已明确改口：
#   「我说的模组设置不是这个自己做的设置，是 nml 带的模组设置，你把所有设置都并入到 nml 的里面去，
#     还有，经济的各种泡沫多少，时期多长等等旧版本的设置内容也做入 nml 模组设置里的高级设置」。
# 因此上限改成**分组契约**：
#   · economy_general  = 一级门面（日常只需要这几个）≤ $GeneralMaxItems 项；
#   · economy_advanced = 高级设置（"平时不该碰"的全部可调项）不限项数。
# 逐键的 Type / 回调名从 json 现读；"回调是否真的写进 UnrestConfig 字段"由 Get-Violation
# 从**回调体**里解析（见第 2 节），所以新增一个键仍然只需要"五处齐备"，不用再回头改本表。
$GeneralGroup = 'economy_general'
$AdvancedGroup = 'economy_advanced'
$GeneralMaxItems = 12

$Exposed = @()
$cfgSeed = $null
try {
    $cfgSeed = $jsonText | ConvertFrom-Json
    foreach ($gname in @($AdvancedGroup, $GeneralGroup)) {
        $prop = $cfgSeed.PSObject.Properties | Where-Object { $_.Name -eq $gname } | Select-Object -First 1
        if ($null -eq $prop) { continue }
        foreach ($it in @($prop.Value)) {
            if ($null -ne $it.Id) {
                $Exposed += @{ Id = $it.Id; Type = $it.Type; Callback = (($it.Callback -split ':')[-1]) }
            }
        }
    }
} catch { }

function Get-Violation {
    param([string]$Json, [string]$Unrest, [string]$Cb, [string]$Readme, [string]$ReadmeEn, [hashtable]$Langs, [object[]]$Exposed)

    if ([string]::IsNullOrWhiteSpace($Json)) { return 'missing-file: default_config.json' }
    try { $cfg = $Json | ConvertFrom-Json } catch { return "config-invalid-json: $($_.Exception.Message)" }
    $items = @()
    foreach ($prop in $cfg.PSObject.Properties) { foreach ($it in @($prop.Value)) { if ($null -ne $it.Id) { $items += $it } } }
    if ($items.Count -eq 0) { return 'config-has-no-items' }

    # ── 1) 分组契约（取代旧的「设置面 ≤ 10/12 项」硬上限）──
    #   economy_general  = 一级门面，≤ $GeneralMaxItems 项；
    #   economy_advanced = 高级设置，不限项数（"平时不该碰"的全部可调项都在这里）。
    # 分组 id 同时是 NML 配置窗口里的**分组标题本地化键**（已按 NeoModLoader.dll 1.2.1.1 逆向确认：
    # ModConfigGrid.Setup 做的是 title.text = LM.Get(groupId)），所以只许这两组、且必须和代码里的常量一致。
    $groupNames = @($cfg.PSObject.Properties | ForEach-Object { $_.Name })
    if ($groupNames -notcontains $GeneralGroup) { return "group-missing: $GeneralGroup" }
    if ($groupNames -notcontains $AdvancedGroup) { return "group-missing: $AdvancedGroup" }
    foreach ($gname in $groupNames) {
        if (($gname -ne $GeneralGroup) -and ($gname -ne $AdvancedGroup)) { return "group-not-allowed: $gname" }
    }
    $generalItems  = @($cfg.PSObject.Properties[$GeneralGroup].Value  | Where-Object { $null -ne $_.Id })
    $advancedItems = @($cfg.PSObject.Properties[$AdvancedGroup].Value | Where-Object { $null -ne $_.Id })
    if ($generalItems.Count -gt $GeneralMaxItems) { return "general-group-too-big: $($generalItems.Count) items (max $GeneralMaxItems)" }
    if ($advancedItems.Count -lt 1) { return 'advanced-group-empty' }
    $dupIds = @($items | Group-Object Id | Where-Object { $_.Count -gt 1 })
    if ($dupIds.Count -gt 0) { return "config-duplicate-id: $($dupIds[0].Name)" }

    if (-not [regex]::IsMatch($Cb, 'AllConfigIds\s*=\s*\{[\s\S]*?\};')) { return 'allConfigIds-block-missing' }
    $idsBlock = [regex]::Match($Cb, 'AllConfigIds\s*=\s*\{[\s\S]*?\};').Value
    $allIds = @([regex]::Matches($idsBlock, '"([a-z0-9_]+)"') | ForEach-Object { $_.Groups[1].Value })
    if ($allIds.Count -ne $items.Count) { return "allConfigIds-count-mismatch: $($allIds.Count) ids vs $($items.Count) config items" }

    # ── 2) 每个暴露键五处齐备 ──
    foreach ($e in $Exposed) {
        $item = @($items | Where-Object { $_.Id -eq $e.Id })
        if ($item.Count -ne 1) { return "config-missing-or-duplicated: $($e.Id)" }
        if ($item[0].Type -ne $e.Type) { return "config-wrong-type: $($e.Id) must be $($e.Type)" }
        if ($item[0].Callback -ne ('EconomyConfigCallbacks:' + $e.Callback)) { return "config-wrong-callback: $($e.Id)" }

        if ($allIds -notcontains $e.Id) { return "allConfigIds-missing: $($e.Id)" }
        if (-not ($Cb.Contains('case "' + $e.Id + '"') -or $Cb.Contains('TryGetValue("' + $e.Id + '"'))) { return "sync-parse-missing: $($e.Id)" }

        # 回调方法必须存在，且**回调体**里真的写了 UnrestConfig 的字段（该字段还得在 UnrestConfig 里声明）
        $decl = [regex]::Match($Cb, 'public\s+static\s+void\s+' + [regex]::Escape($e.Callback) + '\s*\([^)]*\)\s*\{([\s\S]*?)\n        \}')
        if ($decl.Length -eq 0) { return "callback-method-missing: $($e.Callback)" }
        $body = $decl.Groups[1].Value
        $fields = @()
        foreach ($f in [regex]::Matches($body, 'UnrestConfig\.Instance\.([A-Za-z_][A-Za-z0-9_]*)')) { $fields += $f.Groups[1].Value }
        foreach ($al in [regex]::Matches($body, 'var\s+([A-Za-z_][A-Za-z0-9_]*)\s*=\s*UnrestConfig\.Instance\s*;')) {
            foreach ($f in [regex]::Matches($body, [regex]::Escape($al.Groups[1].Value) + '\.([A-Za-z_][A-Za-z0-9_]*)')) { $fields += $f.Groups[1].Value }
        }
        $fields = @($fields | Sort-Object -Unique)
        if ($fields.Count -eq 0) { return "callback-writes-nothing: $($e.Callback)" }
        foreach ($fname in $fields) {
            if (-not [regex]::IsMatch($Unrest, 'public\s+(bool|float|int|string)\s+' + [regex]::Escape($fname) + '\s*=')) {
                return "unrest-field-missing: $fname (callback $($e.Callback))"
            }
        }
        foreach ($loc in ($Langs.Keys | Sort-Object)) {
            $text = $Langs[$loc]
            if (-not $text.Contains($Q + $e.Id + $Q)) { return "locale-missing-key: $loc -> $($e.Id)" }
            if (-not $text.Contains($Q + $e.Id + ' Description' + $Q)) { return "locale-missing-description: $loc -> $($e.Id)" }
        }
        foreach ($rm in @(@('README.md', $Readme), @('README_en.md', $ReadmeEn))) {
            if (-not [string]::IsNullOrWhiteSpace($rm[1])) {
                if (-not $rm[1].Contains('`' + $e.Id + '`')) { return "readme-missing-key: $($rm[0]) -> $($e.Id)" }
            }
        }
    }

    # ── 3) 内部调参不许被删（只是不再暴露）──
    $fieldCount = ([regex]::Matches($Unrest, '(?m)^\s+public\s+(bool|float|int|string)\s+[A-Za-z]')).Count
    if ($fieldCount -lt 142) { return "internal-knobs-lost: UnrestConfig has only $fieldCount fields (want >= 142)" }

    # ── 4) 两个预设必须真的成组下发 ──
    if (-not $Cb.Contains('public static void ApplyPacePreset(')) { return 'pace-preset-apply-missing' }
    if (-not $Cb.Contains('public static void ApplyDifficultyPreset(')) { return 'difficulty-preset-apply-missing' }
    if (-not [regex]::IsMatch($Cb, 'ApplyPacePreset\(u, ParseInt\(ppv\.TextVal')) { return 'pace-preset-not-applied-on-sync' }
    if (-not [regex]::IsMatch($Cb, 'ApplyDifficultyPreset\(u, ParseInt\(dpv\.TextVal')) { return 'difficulty-preset-not-applied-on-sync' }

    # ── 5) 【2026-10-19 用户要求】ui_scale 上限 1.6 → 3.0（下限仍 0.8）：两处解析钳制 + 六语描述数值 ──
    if ($Cb -notmatch 'case "ui_scale": u\.UiScale = ParseFloat\(v\.TextVal, u\.UiScale, 0\.8f, 3\.0f\);') { return 'ui-scale-sync-cap-must-be-3.0' }
    if ($Cb -notmatch 'UnrestConfig\.Instance\.UiScale = ParseFloat\(pValue, UnrestConfig\.Instance\.UiScale, 0\.8f, 3\.0f\);') { return 'ui-scale-callback-cap-must-be-3.0' }
    foreach ($loc in ($Langs.Keys | Sort-Object)) {
        if ($Langs[$loc] -notmatch '"ui_scale Description"\s*:\s*"[^"]*0\.8\s*[~\-–]\s*3\.0') { return "locale-ui-scale-range-must-say-3.0: $loc" }
    }

    return ''
}

$violation = Get-Violation $jsonText $unrest $cb $readme $readmeEn $langs $Exposed
if ($violation -ne '') { Write-Host "CONFIG_DOCS_RED: $violation"; exit 1 }
$nGen = 0
$nAdv = 0
if ($null -ne $cfgSeed) {
    $pGen = $cfgSeed.PSObject.Properties | Where-Object { $_.Name -eq $GeneralGroup } | Select-Object -First 1
    $pAdv = $cfgSeed.PSObject.Properties | Where-Object { $_.Name -eq $AdvancedGroup } | Select-Object -First 1
    if ($null -ne $pGen) { $nGen = @($pGen.Value | Where-Object { $null -ne $_.Id }).Count }
    if ($null -ne $pAdv) { $nAdv = @($pAdv.Value | Where-Object { $null -ne $_.Id }).Count }
}
Write-Host ("CONFIG_DOCS_GREEN: 两分组契约成立（economy_general {0} 项 / economy_advanced {1} 项，json 与 AllConfigIds 一致，无重复 Id），逐键五处齐备，内部调参仍在，两个预设成组下发" -f $nGen, $nAdv)

$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$Json, [string]$Unrest, [string]$Cb, [string]$Readme, [string]$ReadmeEn, [hashtable]$Langs)
    $v = Get-Violation $Json $Unrest $Cb $Readme $ReadmeEn $Langs $Exposed
    if ($v -eq '') {
        Write-Host "CONFIG_DOCS_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

$langCopy = @{}
foreach ($k in $langs.Keys) { $langCopy[$k] = $langs[$k] }

$dupJson = [regex]::Replace($jsonText, '(\{[^{}]*"Id":\s*"log_worldlog"[^{}]*\})', '$1,' + "`n        " + '$1', 1)
Test-Mutation 'eleventh-setting-added'   $dupJson $unrest $cb $readme $readmeEn $langs
Test-Mutation 'setting-id-renamed'       ($jsonText -replace '"Id":\s*"pace_preset"', '"Id":  "pace_preset_x"') $unrest $cb $readme $readmeEn $langs
$langNoPace = @{}
foreach ($k in $langs.Keys) { $langNoPace[$k] = $langs[$k] }
$langNoPace['ch.json'] = ($langs['ch.json'] -replace '"pace_preset"\s*:', '"pace_preset_gone":')
Test-Mutation 'locale-key-removed' $jsonText $unrest $cb $readme $readmeEn $langNoPace
Test-Mutation 'field-removed'            $jsonText ($unrest -replace 'public int PacePreset = 1;', '') $cb $readme $readmeEn $langs
Test-Mutation 'parse-removed'            $jsonText $unrest ($cb -replace 'TryGetValue\("pace_preset"', 'TryGetValue("pace_preset_x"') $readme $readmeEn $langs
Test-Mutation 'preset-not-applied'       $jsonText $unrest ($cb -replace 'ApplyPacePreset\(u, ParseInt\(ppv\.TextVal', 'Noop(u, ParseInt(ppv.TextVal') $readme $readmeEn $langs
Test-Mutation 'readme-mention-removed'   $jsonText $unrest $cb ($readme -replace '`pace_preset`', 'pace_preset') $readmeEn $langs

# ── 【task-6】ui_scale 上限 3.0：把任何一处改回 1.6 都要变红 ──
Test-Mutation 'ui-scale-sync-cap-reverted'     $jsonText $unrest ($cb -replace 'ParseFloat\(v\.TextVal, u\.UiScale, 0\.8f, 3\.0f\)', 'ParseFloat(v.TextVal, u.UiScale, 0.8f, 1.6f)') $readme $readmeEn $langs
Test-Mutation 'ui-scale-callback-cap-reverted' $jsonText $unrest ($cb -replace 'ParseFloat\(pValue, UnrestConfig\.Instance\.UiScale, 0\.8f, 3\.0f\)', 'ParseFloat(pValue, UnrestConfig.Instance.UiScale, 0.8f, 1.6f)') $readme $readmeEn $langs
$langOldRange = @{}
foreach ($k in $langs.Keys) { $langOldRange[$k] = $langs[$k] }
$langOldRange['en.json'] = ($langs['en.json'] -replace '\(0\.8-3\.0, default 1\.2\)', '(0.8-1.6, default 1.2)')
Test-Mutation 'locale-range-not-updated'       $jsonText $unrest $cb $readme $readmeEn $langOldRange

Write-Host ("CONFIG_DOCS_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0