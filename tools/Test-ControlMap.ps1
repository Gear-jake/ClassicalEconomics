param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 【控制力地图契约】2026-10-18 用户要求：「再加个经济重生的控制力地图」。
#
# 这份门禁守的是一组**实现纪律**（都是这次真踩过或差点踩到的坑）：
#   1. **不碰原版**：不写原版图层的像素、不给原版打补丁、不改城市/王国颜色；
#   2. **只用公开 API**：`MapBox.tiles_list` 与 `Texture2DStorage.getSprite` 都是 **internal**
#      （模组编译期访问不到，本次实际撞到 CS1061/CS0122）⇒ 必须走
#      `MapBox.GetTile(x, y)` 与自建 `Texture2D` + `Sprite.Create`；
#   3. **摆放不猜**：从原版 `WorldLayer`（公开类）复制 sortingLayer / sortingOrder+1 / transform；
#   4. **门控**：控制力没算过就不许画（否则是"默认 1.0 的全绿假图"）；
#   5. **性能**：只在本层开启时刷新、一年最多一次、只清上次画过的像素（不做整图清空）；
#   6. **不留引用**：世界卸载要销毁纹理与图例（自建 ⇒ 自己销毁）；
#   7. **入口**：侧栏开关型条目 + 图标存在 + 六语言键。
#
# 含变异自证。
# ─────────────────────────────────────────────────────────────────────────────

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)

function Read-S([string]$rel) {
    $p = Join-Path $Root $rel
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { return $null }
    return [System.IO.File]::ReadAllText($p, $utf8)
}

$overlay = Read-S 'UI\ControlMapOverlay.cs'
$side = Read-S 'UI\SideBar.cs'
$ui = Read-S 'UI\EconomyUI.cs'
$iconPath = Join-Path $Root 'Icons\controlmap.png'
$locDir = Join-Path $Root 'Locales'

function Strip-Comments([string]$s) {
    if ($s -eq $null) { return $null }
    $s = [regex]::Replace($s, '(?s)/\*.*?\*/', '')
    $s = [regex]::Replace($s, '(?m)//.*$', '')
    return $s
}

