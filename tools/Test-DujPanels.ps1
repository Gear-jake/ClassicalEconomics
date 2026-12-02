param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 门禁：B1 —— 把外交大修的政治数据接到**我们自己的两个面板**上
#   · 王国侧栏：政体 / 天命+伤害 / 宗主或附庸数 / 国库
#   · 城市面板：城市归心 / 去年上缴
#
# 用户口径（2026-10-26）：「看一个国家的政治体检不用再开它的国库窗口」。
# 纪律：
#   1. 只在 S2（DujActive）出；S0/S1 一个像素都不变；
#   2. 数据**只走 DujMetrics**（反射层），不直连第三方类型、不写它的存档键；
#   3. 每行独立 fail-soft：读不到就跳过那一行，不 throw、不整块消失；
#   4. 六语键齐全。
# 教训：改过 .ps1 后必须跑 tools\Fix-Ps1Bom.ps1。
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

$kit = Read-T 'UI\CityPanelKit.cs'
$ksp = Read-T 'UI\KingdomSidePanel.cs'
$csp = Read-T 'UI\CitySidePanel.cs'
$langs = @{}
foreach ($lf in @('ch.json', 'zh_tw.json', 'en.json', 'ja.json', 'ru.json', 'de.json')) { $langs[$lf] = Read-T ('Locales\' + $lf) }

foreach ($pair in @(@('UI\CityPanelKit.cs', $kit), @('UI\KingdomSidePanel.cs', $ksp), @('UI\CitySidePanel.cs', $csp))) {
    if ([string]::IsNullOrWhiteSpace($pair[1])) { Write-Host "DUJ_PANELS_RED: missing $($pair[0])"; exit 1 }
}

$RequiredKeys = @(
    'duj_panel_hdr', 'duj_gov', 'duj_gov_monarchy', 'duj_gov_republic', 'duj_mandate',
    'duj_overlord', 'duj_vassals', 'duj_treasury', 'duj_loyalty', 'duj_last_tax'
)

function Get-Violation {
    param([string]$Kit, [string]$Ksp, [string]$Csp, [hashtable]$Langs)

    $kx = Strip-Comments $Kit

    # 1) 王国侧栏段：必须走能力门面 Capabilities（它内部只转发 DujMetrics 的反射口）
    if ($kx -notmatch 'internal static void BuildDujPolitics\(long pKingdomId, PanelText into\)') { return 'kingdom-politics-block-missing' }
    if ($kx -notmatch 'if \(!Core\.Compat\.CompatMode\.DujActive\) return;') { return 'panels-must-be-gated-on-DujActive' }
    # 【2026-12-01 换锚点】调用点已从 DujMetrics.TryXxx 上移到能力门面 Capabilities.TryXxx（门面内部仍只调 DujMetrics，
    # 且不直连第三方类型）。契约不变：数据只走反射层、不直连第三方、不写它的存档键。
    if ($kx -notmatch 'Core\.Compat\.Capabilities\.Government\.TryForm\(k, out form, out republic\)') { return 'government-must-come-from-DujMetrics' }
    if ($kx -notmatch 'Core\.Compat\.Capabilities\.Government\.TryCycle\(k, out phase, out mandate, out damage\)') { return 'mandate-must-come-from-DujMetrics' }
    if ($kx -notmatch 'Core\.Compat\.Capabilities\.Vassal\.TryOf\(k, out lord, out hasVassals, out root\)') { return 'overlord-must-come-from-DujMetrics' }
    if ($kx -notmatch 'Core\.Compat\.Capabilities\.Vassal\.TryCount\(k, out count\)') { return 'vassal-count-must-come-from-DujMetrics' }
    if ($kx -notmatch 'Core\.Compat\.Capabilities\.Treasury\.TryKingdomDuj\(k, out treasury\)') { return 'treasury-must-come-from-DujMetrics' }

    # 2) 城市段：归心 + 去年上缴
    if ($kx -notmatch 'internal static void BuildDujCity\(City pCity, PanelText into\)') { return 'city-block-missing' }
    if ($kx -notmatch 'Core\.Compat\.Capabilities\.Loyalty\.TryCity\(pCity, out loyalty\)') { return 'city-loyalty-must-come-from-DujMetrics' }
    if ($kx -notmatch 'Core\.Compat\.Capabilities\.CityLedger\.TryLastYearTax\(pCity, out lastTax\)') { return 'city-tax-must-come-from-DujMetrics' }

    # 3) 两个面板都必须真的调用
    if ($ksp -notmatch 'CityPanelKit\.BuildDujPolitics\(kid, _panelText\);') { return 'kingdom-panel-must-call-the-politics-block' }
    if ($csp -notmatch 'CityPanelKit\.BuildDujCity\(city, _panelText\);') { return 'city-panel-must-call-the-city-block' }

    # 4) 不许碰第三方 / 不许写它的数据
    $all = $kx + (Strip-Comments $Ksp) + (Strip-Comments $Csp)
    if ($all -match 'DiplomacyOverhaul\.') { return 'panels-must-not-touch-third-party-types' }
    if ($all -match 'Assembly\s*\.\s*Load\s*\(') { return 'panels-must-not-load-assemblies' }
    if ($kx -match '\.data\.set\(') { return 'panels-must-not-write-kingdom-data' }
    if ($kx -match '\bthrow\b') { return 'panels-must-not-throw' }
    if ($kx -match 'vd_') { return 'panels-must-not-hardcode-third-party-keys' }

    # 5) 六语键
    foreach ($lf in $Langs.Keys) {
        $body = $Langs[$lf]
        foreach ($k in $RequiredKeys) {
            if ($body -notmatch ('"' + [regex]::Escape($k) + '"\s*:')) { return ("locale-duj-panels-missing:$lf/$k") }
        }
    }
    return ''
}

$v = Get-Violation $kit $ksp $csp $langs
if ($v -ne '') { Write-Host "DUJ_PANELS_RED: $v"; exit 1 }
Write-Host 'DUJ_PANELS_GREEN: 王国侧栏政治体检（政体/天命+伤害/宗主或附庸数/国库）+ 城市面板（归心/去年上缴）+ 只在 DujActive 出 + 全部只走 DujMetrics + 每行 fail-soft + 不碰第三方类型不写它的存档键 + 六语 10 键'

$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$Kit2, [string]$Ksp2, [string]$Csp2, [hashtable]$Langs2 = $null)
    if ([string]::IsNullOrEmpty($Kit2)) { $Kit2 = $kit }
    if ([string]::IsNullOrEmpty($Ksp2)) { $Ksp2 = $ksp }
    if ([string]::IsNullOrEmpty($Csp2)) { $Csp2 = $csp }
    if ($null -eq $Langs2) { $Langs2 = $langs }
    $vv = Get-Violation $Kit2 $Ksp2 $Csp2 $Langs2
    if ($vv -eq '') { Write-Host "DUJ_PANELS_RED: mutation '$Name' did not turn RED (gate not sensitive)"; exit 1 }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $vv"
}

