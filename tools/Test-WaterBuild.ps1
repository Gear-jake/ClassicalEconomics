param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 【水上建筑放置契约】2026-10-17（用户反馈："港口和渔港都在海上，怎么放置要在陆地上啊"）
#
# 背景：港口（`docks_*`）与渔港（`fishing_docks_*`）是**水上建筑**（原版
# `BuildingAsset.can_be_placed_on_liquid = true`），而内阁的放置模式**一律拒绝** ocean/liquid 瓦片
# ⇒ 这两类建筑永远放不下去。
#
# 本门禁钉死：
#   1. 分流依据必须是**建筑自己的原版标记** `can_be_placed_on_liquid`，
#      不许写死 id 清单（原版 17 种建筑都可能带这个标记，写清单必然漏）；
#   2. 双向校验都要在：陆地建筑点海面 ⇒ 提示"必须放在陆地"；水上建筑点陆地 ⇒ 提示"必须放在海上"；
#   3. 必须先解析建筑资产、再判地块（否则拿不到标记）；
#   4. 海面没有 `zone` ⇒ 领地校验退化为"找相邻陆地上的本国城市"，否则永远提示"不在本国领土"；
#   5. 6 语言都要有 `toast_nation_place_water` 文案。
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

$ne = Read-T 'Core\NationEngine.cs'
if ([string]::IsNullOrWhiteSpace($ne)) { Write-Host 'WATER_BUILD_RED: missing Core\NationEngine.cs'; exit 1 }
$locales = @{}
foreach ($lg in @('ch', 'en', 'zh_tw', 'ru', 'de', 'ja')) {
    $locales[$lg] = Read-T "Locales\$lg.json"
    if ([string]::IsNullOrWhiteSpace($locales[$lg])) { Write-Host "WATER_BUILD_RED: missing locale $lg"; exit 1 }
}

function Strip-Comments([string]$s) {
    $s = [regex]::Replace($s, '(?s)/\*.*?\*/', '')
    return ($s -replace '(?m)//.*$', '')
}

function Get-Violation {
    param([string]$Ne, [hashtable]$Loc)

    # ── 1) 分流依据必须是原版标记 ──
    if ($Ne -notmatch 'bool needsLiquid = asset\.can_be_placed_on_liquid;') { return 'must-use-the-vanilla-liquid-flag' }
    if ($Ne -match 'assetId\s*==\s*"docks') { return 'must-not-hardcode-building-ids' }

    # ── 2) 双向校验 ──
    if ($Ne -notmatch 'bool tileLiquid = tile\.Type != null && \(tile\.Type\.ocean \|\| tile\.Type\.liquid\);') { return 'tile-liquid-detection-missing' }
    if ($Ne -notmatch '(?s)if \(tileLiquid && !needsLiquid\)\s*\{\s*GameHelpers\.NotifyLocalized\("toast_nation_place_land"\);\s*return;\s*\}') {
        return 'land-buildings-must-still-reject-water'
    }
    if ($Ne -notmatch '(?s)if \(!tileLiquid && needsLiquid\)\s*\{\s*GameHelpers\.NotifyLocalized\("toast_nation_place_water"\);\s*return;\s*\}') {
        return 'water-buildings-must-require-water'
    }

    # ── 3) 资产先解析、再判地块 ──
    $iAsset = $Ne.IndexOf('asset.can_be_placed_on_liquid')
    $iLand = $Ne.IndexOf('toast_nation_place_land')
    if ($iAsset -lt 0 -or $iLand -lt 0) { return 'placement-checks-not-found' }
    if ($iAsset -gt $iLand) { return 'asset-must-be-resolved-before-tile-checks' }
    # 旧的"一律拒绝海洋"必须不复存在
    if ($Ne -match '(?s)if \(tile\.Type != null && \(tile\.Type\.ocean \|\| tile\.Type\.liquid\)\)\s*\{\s*GameHelpers\.NotifyLocalized\("toast_nation_place_land"\);\s*return;\s*\}') {
        return 'blanket-water-rejection-came-back'
    }

    # ── 4) 海上领地校验的邻格回退 ──
    if ($Ne -notmatch 'private static City OwnedCityNear\(WorldTile tile\)') { return 'OwnedCityNear-helper-missing' }
    if ($Ne -notmatch 'if \(city == null && tileLiquid\) city = OwnedCityNear\(tile\);') { return 'liquid-tiles-must-fall-back-to-a-neighbour-city' }
    if ($Ne -notmatch 'World\.world\.GetTile\(tile\.x \+ dx, tile\.y \+ dy\)') { return 'neighbour-scan-missing' }

    # ── 5) 6 语言 ──
    foreach ($lg in @('ch', 'en', 'zh_tw', 'ru', 'de', 'ja')) {
        if ($Loc[$lg] -notmatch '(?m)^\s*"toast_nation_place_water"\s*:') { return "missing-locale-key: toast_nation_place_water ($lg)" }
    }
    return ''
}