function Get-Violation([string]$pOverlay, [string]$pSide, [string]$pUi) {
    if ($pOverlay -eq $null) { return 'missing-source: UI\ControlMapOverlay.cs' }
    $o = Strip-Comments $pOverlay
    $s = Strip-Comments $pSide
    $u = Strip-Comments $pUi

    # ── 1) 不碰原版 ──
    if ($o -match 'world_layer') { return 'must-not-touch-the-vanilla-world-layer' }
    if ($o -match 'Harmony') { return 'must-not-harmony-patch-anything' }
    # 只禁"改原版对象的颜色"（自己的图例色块 Image.color 是合法的，不能一起禁掉）
    if ($o -match '\.getColor\(\)\s*=') { return 'must-not-recolor-vanilla-objects' }
    if ($o -match '(?i)(kingdom|city|zone|tile)\w*\s*\.\s*(color|kingdomColor)\s*=') { return 'must-not-recolor-vanilla-objects' }

    # ── 2) 只用公开 API ──
    if ($o -match 'tiles_list') { return 'must-not-use-the-internal-tiles-list' }
    if ($o -match 'Texture2DStorage') { return 'must-not-use-the-internal-texture-storage' }
    if ($o -notmatch 'World\.world\.GetTile\(x, y\)') { return 'must-enumerate-tiles-via-the-public-get-tile' }
    if ($o -notmatch 'GetComponentInChildren<WorldLayer>\(\)') { return 'must-copy-placement-from-the-vanilla-world-layer' }
    if ($o -notmatch 'new Texture2D\(MapBox\.width, MapBox\.height') { return 'must-create-its-own-texture' }
    if ($o -notmatch 'Sprite\.Create\(') { return 'must-create-its-own-sprite' }

    # ── 3) 摆放不猜 ──
    if ($o -notmatch '_sr\.sortingLayerName = layerName;') { return 'must-copy-the-sorting-layer' }
    # 【2026-10-18 实机"并没有图层"】地形是 Unity Tilemap（sortingOrder = render_z），
    # 世界图层只是背景层 ⇒ 必须按**地形瓦片的最大排序 +1**，否则整层在地形之下、看不见。
    if ($o -notmatch 'm\.GetType\(\)\.Name != "TilemapRenderer"') { return 'must-detect-the-terrain-tilemaps' }
    if ($o -notmatch '_sr\.sortingOrder = order \+ 1;') { return 'must-draw-right-above-the-terrain' }
    if ($o -notmatch 'layerName = wsr\.sortingLayerName;') { return 'must-fall-back-to-the-world-layer' }
    if ($o -notmatch 'go\.transform\.position = wsr\.transform\.position;') { return 'must-copy-the-transform' }

    # ── 4) 门控 ──
    if ($o -notmatch 'if \(!cfg\.EconReworkEnabled\) return false;') { return 'must-respect-the-econ-rework-switch' }
    if ($o -notmatch 'if \(!cfg\.ControlEnabled\) return false;') { return 'must-refuse-when-control-is-disabled' }
    if ($o -notmatch 'GameHelpers\.NotifyLocalized\(reason\)') { return 'must-tell-the-player-why-it-refused' }

    # ── 5) 性能 ──
    if ($o -notmatch '(?s)RefreshIfOn\(\)\s*\{\s*if \(!_on\) return;') { return 'must-refresh-only-while-visible' }
    if ($o -notmatch 'if \(year == _lastYear\) return;') { return 'must-refresh-at-most-once-per-year' }
    if ($o -notmatch 'for \(int i = 0; i < _drawn\.Count; i\+\+\) _pixels\[_drawn\[i\]\] = clear;') { return 'must-clear-only-previously-painted-pixels' }
    if ($o -match 'for \(int i = 0; i < _pixels\.Length; i\+\+\) _pixels\[i\]') { return 'must-not-clear-the-whole-map-every-refresh' }

    # ── 6) 不留引用 ──
    if ($o -notmatch 'UnityEngine\.Object\.Destroy\(_tex\)') { return 'must-destroy-its-own-texture' }
    if ($u -notmatch 'ControlMapOverlay\.Clear\(\);') { return 'world-unload-must-clear-the-overlay' }
    if ($u -notmatch 'ControlMapOverlay\.RefreshIfOn\(\);') { return 'yearly-refresh-must-call-the-overlay' }
    # 【2026-10-18】开关要持久化（点一次长期生效），且"恢复"只许在初始化处做一次
    #   （放进每周期刷新会重复写偏好 + 刷日志）
    if ($o -notmatch 'UiPrefs\.ControlMapOn = _on;') { return 'toggle-must-persist-the-preference' }
    if ($o -notmatch 'internal static void RestoreFromPrefs\(\)') { return 'must-restore-the-overlay-from-prefs' }
    if ($u -notmatch 'ControlMapOverlay\.RestoreFromPrefs\(\);') { return 'init-must-restore-the-overlay' }
    if ([regex]::Matches($u, 'ControlMapOverlay\.RestoreFromPrefs\(\);').Count -ne 1) { return 'restore-must-happen-exactly-once' }

    # ── 7) 入口 ──
    if ($s -notmatch 'Id = "controlmap"') { return 'sidebar-must-expose-the-control-map' }
    if ($s -notmatch 'Kind = SideBarKind\.Switch,\s*\r?\n?\s*Fire = \(\) => ControlMapOverlay\.Toggle\(\), IsOn = \(\) => ControlMapOverlay\.IsOn') { return 'control-map-entry-must-be-a-switch-on-the-overlay-state' }
    if (-not (Test-Path -LiteralPath $iconPath -PathType Leaf)) { return 'missing-icon: Icons\controlmap.png' }
    if ($s -notmatch 'LabelKey = "sidebar_controlmap"') { return 'control-map-entry-must-use-the-sidebar-label-key' }
    if ($s -notmatch 'DescKey = "sidebar_controlmap_desc"') { return 'control-map-entry-must-use-the-sidebar-desc-key' }
    foreach ($k in @('sidebar_controlmap', 'sidebar_controlmap_desc', 'controlmap_title', 'controlmap_low', 'controlmap_mid', 'controlmap_high', 'controlmap_disabled')) {
        foreach ($lang in @('ch.json', 'zh_tw.json', 'en.json', 'ja.json', 'ru.json', 'de.json')) {
            $lp = Join-Path $locDir $lang
            if (Test-Path -LiteralPath $lp -PathType Leaf) {
                $txt = [System.IO.File]::ReadAllText($lp, $utf8)
                if ($txt -notmatch ('"' + $k + '"\s*:')) { return "locale-key-missing: $lang/$k" }
            }
        }
    }
    return ''
}

