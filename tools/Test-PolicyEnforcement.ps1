param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 政策执行度（R5.3 · PolicyEnforcement）门禁
#
# 执行度 E = clamp(enforce_min + enforce_control_w × control + enforce_stability_w × stability, min, 1)
#   control   = 本国城市控制力均值（ControlEngine，无城市取控制力下界 0.05）
#   stability = 1 - clamp01(民怨 / pressure_full)（CabinetPressure）
#
# 钉死：
#   1. 开关：总开关 && policy_enforcement_enabled；关掉 ⇒ 恒 1（恒等，不改变任何东西）；
#   2. 公式与钳位，且控制力必须来自 ControlEngine（不许第二份口径）；
#   3. 逐王国 × 年缓存（OfId）+ ClearCache 存在；
#   4. 单一实现：内阁经济线页镜像必须委托 PolicyEnforcement，不许自带一份公式；
#   5. 显示：内阁「经济线」页与王国面板各有一行执行度，读真实 E；六语键齐备。
#
# 【W3-A 2026-11-12】法典（LawEngine）整体删除后：
#   · `Discount(LawMods, E)` / `Mix` / `GetRawMods` / `LawEngine.RunAnnual` 里的 `ClearCache()` 调用
#     全部不复存在 ⇒ 原来锁「插值打折 / GetMods 打折 / 年界清缓存」的三组断言与变异一并删除；
#   · 内阁那一行从**法典页**（cabinet_law_enforcement）搬到**经济线页**（cab_econ_enforce_*），
#     断言与变异同步换锚点，契约（"面板必须显示真实执行度"）不变。
#
# 含变异自证。
# ─────────────────────────────────────────────────────────────────────────────

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)

function Read-T([string]$rel) {
    $p = Join-Path $Root $rel
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { return $null }
    return [System.IO.File]::ReadAllText($p, $utf8)
}

$pe      = Read-T 'Core\Cabinet\PolicyEnforcement.cs'
$mirror  = Read-T 'Core\Cabinet\CabinetEconomy.cs'
$pages   = Read-T 'UI\CabinetWindow.EconomyLinePage.cs'
$kingdom = Read-T 'Core\KingdomWindowIntegration.cs'
foreach ($pair in @(@('Core\Cabinet\PolicyEnforcement.cs', $pe), @('Core\Cabinet\CabinetEconomy.cs', $mirror),
                    @('UI\CabinetWindow.EconomyLinePage.cs', $pages),
                    @('Core\KingdomWindowIntegration.cs', $kingdom))) {
    if ([string]::IsNullOrWhiteSpace($pair[1])) { Write-Host "ENFORCE_RED: missing $($pair[0])"; exit 1 }
}

$locales = @{}
foreach ($lg in @('ch', 'en', 'zh_tw', 'ru', 'de', 'ja')) {
    $locales[$lg] = Read-T "Locales\$lg.json"
    if ([string]::IsNullOrWhiteSpace($locales[$lg])) { Write-Host "ENFORCE_RED: missing locale $lg"; exit 1 }
}