Test-Mutation -Name 'kingdom-block-dropped' -Kit2 ($kit.Replace('internal static void BuildDujPolitics(long pKingdomId, PanelText into)', 'internal static void BuildDujPoliticsGone(long pKingdomId, PanelText into)'))
Test-Mutation -Name 'gate-dropped' -Kit2 ($kit.Replace('if (!Core.Compat.CompatMode.DujActive) return;', ''))
Test-Mutation -Name 'government-bypassed' -Kit2 ($kit.Replace('Core.Compat.Capabilities.Government.TryForm(k, out form, out republic)', 'false'))
Test-Mutation -Name 'mandate-bypassed' -Kit2 ($kit.Replace('Core.Compat.Capabilities.Government.TryCycle(k, out phase, out mandate, out damage)', 'false'))
Test-Mutation -Name 'overlord-bypassed' -Kit2 ($kit.Replace('Core.Compat.Capabilities.Vassal.TryOf(k, out lord, out hasVassals, out root)', 'false'))
Test-Mutation -Name 'vassal-count-bypassed' -Kit2 ($kit.Replace('Core.Compat.Capabilities.Vassal.TryCount(k, out count)', 'false'))
Test-Mutation -Name 'treasury-bypassed' -Kit2 ($kit.Replace('Core.Compat.Capabilities.Treasury.TryKingdomDuj(k, out treasury)', 'false'))
Test-Mutation -Name 'city-block-dropped' -Kit2 ($kit.Replace('internal static void BuildDujCity(City pCity, PanelText into)', 'internal static void BuildDujCityGone(City pCity, PanelText into)'))
Test-Mutation -Name 'city-loyalty-bypassed' -Kit2 ($kit.Replace('Core.Compat.Capabilities.Loyalty.TryCity(pCity, out loyalty)', 'false'))
Test-Mutation -Name 'city-tax-bypassed' -Kit2 ($kit.Replace('Core.Compat.Capabilities.CityLedger.TryLastYearTax(pCity, out lastTax)', 'false'))
Test-Mutation -Name 'kingdom-panel-not-wired' -Ksp2 ($ksp.Replace('CityPanelKit.BuildDujPolitics(kid, _panelText);', ''))
Test-Mutation -Name 'city-panel-not-wired' -Csp2 ($csp.Replace('CityPanelKit.BuildDujCity(city, _panelText);', ''))
Test-Mutation -Name 'third-party-type-referenced' -Kit2 ($kit.Replace('internal static void BuildDujPolitics(long pKingdomId, PanelText into)', 'internal static void BuildDujPolitics(long pKingdomId, PanelText into)' + [string][char]10 + '        { DiplomacyOverhaul.Treasury.Get(null); }' + [string][char]10 + '        internal static void BuildDujPoliticsGone(long pKingdomId, PanelText into)'))
Test-Mutation -Name 'writes-kingdom-data' -Kit2 ($kit.Replace('internal static void BuildDujCity(City pCity, PanelText into)', 'internal static void Bad(Kingdom k) { k.data.set("x", 1); }' + [string][char]10 + '        internal static void BuildDujCity(City pCity, PanelText into)'))
$noKey = @{}
foreach ($lf in $langs.Keys) { $noKey[$lf] = ($langs[$lf] -replace '"duj_loyalty"\s*:[^\r\n]*', '') }
Test-Mutation -Name 'locale-key-dropped' -Langs2 $noKey

Write-Host ("DUJ_PANELS_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