$violation = Get-Violation $overlay $side $ui
if ($violation -ne '') {
    Write-Host "CONTROL_MAP_RED: $violation"
    exit 1
}
Write-Host 'CONTROL_MAP_GREEN: 不碰原版 + 只用公开 API + 摆放复制原版图层 + 门控 + 年度刷新纪律 + 销毁 + 侧栏开关入口'

# ── 变异自证 ──
$script:MutationCount = 0
function Test-Mutation([string]$Name, [string]$O, [string]$S, [string]$U) {
    $v = Get-Violation $O $S $U
    if ($v -eq '') {
        Write-Host "CONTROL_MAP_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

Test-Mutation 'vanilla-layer-touched'   ($overlay -replace 'private static void Apply\(\)', 'private static void Apply() { World.world.world_layer.pixels[0] = default; } private static void ApplyX()') $side $ui
Test-Mutation 'internal-tiles-list-used' ($overlay -replace 'World\.world\.GetTile\(x, y\)', 'World.world.tiles_list[y * MapBox.width + x]') $side $ui
Test-Mutation 'internal-texture-storage' ($overlay -replace 'new Texture2D\(MapBox\.width, MapBox\.height', 'Texture2DStorage.getSprite(MapBox.width, MapBox.height) ?? new Texture2D(MapBox.width, MapBox.height') $side $ui
Test-Mutation 'sorting-not-copied'      ($overlay -replace '_sr\.sortingLayerName = layerName;', '') $side $ui
Test-Mutation 'terrain-order-ignored'     ($overlay -replace '_sr\.sortingOrder = order \+ 1;', '_sr.sortingOrder = wsr.sortingOrder + 1;') $side $ui
Test-Mutation 'tilemap-filter-removed'    ($overlay -replace 'm\.GetType\(\)\.Name != "TilemapRenderer"', 'false') $side $ui
Test-Mutation 'transform-guessed'       ($overlay -replace 'go\.transform\.position = wsr\.transform\.position;', 'go.transform.position = Vector3.zero;') $side $ui
Test-Mutation 'disabled-gate-removed'   ($overlay -replace 'if \(!cfg\.ControlEnabled\) return false;', '') $side $ui
Test-Mutation 'refresh-always'          ($overlay -replace '(?s)RefreshIfOn\(\)\s*\{\s*if \(!_on\) return;', 'RefreshIfOn() {') $side $ui
Test-Mutation 'whole-map-clear'         ($overlay -replace 'for \(int i = 0; i < _drawn\.Count; i\+\+\) _pixels\[_drawn\[i\]\] = clear;', 'for (int i = 0; i < _pixels.Length; i++) _pixels[i] = clear;') $side $ui
Test-Mutation 'texture-not-destroyed'   ($overlay -replace 'UnityEngine\.Object\.Destroy\(_tex\);', '') $side $ui
Test-Mutation 'pref-not-persisted'        ($overlay -replace 'UiPrefs\.ControlMapOn = _on;', '') $side $ui
Test-Mutation 'restore-in-every-refresh'   $overlay $side ($ui + '
            ControlMapOverlay.RestoreFromPrefs();')
Test-Mutation 'unload-leak'             $overlay $side ($ui -replace 'ControlMapOverlay\.Clear\(\);', '')
Test-Mutation 'entry-not-a-switch'      $overlay ($side -replace 'Kind = SideBarKind\.Switch,\s*\r?\n?\s*Fire = \(\) => ControlMapOverlay\.Toggle\(\), IsOn = \(\) => ControlMapOverlay\.IsOn', 'Kind = SideBarKind.Action, Fire = () => ControlMapOverlay.Toggle()') $ui
Test-Mutation 'locale-key-dropped'      $overlay ($side -replace 'DescKey = "sidebar_controlmap_desc"', 'DescKey = "sidebar_controlmap_desc_x"') $ui

Write-Host "CONTROL_MAP_OK: green anchors + $($script:MutationCount) mutations RED"
exit 0