function Get-Violation {
    param([string]$Pe, [string]$Mirror, [string]$Pages, [string]$Kingdom, [hashtable]$Loc)

    # ── 1) 开关 ──
    if ($Pe -notmatch 'return c\.EconReworkEnabled && c\.PolicyEnforcementEnabled;') { return 'must-require-master-and-policy-switch' }
    if ($Pe -notmatch '(?s)internal static float Effective\(float control, int pressure\)\s*\{[^}]*if \(!Enabled\(\)\) return 1f;') {
        return 'disabled-must-mean-identity'
    }

    # ── 2) 公式与钳位 ──
    if ($Pe -notmatch '1f - Clamp01\(pressure / PressureFull\(\)\)') { return 'stability-formula-missing' }
    if ($Pe -notmatch 'float e = min \+ wControl \* Clamp01\(control\) \+ wStab \* Stability\(pressure\);') { return 'E-formula-missing' }
    if ($Pe -notmatch 'if \(e < min\) return min;') { return 'lower-clamp-missing' }
    if ($Pe -notmatch 'if \(e > 1f\) return 1f;') { return 'upper-clamp-missing' }
    if ($Pe -notmatch 'ControlEngine\.ControlOf\(c\)') { return 'control-must-come-from-ControlEngine' }

    # ── 3) 缓存 ──
    if ($Pe -notmatch '_cache\.TryGetValue\(kingdomId, out cached\)') { return 'per-kingdom-cache-missing' }
    if ($Pe -notmatch '_cache\[kingdomId\] = e;') { return 'cache-write-missing' }
    if ($Pe -notmatch '(?s)internal static void ClearCache\(\)') { return 'ClearCache-missing' }

    # ── 4) 单一实现：镜像必须委托，不许自带一份公式 ──
    if ($Mirror -notmatch 'return PolicyEnforcement\.Effective\(control, pressure\);') { return 'mirror-must-delegate-to-the-single-formula' }
    if ($Mirror -notmatch 'return PolicyEnforcement\.AverageControl\(k\);') { return 'mirror-control-must-delegate-too' }
    if ($Mirror -match 'wControl \* Clamp01\(control\)') { return 'duplicate-E-formula-in-mirror' }

    # ── 5) 显示 + 6 语言（W3-A：内阁那一行在经济线页，不在法典页）──
    if ($Pages -notmatch 'cab_econ_enforce_line') { return 'economy-line-page-must-show-enforcement' }
    if ($Pages -notmatch 'PolicyEnforcement\.OfId\(kid\)') { return 'economy-line-page-must-read-the-real-E' }
    if ($Kingdom -notmatch 'kingdom_law_enforcement') { return 'kingdom-panel-must-show-enforcement' }
    if ($Kingdom -notmatch 'PolicyEnforcement\.OfId\(kid\)') { return 'kingdom-panel-must-read-the-real-E' }
    foreach ($lg in @('ch', 'en', 'zh_tw', 'ru', 'de', 'ja')) {
        $txt = $Loc[$lg]
        foreach ($key in @('cab_econ_enforce_line', 'kingdom_law_enforcement')) {
            if ($txt -notmatch ('(?m)^\s*"' + $key + '"\s*:')) { return "missing-locale-key: $key ($lg)" }
        }
    }
    return ''
}

$violation = Get-Violation $pe $mirror $pages $kingdom $locales
if ($violation -ne '') { Write-Host "ENFORCE_RED: $violation"; exit 1 }
Write-Host 'ENFORCE_GREEN: E 公式单一实现（控制力×稳定度，钳 [min,1]）+ 逐王国年缓存 + 镜像委托 + 内阁经济线页与王国面板显示真实 E + 6 语言齐备'

$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$Pe, [string]$Mirror, [string]$Pages, [string]$Kingdom, [hashtable]$Loc)
    $v = Get-Violation $Pe $Mirror $Pages $Kingdom $Loc
    if ($v -eq '') {
        Write-Host "ENFORCE_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

Test-Mutation 'switch-trio-broken'         ($pe -replace 'c\.EconReworkEnabled && c\.PolicyEnforcementEnabled;', 'c.PolicyEnforcementEnabled;') $mirror $pages $kingdom $locales
Test-Mutation 'disabled-not-identity'      ($pe -replace 'if \(!Enabled\(\)\) return 1f;', '') $mirror $pages $kingdom $locales
Test-Mutation 'upper-clamp-gone'           ($pe -replace 'if \(e > 1f\) return 1f;', '') $mirror $pages $kingdom $locales
Test-Mutation 'lower-clamp-gone'           ($pe -replace 'if \(e < min\) return min;', '') $mirror $pages $kingdom $locales
Test-Mutation 'stability-ignores-pressure' ($pe -replace '1f - Clamp01\(pressure / PressureFull\(\)\)', '1f') $mirror $pages $kingdom $locales
Test-Mutation 'cache-never-cleared'        ($pe -replace 'internal static void ClearCache\(\)', 'internal static void ClearCacheX()') $mirror $pages $kingdom $locales
Test-Mutation 'mirror-duplicates-formula'  $pe ($mirror -replace 'return PolicyEnforcement\.Effective\(control, pressure\);', 'float e = min + wControl * Clamp01(control); return e;') $pages $kingdom $locales
Test-Mutation 'economy-line-page-loses-row' $pe $mirror ($pages -replace 'cab_econ_enforce_line', 'x_econ_enforce_line') $kingdom $locales
Test-Mutation 'kingdom-panel-loses-row'    $pe $mirror $pages ($kingdom -replace 'kingdom_law_enforcement', 'x_law_enforcement') $locales
$locBad = @{}
foreach ($k in $locales.Keys) { $locBad[$k] = $locales[$k] }
$locBad['ja'] = ($locBad['ja'] -replace '(?m)^\s*"kingdom_law_enforcement"\s*:.*\r?\n', '')
Test-Mutation 'locale-key-dropped'         $pe $mirror $pages $kingdom $locBad

Write-Host ("ENFORCE_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
