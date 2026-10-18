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
$save = Read-S 'Core\NationSave.cs'
$prefs = Read-S 'Services\UiPrefs.cs'
$iconPath = Join-Path $Root 'Icons\controlmap.png'
$locDir = Join-Path $Root 'Locales'

function Strip-Comments([string]$s) {
    if ($s -eq $null) { return $null }
    $s = [regex]::Replace($s, '(?s)/\*.*?\*/', '')
    $s = [regex]::Replace($s, '(?m)//.*$', '')
    return $s
}

# 【2026-10-18】世界就绪锚点检查单独一条：塞进主函数会和其他断言共用参数链，导致报错原因串线。
function Get-WorldReadyViolation([string]$pSave) {
    if ([string]::IsNullOrEmpty($pSave)) { return 'missing-source: Core\NationSave.cs' }
    if ($pSave -notmatch 'UI\.ControlMapOverlay\.RestoreFromPrefs\(\);') { return 'restore-must-hook-the-world-ready-anchor' }
    return ''
}

function Get-InitViolation([string]$pUi) {
    if ($pUi -match 'ControlMapOverlay\.RestoreFromPrefs\(\);') { return 'restore-must-not-be-only-in-initialize' }
    return ''
}

function Get-Violation([string]$pOverlay, [string]$pSide, [string]$pUi, [string]$pPrefs) {
    if ([string]::IsNullOrEmpty($pPrefs)) { $pPrefs = $script:prefs }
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
    # 【2026-10-18 两次实机修正】"看不见"的排序契约（最终形态，学习 AW3）：
    #   · 必须用项目专给地图覆盖的排序层 `MapOverlay`（AW3 的城市标签就在这层，899/900/901）；
    #   · 必须挂到 `World.world.transform`（AW3 配方），位置走局部坐标；
    #   · 仍要保留"按地形瓦片最大排序 +1"的兜底（项目里没有 MapOverlay 时用），
    #     且用基类 Renderer + 类型名字符串过滤（TilemapRenderer 在未引用的程序集里）。
    if ($o -notmatch 'SortingLayer\.NameToID\(OverlayLayerName\)') { return 'must-use-the-map-overlay-sorting-layer' }
    if ($o -notmatch '_sr\.sortingLayerID = layerId;') { return 'must-apply-the-resolved-sorting-layer' }
    if ($o -notmatch '_sr\.sortingOrder = OverlayOrder;') { return 'must-apply-the-overlay-order' }
    if ($o -notmatch 'private const string OverlayLayerName = "MapOverlay";') { return 'map-overlay-layer-name-must-be-map-overlay' }
    if ($o -notmatch 'go\.transform\.SetParent\(World\.world\.transform, false\);') { return 'must-parent-to-the-world' }
    if ($o -notmatch 'go\.transform\.localPosition = wsr\.transform\.localPosition;') { return 'must-copy-the-world-layer-local-position' }
    if ($o -notmatch 'm\.GetType\(\)\.Name != "TilemapRenderer"') { return 'must-detect-the-terrain-tilemaps' }
    if ($o -notmatch 'OverlayOrder = maxOrder \+ 1;') { return 'must-fall-back-above-the-terrain' }

    # ── 4) 门控 ──
    if ($o -notmatch 'if \(!cfg\.EconReworkEnabled\) return false;') { return 'must-respect-the-econ-rework-switch' }
    if ($o -notmatch 'if \(!cfg\.ControlEnabled\) return false;') { return 'must-refuse-when-control-is-disabled' }
    if ($o -notmatch 'GameHelpers\.NotifyLocalized\(reason\)') { return 'must-tell-the-player-why-it-refused' }

    # ── 5) 性能 ──
    if ($o -notmatch '(?s)RefreshIfOn\(\)\s*\{\s*if \(!_on\) return;') { return 'must-refresh-only-while-visible' }
    if ($o -notmatch 'if \(year == _lastYear\)') { return 'must-refresh-at-most-once-per-year' }
    if ($o -notmatch '_lastPainted > 0\) return;') { return 'must-retry-when-nothing-was-painted' }
    if ($o -notmatch '_lastAttemptTime < 2f') { return 'retry-must-be-rate-limited' }
    if ($o -notmatch '_emptyRetries >= MaxEmptyRetries') { return 'empty-retry-must-be-capped' }
    if ($o -notmatch '_emptyRetries\+\+;') { return 'must-count-empty-retries' }
    if ($o -notmatch '_emptyRetries = 0;') { return 'must-reset-empty-retries-on-success' }
    if ($o -notmatch '_lastPainted = painted;') { return 'must-record-how-much-was-painted' }
    # 【2026-10-18 重做·闪烁修复】刷新必须是"双缓冲 + 成功才提交"：
    # 旧实现先清屏再重画，遇到画不出东西的帧就是"清完没画" ⇒ 地图一闪一闪。
    if ($o -notmatch 'System\.Array\.Clear\(_scratch, 0, _scratch\.Length\);') { return 'must-paint-into-a-scratch-buffer' }
    if ($o -match '_pixels\[[^\]]*\] = clear;') { return 'must-not-clear-the-visible-buffer-before-painting' }
    if ($o -notmatch '_scratchDrawn\.Clear\(\);') { return 'must-reset-the-scratch-draw-list' }
    if ($o -notmatch 'if \(painted <= 0\)') { return 'must-keep-the-previous-frame-when-nothing-was-painted' }
    if ($o -notmatch '_pixels = _scratch; _scratch = old;') { return 'must-swap-buffers-on-success' }
    if ($o -notmatch '_tex\.SetPixels32\(_pixels\);') { return 'must-upload-the-committed-buffer' }
    if ($o -match 'for \(int i = 0; i < _pixels\.Length; i\+\+\) _pixels\[i\]') { return 'must-not-clear-the-whole-map-every-refresh' }

    # ── 6) 不留引用 ──
    if ($o -notmatch 'UnityEngine\.Object\.Destroy\(_tex\)') { return 'must-destroy-its-own-texture' }
    if ($u -notmatch 'ControlMapOverlay\.Clear\(\);') { return 'world-unload-must-clear-the-overlay' }
    if ($u -notmatch 'ControlMapOverlay\.RefreshIfOn\(\);') { return 'yearly-refresh-must-call-the-overlay' }
    # 【2026-10-18】开关要持久化（点一次长期生效），且"恢复"只许在初始化处做一次
    #   （放进每周期刷新会重复写偏好 + 刷日志）
    if ($o -notmatch 'UiPrefs\.ControlMapOn = _on;') { return 'toggle-must-persist-the-preference' }
    # 【2026-10-18 实机】Save 必须先 Load：否则首次加载前的 Save 会用默认值冲掉玩家偏好
    #   （实测：文件里 ControlMapOn=true，运行时却读到 False）
    if ($pPrefs -notmatch 'internal static void Save\(\)') { return 'missing-source: Services\UiPrefs.cs Save' }
    if ($pPrefs -notmatch 'ControlMapOn = dto\.ControlMapOn;') { return 'prefs-must-load-the-control-map-flag' }
    if ($pPrefs -notmatch 'ControlMapOn = ControlMapOn,') { return 'prefs-must-save-the-control-map-flag' }
    if ($pPrefs -notmatch '(?s)internal static void Save\(\)[^{]*\{[^}]*?Load\(\);') { return 'save-must-load-before-writing' }
    if ($o -notmatch 'internal static void RestoreFromPrefs\(\)') { return 'must-restore-the-overlay-from-prefs' }
    # 【2026-10-18 实机】恢复必须挂在**世界就绪锚点**：Initialize 时 World.world 还是 null（层建不出来），
    # 而 RefreshOverview 要等年度周期结束（默认配置下很久）⇒ 只挂 Initialize 会导致"开关是开的但没图层"。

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
$wr = Get-WorldReadyViolation $save
if ($wr -ne '') { Write-Host "CONTROL_MAP_RED: $wr"; exit 1 }
$iv = Get-InitViolation $ui
if ($iv -ne '') { Write-Host "CONTROL_MAP_RED: $iv"; exit 1 }
if ($violation -ne '') {
    Write-Host "CONTROL_MAP_RED: $violation"
    exit 1
}
Write-Host 'CONTROL_MAP_GREEN: 不碰原版 + 只用公开 API + 摆放复制原版图层 + 门控 + 年度刷新纪律 + 销毁 + 侧栏开关入口'

# ── 变异自证 ──
$script:MutationCount = 0
function Test-Mutation([string]$Name, [string]$O, [string]$S, [string]$U, [string]$P) {

    $v = Get-Violation $O $S $U $P
    if ($v -eq '') {
        Write-Host "CONTROL_MAP_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

Test-Mutation 'vanilla-layer-touched'   ($overlay -replace 'private static int PaintTerritory\(', 'private static int PaintTerritoryX(id Apply() { World.world.world_layer.pixels[0] = default; } private static void ApplyX()') $side $ui
Test-Mutation 'internal-tiles-list-used' ($overlay -replace 'World\.world\.GetTile\(x, y\)', 'World.world.tiles_list[y * MapBox.width + x]') $side $ui
Test-Mutation 'internal-texture-storage' ($overlay -replace 'new Texture2D\(MapBox\.width, MapBox\.height', 'Texture2DStorage.getSprite(MapBox.width, MapBox.height) ?? new Texture2D(MapBox.width, MapBox.height') $side $ui
Test-Mutation 'sorting-not-copied'      ($overlay -replace '_sr\.sortingLayerID = layerId;', '') $side $ui
Test-Mutation 'map-overlay-ignored'       ($overlay -replace 'SortingLayer\.NameToID\(OverlayLayerName\)', '0') $side $ui
Test-Mutation 'parent-not-the-world'      ($overlay -replace 'go\.transform\.SetParent\(World\.world\.transform, false\);', 'go.transform.SetParent(wsr.transform.parent, false);') $side $ui
Test-Mutation 'terrain-order-ignored'     ($overlay -replace 'OverlayOrder = maxOrder \+ 1;', 'OverlayOrder = 0;') $side $ui
Test-Mutation 'tilemap-filter-removed'    ($overlay -replace 'm\.GetType\(\)\.Name != "TilemapRenderer"', 'false') $side $ui
Test-Mutation 'transform-guessed'       ($overlay -replace 'go\.transform\.localPosition = wsr\.transform\.localPosition;', 'go.transform.localPosition = Vector3.zero;') $side $ui
Test-Mutation 'disabled-gate-removed'   ($overlay -replace 'if \(!cfg\.ControlEnabled\) return false;', '') $side $ui
Test-Mutation 'refresh-always'          ($overlay -replace '(?s)RefreshIfOn\(\)\s*\{\s*if \(!_on\) return;', 'RefreshIfOn() {') $side $ui
Test-Mutation 'no-retry-when-empty'      ($overlay -replace '_lastPainted > 0\) return;', 'true) return;') $side $ui
Test-Mutation 'retry-not-rate-limited'   ($overlay -replace '_lastAttemptTime < 2f', '_lastAttemptTime < 0f') $side $ui
Test-Mutation 'empty-retry-uncapped'      ($overlay -replace '_emptyRetries >= MaxEmptyRetries', 'false') $side $ui
Test-Mutation 'no-retry-when-empty'      ($overlay -replace '_lastPainted > 0\) return;', 'true) return;') $side $ui
Test-Mutation 'retry-not-rate-limited'   ($overlay -replace '_lastAttemptTime < 2f', '_lastAttemptTime < 0f') $side $ui
Test-Mutation 'empty-retry-uncapped'      ($overlay -replace '_emptyRetries >= MaxEmptyRetries', 'false') $side $ui
Test-Mutation 'no-scratch-buffer'          ($overlay -replace 'System\.Array\.Clear\(_scratch, 0, _scratch\.Length\);', '') $side $ui
Test-Mutation 'clears-screen-before-paint' ($overlay -replace '(?s)if \(World\.world == null\) return;   // 【关键】保持上一帧，不清屏', 'for (int i = 0; i < _pixels.Length; i++) _pixels[i] = new Color32(0,0,0,0);') $side $ui
Test-Mutation 'uploads-an-empty-frame'     ($overlay -replace 'if \(painted <= 0\)', 'if (false)') $side $ui
Test-Mutation 'no-buffer-swap'             ($overlay -replace '_pixels = _scratch; _scratch = old;', '') $side $ui
Test-Mutation 'texture-not-destroyed'   ($overlay -replace 'UnityEngine\.Object\.Destroy\(_tex\);', '') $side $ui
Test-Mutation 'pref-not-persisted'        ($overlay -replace 'UiPrefs\.ControlMapOn = _on;', '') $side $ui
Test-Mutation 'prefs-load-drops-the-flag'  $overlay $side $ui ($prefs -replace 'ControlMapOn = dto\.ControlMapOn;', '')
Test-Mutation 'prefs-save-drops-the-flag'  $overlay $side $ui ($prefs -replace 'ControlMapOn = ControlMapOn,', '')
Test-Mutation 'save-clobbers-prefs'         $overlay $side $ui ($prefs -replace '(?s)(internal static void Save\(\)[^{]*\{[^}]*?)Load\(\);', '$1')
# 世界就绪那条走独立检查（不共用主函数的参数链）
$wrMut = Get-WorldReadyViolation ($save -replace 'UI\.ControlMapOverlay\.RestoreFromPrefs\(\);', '')
if ($wrMut -eq '') { Write-Host "CONTROL_MAP_RED: mutation 'restore-not-at-world-ready' did not turn RED (gate not sensitive)"; exit 1 }
Write-Host "MUTATION_RED_OK: restore-not-at-world-ready -> $wrMut"
$script:MutationCount++
$ivMut = Get-InitViolation ($ui + "`r`n            ControlMapOverlay.RestoreFromPrefs();")
if ($ivMut -eq '') { Write-Host "CONTROL_MAP_RED: mutation 'restore-in-initialize-again' did not turn RED (gate not sensitive)"; exit 1 }
Write-Host "MUTATION_RED_OK: restore-in-initialize-again -> $ivMut"
$script:MutationCount++
Test-Mutation 'unload-leak'             $overlay $side ($ui -replace 'ControlMapOverlay\.Clear\(\);', '')
Test-Mutation 'entry-not-a-switch'      $overlay ($side -replace 'Kind = SideBarKind\.Switch,\s*\r?\n?\s*Fire = \(\) => ControlMapOverlay\.Toggle\(\), IsOn = \(\) => ControlMapOverlay\.IsOn', 'Kind = SideBarKind.Action, Fire = () => ControlMapOverlay.Toggle()') $ui
Test-Mutation 'locale-key-dropped'      $overlay ($side -replace 'DescKey = "sidebar_controlmap_desc"', 'DescKey = "sidebar_controlmap_desc_x"') $ui

Write-Host "CONTROL_MAP_OK: green anchors + $($script:MutationCount) mutations RED"
exit 0
