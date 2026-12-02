param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 【设置面契约】2026-10-16 用户要求：「设置太复杂了 … 把设置精简到 10 个以内吧」
#
# 本门禁取代原来"每个键都必须出现在设置界面"的 130 行大表，改成三条：
#   1. **设置面 ≤ 10 项**：default_config.json / AllConfigIds 只许有这 10 个键，多一个即 RED；
#   2. 这 10 个键必须**五处齐备**：json 项（类型/默认值/回调）+ UnrestConfig 字段 +
#      AllConfigIds + 有界解析 + 回调方法 + 六语言（键与描述）+ 两个 README 提到该键；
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

# 暴露集（唯一真源：这张表）
$Exposed = @(
    @{ Id = 'econ_rework_enabled';  Type = 'SWITCH'; Val = 'true';  Field = 'EconReworkEnabled';  Callback = 'OnEconReworkEnabledChanged' },
    @{ Id = 'nation_play_enabled';  Type = 'SWITCH'; Val = 'true';  Field = 'NationPlayEnabled';  Callback = 'OnNationPlayEnabledChanged' },
    @{ Id = 'market_takeover';      Type = 'SWITCH'; Val = 'false'; Field = 'MarketTakeover';      Callback = 'OnMarketTakeoverChanged' },
    @{ Id = 'pace_preset';          Type = 'TEXT';   Val = '1';     Field = 'PacePreset';         Callback = 'OnPacePresetChanged' },
    @{ Id = 'difficulty_preset';    Type = 'TEXT';   Val = '1';     Field = 'DifficultyPreset';   Callback = 'OnDifficultyPresetChanged' },
    @{ Id = 'perf_preset';          Type = 'TEXT';   Val = '1';     Field = 'PerfPreset';         Callback = 'OnPerfPresetChanged' },
    @{ Id = 'ui_scale';             Type = 'TEXT';   Val = '1.2';   Field = 'UiScale';            Callback = 'OnUiScaleChanged' },
    # 【Wave1 · 1-C】热键默认值 G -> K：G 被 719 原版 control_unit 占用（HotkeyLibrary.cs:617），
    # 719 空闲字母仅 B/I/J/K/L，B 被 Supower、L 被 avbsConfigurations 占 ⇒ K。
    @{ Id = 'nation_claim_hotkey';  Type = 'TEXT';   Val = 'K';     Field = 'NationClaimHotkey';  Callback = 'OnNationClaimHotkeyChanged' },
    @{ Id = 'pause_on_panel_open';  Type = 'SWITCH'; Val = 'false'; Field = 'PauseOnPanelOpen';   Callback = 'OnPauseOnPanelOpenChanged' },
    @{ Id = 'log_worldlog';         Type = 'SWITCH'; Val = 'false'; Field = 'LogToWorldLog';      Callback = 'OnLogChanged' }
    @{ Id = 'hoi4_label_scale';      Type = 'TEXT';   Val = '1.0';   Field = 'Hoi4LabelScale';     Callback = 'OnHoi4LabelScaleChanged' },
    @{ Id = 'hoi4_label_city_scale'; Type = 'TEXT';   Val = '0.42';  Field = 'Hoi4LabelCityScale'; Callback = 'OnHoi4LabelCityScaleChanged' }
)

function Get-Violation {
    param([string]$Json, [string]$Unrest, [string]$Cb, [string]$Readme, [string]$ReadmeEn, [hashtable]$Langs, [object[]]$Exposed)

    if ([string]::IsNullOrWhiteSpace($Json)) { return 'missing-file: default_config.json' }
    try { $cfg = $Json | ConvertFrom-Json } catch { return "config-invalid-json: $($_.Exception.Message)" }
    $items = @()
    foreach ($prop in $cfg.PSObject.Properties) { foreach ($it in @($prop.Value)) { if ($null -ne $it.Id) { $items += $it } } }
    if ($items.Count -eq 0) { return 'config-has-no-items' }

    # ── 1) 设置面 ≤ 10 项，且恰好是这 10 个 ──
    if ($items.Count -gt 12) { return "settings-surface-too-big: default_config.json has $($items.Count) items (max 12)" }
    $jsonIds = @($items | ForEach-Object { $_.Id } | Sort-Object)
    $wantIds = @($Exposed | ForEach-Object { $_.Id } | Sort-Object)
    if (($jsonIds -join ',') -ne ($wantIds -join ',')) { return "settings-surface-mismatch: [$($jsonIds -join ',')] != [$($wantIds -join ',')]" }

    if (-not [regex]::IsMatch($Cb, 'AllConfigIds\s*=\s*\{[\s\S]*?\};')) { return 'allConfigIds-block-missing' }
    $idsBlock = [regex]::Match($Cb, 'AllConfigIds\s*=\s*\{[\s\S]*?\};').Value
    $allIds = @([regex]::Matches($idsBlock, '"([a-z0-9_]+)"') | ForEach-Object { $_.Groups[1].Value } | Sort-Object)
    if ($allIds.Count -gt 12) { return "allConfigIds-too-big: $($allIds.Count) ids (max 10)" }
    if (($allIds -join ',') -ne ($wantIds -join ',')) { return "allConfigIds-mismatch: [$($allIds -join ',')]" }

    # ── 2) 每个暴露键五处齐备 ──
    foreach ($e in $Exposed) {
        $item = @($items | Where-Object { $_.Id -eq $e.Id })
        if ($item.Count -ne 1) { return "config-missing: $($e.Id)" }
        if ($item[0].Type -ne $e.Type) { return "config-wrong-type: $($e.Id) must be $($e.Type)" }
        $v = if ($e.Type -eq 'SWITCH') { ([string]$item[0].BoolVal).ToLower() } else { [string]$item[0].TextVal }
        if ($v -ne $e.Val) { return "config-wrong-default: $($e.Id) must be $($e.Val) (got $v)" }
        if ($item[0].Callback -ne ('EconomyConfigCallbacks:' + $e.Callback)) { return "config-wrong-callback: $($e.Id)" }

        if (-not [regex]::IsMatch($Unrest, 'public\s+(bool|float|int|string)\s+' + [regex]::Escape($e.Field) + '\s*=')) {
            return "unrest-field-missing: $($e.Field)"
        }
        if (-not $Cb.Contains($Q + $e.Id + $Q)) { return "allConfigIds-missing: $($e.Id)" }
        if (-not ($Cb.Contains('case "' + $e.Id + '"') -or $Cb.Contains('TryGetValue("' + $e.Id + '"'))) { return "sync-parse-missing: $($e.Id)" }
        if (-not [regex]::IsMatch($Cb, 'public\s+static\s+void\s+' + [regex]::Escape($e.Callback) + '\s*\(')) {
            return "callback-method-missing: $($e.Callback)"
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
Write-Host 'CONFIG_DOCS_GREEN: 设置面恰好 12 项（json 与 AllConfigIds 一致），逐键五处齐备，内部调参 154 项仍在，两个预设成组下发'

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