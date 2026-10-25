param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 门禁：法典页 S2 —— 「外交大修在场时，法典页整页换成它的政策并可调」
#
# 用户口径（2026-10-25）：「法典按照外交大修的法律显示可调节的东西」
#                        「帝盒和外交大修冲突，只考虑有外交大修的情况」
#
# 本门禁锁 6 件事：
#   1. `BuildLawPage` 必须在 `DujActive` 时**先**转去 S2 页，且转接点在原有内容之前；
#   2. S2 页必须走 `DujMetrics`（反射、fail-soft），不许直接写 `kingdom.data`；
#   3. 改档只能走 `TryEnact`（= 它官方 Parliament.Enact(player bill)），并当场重建页面；
#   4. 锁定只能走 `TrySetLocked`；
#   5. 政策名/档位名必须走 `DujText`（它自己的六语键），不许直接 `UIHelpers.L`；
#   6. 反射失败必须降级成一行 `cabinet_law_duj_na`，不许整页消失；军事页签在它军改关掉时不出现。
#
# 教训：改过 .ps1 后必须跑 tools\Fix-Ps1Bom.ps1，否则中文注释会吞掉后续断言。
# ─────────────────────────────────────────────────────────────────────────────

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false, $true)

function Read-T([string]$rel) {
    $p = Join-Path $Root $rel
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { return $null }
    return [System.IO.File]::ReadAllText($p, $utf8)
}

function Strip-Comments([string]$s) {
    if ([string]::IsNullOrEmpty($s)) { return '' }
    $t = [regex]::Replace($s, '(?s)/\*.*?\*/', '')
    $t = [regex]::Replace($t, '(?m)//.*$', '')
    return $t
}

