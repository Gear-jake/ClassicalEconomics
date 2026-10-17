param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 【R5.3 政策执行度契约】2026-10-17
#
# 机制（计划书 §二 R5.3）：法典/国策的乘数**不再一开就满** —— 按"行政能力"打折：
#   E = clamp(enforce_min + enforce_control_w×control + enforce_stability_w×stability, enforce_min, 1)
#   control   = 本国城市控制力均值（ControlEngine，无城市取控制力下界 0.05）
#   stability = 1 - clamp01(民怨 / pressure_full)（CabinetPressure）
#
# 生效：把法典满值沿"中性 → 满值"插值 —— 乘数 m' = 1 + (m-1)×E；平移 x' = x×E。
#   E = 1 时**逐字段等于原值** ⇒ 开关关闭即"与 R0–R4 完全一致"（镜像铁律）。
#
# 本门禁钉死：
#   1. 开关：`econ_rework_enabled && policy_enforcement_enabled` 缺一 ⇒ E ≡ 1；
#   2. 公式只有**一份实现**（PolicyEnforcement），镜像的 Enforcement/AverageControl 必须委托它，
#      不许各写一遍（否则"预览"和"真实生效值"会漂移）；
#   3. 钳位两端点 + 插值两端点 + 平移字段走乘法；
#   4. `GetMods` 打折、`GetRawMods` 保留满值、年界清缓存（E 按王国×年缓存，年内固定）；
#   5. 显示：内阁法典页 + 王国面板各一行，且 6 语言都有键。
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
$law     = Read-T 'Core\LawEngine.cs'
$mirror  = Read-T 'Core\Cabinet\CabinetEconomy.cs'
$pages   = Read-T 'UI\CabinetWindow.Pages.cs'
$kingdom = Read-T 'Core\KingdomWindowIntegration.cs'
foreach ($pair in @(@('Core\Cabinet\PolicyEnforcement.cs', $pe), @('Core\LawEngine.cs', $law),
                    @('Core\Cabinet\CabinetEconomy.cs', $mirror), @('UI\CabinetWindow.Pages.cs', $pages),
                    @('Core\KingdomWindowIntegration.cs', $kingdom))) {
    if ([string]::IsNullOrWhiteSpace($pair[1])) { Write-Host "ENFORCE_RED: missing $($pair[0])"; exit 1 }
}

$locales = @{}
foreach ($lg in @('ch', 'en', 'zh_tw', 'ru', 'de', 'ja')) {
    $locales[$lg] = Read-T "Locales\$lg.json"
    if ([string]::IsNullOrWhiteSpace($locales[$lg])) { Write-Host "ENFORCE_RED: missing locale $lg"; exit 1 }
}

function Get-Violation {
    param([string]$Pe, [string]$Law, [string]$Mirror, [string]$Pages, [string]$Kingdom, [hashtable]$Loc)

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

    # ── 3) 插值 ──
    if ($Pe -notmatch 'if \(e >= 1f\) return m;') { return 'identity-at-full-enforcement-missing' }
    if ($Pe -notmatch 'return 1f \+ \(v - 1f\) \* e;') { return 'multiplier-interpolation-missing' }
    if (([regex]::Matches($Pe, '= Mix\(m\.')).Count -lt 10) { return 'all-ten-multiplier-fields-must-be-mixed' }
    if ($Pe -notmatch 'r\.GiniShift = m\.GiniShift \* e;') { return 'shift-field-must-scale-linearly' }
    if ($Pe -notmatch 'r\.Military = m\.Military \* e;') { return 'military-shift-must-scale-linearly' }

    # ── 4) 缓存 ──
    if ($Pe -notmatch '_cache\.TryGetValue\(kingdomId, out cached\)') { return 'per-kingdom-cache-missing' }
    if ($Pe -notmatch '_cache\[kingdomId\] = e;') { return 'cache-write-missing' }
    if ($Pe -notmatch '(?s)internal static void ClearCache\(\)') { return 'ClearCache-missing' }
    if ($Law -notmatch 'PolicyEnforcement\.ClearCache\(\);') { return 'annual-run-must-clear-the-cache' }

    # ── 5) 接线：GetMods 打折 / GetRawMods 满值 ──
    if ($Law -notmatch 'return PolicyEnforcement\.Discount\(st\.Mods, PolicyEnforcement\.OfId\(kingdomId\)\);') { return 'GetMods-must-apply-enforcement' }
    if ($Law -notmatch '(?s)public static LawMods GetRawMods\(long kingdomId\)') { return 'GetRawMods-missing' }

    # ── 6) 单一实现：镜像必须委托，不许自带一份公式 ──
    if ($Mirror -notmatch 'return PolicyEnforcement\.Effective\(control, pressure\);') { return 'mirror-must-delegate-to-the-single-formula' }
    if ($Mirror -notmatch 'return PolicyEnforcement\.AverageControl\(k\);') { return 'mirror-control-must-delegate-too' }
    if ($Mirror -match 'wControl \* Clamp01\(control\)') { return 'duplicate-E-formula-in-mirror' }

    # ── 7) 显示 + 6 语言 ──
    if ($Pages -notmatch 'cabinet_law_enforcement') { return 'cabinet-law-page-must-show-enforcement' }
    if ($Pages -notmatch 'PolicyEnforcement\.OfId\(kid\)') { return 'cabinet-law-page-must-read-the-real-E' }
    if ($Kingdom -notmatch 'kingdom_law_enforcement') { return 'kingdom-panel-must-show-enforcement' }
    if ($Kingdom -notmatch 'PolicyEnforcement\.OfId\(kid\)') { return 'kingdom-panel-must-read-the-real-E' }
    foreach ($lg in @('ch', 'en', 'zh_tw', 'ru', 'de', 'ja')) {
        $txt = $Loc[$lg]
        foreach ($key in @('cabinet_law_enforcement', 'kingdom_law_enforcement')) {
            if ($txt -notmatch ('(?m)^\s*"' + $key + '"\s*:')) { return "missing-locale-key: $key ($lg)" }
        }
    }
    return ''
}