$v = Get-Violation (Strip-Comments $ne) $locales
if ($v -ne '') { Write-Host "WATER_BUILD_RED: $v"; exit 1 }
Write-Host 'WATER_BUILD_GREEN: 按建筑自己的 can_be_placed_on_liquid 分流（陆地建筑拒海面 / 水上建筑必须海面）+ 资产先解析 + 海面领地退化为相邻陆地城市 + 6 语言提示'

$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$Ne, [hashtable]$Loc)
    $vv = Get-Violation (Strip-Comments $Ne) $Loc
    if ($vv -eq '') {
        Write-Host "WATER_BUILD_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $vv"
}

Test-Mutation 'blanket-rejection-back'   ($ne -replace '(?s)bool needsLiquid = asset\.can_be_placed_on_liquid;\s*bool tileLiquid = tile\.Type != null && \(tile\.Type\.ocean \|\| tile\.Type\.liquid\);\s*if \(tileLiquid && !needsLiquid\)\s*\{\s*GameHelpers\.NotifyLocalized\("toast_nation_place_land"\);\s*return;\s*\}\s*if \(!tileLiquid && needsLiquid\)\s*\{\s*GameHelpers\.NotifyLocalized\("toast_nation_place_water"\);\s*return;\s*\}', 'bool tileLiquid = tile.Type != null && (tile.Type.ocean || tile.Type.liquid); if (tileLiquid) { GameHelpers.NotifyLocalized("toast_nation_place_land"); return; }') $locales
Test-Mutation 'flag-ignored'             ($ne -replace 'bool needsLiquid = asset\.can_be_placed_on_liquid;', 'bool needsLiquid = false;') $locales
Test-Mutation 'hardcoded-id-list'        ($ne -replace 'bool needsLiquid = asset\.can_be_placed_on_liquid;', 'bool needsLiquid = assetId == "docks_human" || assetId == "fishing_docks_human";') $locales
Test-Mutation 'water-branch-removed'     ($ne -replace 'if \(!tileLiquid && needsLiquid\)', 'if (false)') $locales
Test-Mutation 'no-neighbour-fallback'    ($ne -replace 'if \(city == null && tileLiquid\) city = OwnedCityNear\(tile\);', '') $locales
Test-Mutation 'neighbour-scan-broken'    ($ne -replace 'World\.world\.GetTile\(tile\.x \+ dx, tile\.y \+ dy\)', 'null') $locales
$locBad = @{}
foreach ($k in $locales.Keys) { $locBad[$k] = $locales[$k] }
$locBad['de'] = ($locBad['de'] -replace '(?m)^\s*"toast_nation_place_water"\s*:.*\r?\n', '')
Test-Mutation 'locale-key-dropped'       $ne $locBad

Write-Host ("WATER_BUILD_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