$pages = Read-T 'UI\CabinetWindow.Pages.cs'
$duj = Read-T 'UI\CabinetWindow.DujLaw.cs'
$langs = @{}
foreach ($lf in @('ch.json', 'zh_tw.json', 'en.json', 'ja.json', 'ru.json', 'de.json')) { $langs[$lf] = Read-T ('Locales\' + $lf) }

foreach ($pair in @(@('UI\CabinetWindow.Pages.cs', $pages), @('UI\CabinetWindow.DujLaw.cs', $duj))) {
    if ([string]::IsNullOrWhiteSpace($pair[1])) { Write-Host "DUJ_LAW_RED: missing $($pair[0])"; exit 1 }
}

$RequiredKeys = @(
    'cabinet_law_duj_title', 'cabinet_law_duj_parl_on', 'cabinet_law_duj_parl_off',
    'cabinet_law_duj_head', 'cabinet_law_duj_na',
    'cabinet_law_duj_tab_0', 'cabinet_law_duj_tab_1', 'cabinet_law_duj_tab_2',
    'cabinet_law_duj_lock', 'cabinet_law_duj_unlock',
    'cabinet_law_duj_treasury', 'cabinet_law_duj_cycle'
)

function Get-Violation {
    param([string]$Pages, [string]$Duj, [hashtable]$Langs)

    $px = Strip-Comments $Pages
    $dx = Strip-Comments $Duj

    # ── 1) 转接点：DujActive 时必须先去 S2 页，且在原有「法典 · 国名」之前 ──
    $iGate = $px.IndexOf('if (Core.Compat.CompatMode.DujActive) { BuildDujLawPage(kingdom); return; }')
    $iOld = $px.IndexOf('cabinet_law_nation')
    if ($iGate -lt 0) { return 'law-page-must-switch-to-duj-when-active' }
    if ($iOld -lt 0) { return 'law-page-lost-its-own-header' }
    if ($iGate -gt $iOld) { return 'duj-branch-must-come-before-the-own-law-content' }

    # ── 2) 数据必须来自 DujMetrics ──
    if ($dx -notmatch 'Core\.Compat\.DujMetrics\.TryPolicies\(pKingdom, _dujRows, out error\)') { return 'duj-page-must-read-policies-through-DujMetrics' }
    if ($dx -notmatch 'Core\.Compat\.DujMetrics\.ParliamentEnabled') { return 'duj-page-must-show-parliament-state' }
    if ($dx -notmatch 'Core\.Compat\.DujMetrics\.MilitaryEnabled') { return 'duj-page-must-hide-military-tab-when-military-off' }
    if ($dx -notmatch 'Core\.Compat\.DujMetrics\.TryParliamentHead') { return 'duj-page-must-show-seats-and-ruling-clan' }

    # ── 3) 改档 / 锁：只许走官方入口，且改完重建页面 ──
    if ($dx -notmatch 'Core\.Compat\.DujMetrics\.TryEnact\(pKingdom, handle, option\)') { return 'duj-page-must-enact-through-TryEnact' }
    if ($dx -notmatch 'Core\.Compat\.DujMetrics\.TrySetLocked\(pKingdom, lockHandle, !locked\)') { return 'duj-page-must-lock-through-TrySetLocked' }
    if (([regex]::Matches($dx, 'DoRefreshNow\(\)')).Count -lt 2) { return 'duj-page-must-rebuild-after-enact-and-lock' }

    # ── 4) 不许自己写存档 / 不许碰它的 data 键 ──
    if ($dx -match '\.data\.set\(') { return 'duj-page-must-not-write-kingdom-data' }
    if ($dx -match 'vd_pol_') { return 'duj-page-must-not-hardcode-policy-ids' }

    # ── 5) 取词必须走 DujText（它自己的六语键） ──
    if ($dx -notmatch 'private static string DujText\(string pKey\)') { return 'duj-page-must-have-DujText' }
    if ($dx -notmatch 'LocalizedTextManager\.stringExists\(pKey\)') { return 'DujText-must-consult-the-game-locale-table' }
    if ($dx -notmatch 'AddLine\(DujText\(pRow\.Id\)') { return 'policy-name-must-use-DujText' }
    if ($dx -notmatch 'DujText\(pRow\.Options\[o\]\)') { return 'policy-option-name-must-use-DujText' }

    # ── 6) fail-soft：反射失败降级成一行，不许整页消失 ──
    if ($dx -notmatch "AddLine\(UIHelpers\.L\(`"cabinet_law_duj_na`"\)") { return 'duj-page-must-degrade-to-one-line' }
    if ($dx -match 'throw ') { return 'duj-page-must-not-throw' }

    # ── 7) 六语键齐全 ──
    foreach ($lf in $Langs.Keys) {
        $body = $Langs[$lf]
        foreach ($k in $RequiredKeys) {
            if ($body -notmatch ('"' + [regex]::Escape($k) + '"\s*:')) { return ("locale-duj-law-missing:$lf/$k") }
        }
    }

    return ''
}

$v = Get-Violation $pages $duj $langs
if ($v -ne '') { Write-Host "DUJ_LAW_RED: $v"; exit 1 }

Write-Host 'DUJ_LAW_GREEN: DujActive 时法典页整页换成外交大修的 12 条政策（按它自己的内政/军事/外交页签分组）+ 议会抬头（议席/执政）+ 国库与天命 + 档位可点（走官方 Parliament.Enact 的 TryEnact，改完当场重建）+ 锁定（TrySetLocked）+ 名字走它自己的六语键（DujText → LocalizedTextManager）+ 反射失败降级成一行 + 军事页签随它军改开关显隐 + 不写存档键不硬编码政策 id + 六语 12 键齐备'

# ───────────────────────────── 变异测试 ─────────────────────────────
$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$Pages2, [string]$Duj2, [hashtable]$Langs2 = $null)
    if ([string]::IsNullOrEmpty($Pages2)) { $Pages2 = $pages }
    if ([string]::IsNullOrEmpty($Duj2)) { $Duj2 = $duj }
    if ($null -eq $Langs2) { $Langs2 = $langs }
    $vv = Get-Violation $Pages2 $Duj2 $Langs2
    if ($vv -eq '') {
        Write-Host "DUJ_LAW_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $vv"
}

Test-Mutation -Name 'switch-dropped' `
    -Pages2 ($pages.Replace('if (Core.Compat.CompatMode.DujActive) { BuildDujLawPage(kingdom); return; }', ''))
Test-Mutation -Name 'switch-after-own-content' `
    -Pages2 ($pages.Replace('if (Core.Compat.CompatMode.DujActive) { BuildDujLawPage(kingdom); return; }', '') + [string][char]10 + 'if (Core.Compat.CompatMode.DujActive) { BuildDujLawPage(kingdom); return; }')
Test-Mutation -Name 'policies-not-through-metrics' `
    -Duj2 ($duj.Replace('Core.Compat.DujMetrics.TryPolicies(pKingdom, _dujRows, out error)', 'TryPolicies(pKingdom, _dujRows, out error)'))
Test-Mutation -Name 'enact-dropped' `
    -Duj2 ($duj.Replace('Core.Compat.DujMetrics.TryEnact(pKingdom, handle, option)', 'false'))
Test-Mutation -Name 'lock-dropped' `
    -Duj2 ($duj.Replace('Core.Compat.DujMetrics.TrySetLocked(pKingdom, lockHandle, !locked)', 'false'))
Test-Mutation -Name 'no-rebuild-after-enact' `
    -Duj2 ($duj.Replace('if (Core.Compat.DujMetrics.TryEnact(pKingdom, handle, option)) DoRefreshNow();', 'Core.Compat.DujMetrics.TryEnact(pKingdom, handle, option);'))
Test-Mutation -Name 'writes-kingdom-data' `
    -Duj2 ($duj.Replace('private static string DujText(string pKey)', 'private static void Bad(Kingdom k) { k.data.set("vd_pol_tax", 1); }' + [string][char]10 + '        private static string DujText(string pKey)'))
Test-Mutation -Name 'policy-name-bypasses-DujText' `
    -Duj2 ($duj.Replace('AddLine(DujText(pRow.Id)', 'AddLine(UIHelpers.L(pRow.Id)'))
Test-Mutation -Name 'DujText-skips-game-locale' `
    -Duj2 ($duj.Replace('if (LocalizedTextManager.stringExists(pKey))', 'if (false)'))
Test-Mutation -Name 'no-fail-soft-line' `
    -Duj2 ($duj.Replace('AddLine(UIHelpers.L("cabinet_law_duj_na"), UIStyles.Warning, 12f);', 'return;'))
Test-Mutation -Name 'military-tab-always-shown' `
    -Duj2 ($duj.Replace('if (tab == 1 && !Core.Compat.DujMetrics.MilitaryEnabled) continue;', ''))
$noKey = @{}
foreach ($lf in $langs.Keys) { $noKey[$lf] = ($langs[$lf] -replace '"cabinet_law_duj_cycle"\s*:[^\r\n]*', '') }
Test-Mutation -Name 'locale-key-dropped' -Langs2 $noKey

Write-Host ("DUJ_LAW_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