$violation = Get-Violation $pe $law $mirror $pages $kingdom $locales
if ($violation -ne '') { Write-Host "ENFORCE_RED: $violation"; exit 1 }
Write-Host 'ENFORCE_GREEN: E 公式单一实现（控制力×稳定度，钳 [min,1]）+ 插值打折（E=1 逐字段等于原值）+ 逐王国年缓存 + GetMods 打折/GetRawMods 满值 + 内阁与王国面板显示 + 6 语言齐备'

$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$Pe, [string]$Law, [string]$Mirror, [string]$Pages, [string]$Kingdom, [hashtable]$Loc)
    $v = Get-Violation $Pe $Law $Mirror $Pages $Kingdom $Loc
    if ($v -eq '') {
        Write-Host "ENFORCE_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

Test-Mutation 'switch-trio-broken'        ($pe -replace 'c\.EconReworkEnabled && c\.PolicyEnforcementEnabled;', 'c.PolicyEnforcementEnabled;') $law $mirror $pages $kingdom $locales
Test-Mutation 'disabled-not-identity'     ($pe -replace 'if \(!Enabled\(\)\) return 1f;', '') $law $mirror $pages $kingdom $locales
Test-Mutation 'upper-clamp-gone'          ($pe -replace 'if \(e > 1f\) return 1f;', '') $law $mirror $pages $kingdom $locales
Test-Mutation 'lower-clamp-gone'          ($pe -replace 'if \(e < min\) return min;', '') $law $mirror $pages $kingdom $locales
Test-Mutation 'stability-ignores-pressure' ($pe -replace '1f - Clamp01\(pressure / PressureFull\(\)\)', '1f') $law $mirror $pages $kingdom $locales
Test-Mutation 'identity-at-full-gone'     ($pe -replace 'if \(e >= 1f\) return m;', '') $law $mirror $pages $kingdom $locales
Test-Mutation 'no-interpolation'          ($pe -replace 'return 1f \+ \(v - 1f\) \* e;', 'return v;') $law $mirror $pages $kingdom $locales
Test-Mutation 'shift-not-scaled'          ($pe -replace 'r\.GiniShift = m\.GiniShift \* e;', 'r.GiniShift = m.GiniShift;') $law $mirror $pages $kingdom $locales
Test-Mutation 'cache-never-cleared'       $pe ($law -replace 'PolicyEnforcement\.ClearCache\(\);', '') $mirror $pages $kingdom $locales
Test-Mutation 'GetMods-not-discounted'    $pe ($law -replace 'return PolicyEnforcement\.Discount\(st\.Mods, PolicyEnforcement\.OfId\(kingdomId\)\);', 'return st.Mods;') $mirror $pages $kingdom $locales
Test-Mutation 'mirror-duplicates-formula' $pe $law ($mirror -replace 'return PolicyEnforcement\.Effective\(control, pressure\);', 'float e = min + wControl * Clamp01(control); return e;') $pages $kingdom $locales
Test-Mutation 'cabinet-page-loses-row'    $pe $law $mirror ($pages -replace 'cabinet_law_enforcement', 'x_law_enforcement') $kingdom $locales
Test-Mutation 'kingdom-panel-loses-row'   $pe $law $mirror $pages ($kingdom -replace 'kingdom_law_enforcement', 'x_law_enforcement') $locales
$locBad = @{}
foreach ($k in $locales.Keys) { $locBad[$k] = $locales[$k] }
$locBad['ja'] = ($locBad['ja'] -replace '(?m)^\s*"kingdom_law_enforcement"\s*:.*\r?\n', '')
Test-Mutation 'locale-key-dropped'        $pe $law $mirror $pages $kingdom $locBad

Write-Host ("ENFORCE_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
