# 控制力地图门禁（2026-10-18 第三次重写：照抄 AW3 的原版地图模式机制）
#
# 守的是一组"实现纪律"，每条都对应一次真实踩坑：
#   · 不许自建纹理/精灵/渲染器（前两版就是这么做的，反复踩排序层与闪烁的坑）
#   · 必须走原版地图模式机制：MetaTypeAsset 注册进 meta_type_library + 每格元对象给颜色
#   · 绘制循环必须复用原版王国模式那一份（行为与原版一致）
#   · 只许用公开 API：`zone_calculator` 字段是 internal（取不到），必须用
#     GetComponentInChildren<ZoneCalculator>()（原版自己就是这么赋值的）
#   · 开关必须持久化 + 世界就绪恢复 + 受控制力门控
#   · 两个 Harmony 前缀：关掉时完全放行（return true）
$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
$utf8 = New-Object System.Text.UTF8Encoding($false)

function Read-S([string]$rel) {
    $p = Join-Path $Root $rel
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { return $null }
    return [System.IO.File]::ReadAllText($p, $utf8)
}

function Strip-Comments([string]$s) {
    if ($s -eq $null) { return $null }
    $s = [regex]::Replace($s, '(?s)/\*.*?\*/', '')
    return ($s -replace '(?m)//.*$', '')
}

$mode   = Read-S 'Core\ControlMapMode.cs'
$patch  = Read-S 'Core\Patches\PatchControlMapMode.cs'
$legend = Read-S 'UI\ControlMapLegend.cs'
$side   = Read-S 'UI\SideBar.cs'
$ui     = Read-S 'UI\EconomyUI.cs'
$save   = Read-S 'Core\NationSave.cs'
$inst   = Read-S 'Core\PatchInstaller.cs'
$doc    = Read-S 'docs\patches.md'
$prefs  = Read-S 'Services\UiPrefs.cs'
$iconPath = Join-Path $Root 'Icons\controlmap.png'
$locDir = Join-Path $Root 'Locales'

foreach ($pair in @(@('Core\ControlMapMode.cs', $mode), @('Core\Patches\PatchControlMapMode.cs', $patch),
                    @('UI\ControlMapLegend.cs', $legend), @('UI\SideBar.cs', $side),
                    @('UI\EconomyUI.cs', $ui), @('Core\NationSave.cs', $save),
                    @('Core\PatchInstaller.cs', $inst), @('docs\patches.md', $doc),
                    @('Services\UiPrefs.cs', $prefs))) {
    if ([string]::IsNullOrEmpty($pair[1])) { Write-Host "CONTROL_MAP_RED: missing-source: $($pair[0])"; exit 1 }
}
if (-not (Test-Path -LiteralPath $iconPath -PathType Leaf)) { Write-Host 'CONTROL_MAP_RED: missing-icon: Icons\controlmap.png'; exit 1 }

# 旧实现必须彻底废弃（用户明确要求推倒重来）
if (Test-Path -LiteralPath (Join-Path $Root 'UI\ControlMapOverlay.cs') -PathType Leaf) {
    Write-Host 'CONTROL_MAP_RED: legacy-overlay-must-be-deleted'
    exit 1
}

function Get-Violation([string]$pMode, [string]$pPatch, [string]$pLegend, [string]$pSide,
                       [string]$pUi, [string]$pSave, [string]$pInst, [string]$pDoc, [string]$pPrefs) {
    $m = Strip-Comments $pMode
    $pt = Strip-Comments $pPatch
    $lg = Strip-Comments $pLegend
    $sd = Strip-Comments $pSide
    $eu = Strip-Comments $pUi
    $sv = Strip-Comments $pSave
    $pi = Strip-Comments $pInst
    $dc = $pDoc
    $pf = Strip-Comments $pPrefs

    if ($m -match 'new Texture2D|Sprite\.Create|AddComponent<SpriteRenderer>|sortingOrder|sortingLayer') {
        return 'must-not-build-its-own-texture-or-renderer'
    }
    if ($m -match 'tiles_list|Texture2DStorage') { return 'must-not-use-internal-render-helpers' }

    if ($m -notmatch 'AssetManager\.meta_type_library\.add\(asset\)') { return 'must-register-a-metatype-asset' }
    if ($m -notmatch 'AssetManager\.meta_type_library\.get\(AssetId\)') { return 'asset-registration-must-be-idempotent' }
    if ($m -notmatch 'asset\.map_mode = MetaTypeId;') { return 'asset-must-declare-its-map-mode' }
    if ($m -notmatch 'internal const int MetaTypeRaw = 221;') { return 'map-mode-id-must-be-free-and-documented' }
    if ($m -notmatch 'class ControlMapMetaObject : IMetaObject') { return 'must-provide-a-meta-object' }
    if ($m -notmatch 'public ColorAsset getColor\(\)') { return 'meta-object-must-supply-the-color' }
    if ($m -notmatch 'ColorAsset\.tryMakeNewColorAsset\(pHex\)') { return 'must-make-colors-through-ColorAsset' }
    if ($m -notmatch 'public bool hasCities\(\) => false;') { return 'meta-object-must-carry-no-cities' }
    if ($m -notmatch 'public bool hasKingdoms\(\) => false;') { return 'meta-object-must-carry-no-kingdoms' }
    if ($m -notmatch 'asset\.tile_get_metaobject_0 = GetMetaForZone;') { return 'must-supply-the-per-zone-getter' }
    # 【2026-10-18 实机崩溃】原版 NameplateManager 每帧按 MetaType **索引**名牌字典，
    # 我们的模式没登记名牌就每帧 KeyNotFoundException（地图什么都画不出来）
    if ($m -notmatch 'RegisterNameplate\(\);') { return 'must-register-a-nameplate-for-the-mode' }
    # 【2026-10-18 实机 NRE】不许设 option_id：原版 Zones.getMapMetaAsset() 会对 option_id 非空的
    # 资产做 options_library.get(...).isActive()，没注册 option 资产就 NRE（Zones.cs:56）
    if ($m -notmatch 'asset\.option_id = null;') { return 'must-not-declare-an-unregistered-option-id' }
    # 【2026-10-18 实机 NRE×352 + ×227】原版**直接调用**这些回调（`?.` 只护资产不护委托）：
    # 空委托 = 每帧 NullReferenceException。AW3 全设了，我们也必须全设。
    foreach ($cb in @('get_selected = () => null;', 'check_cursor_highlight = (pMetaTypeAsset, pTile, pAsset) => { };',
                      'check_cursor_tooltip = (pZone, pAssetValue, pOption) => false;',
                      'cursor_tooltip_action = pType => { };', 'dynamic_zones = () => { };',
                      'window_action_clear = () => { };', 'click_action_zone = (pTile, pPower) => false;')) {
        if ($m -notmatch [regex]::Escape($cb)) { return "must-set-asset-callback: $cb" }
    }
    if ($m -match 'asset\.option_id = OptionId;') { return 'must-not-declare-an-unregistered-option-id' }
    if ($m -notmatch 'lib\.map_modes_nameplates\[MetaTypeId\] = plate;') { return 'nameplate-must-be-indexed-by-our-metatype' }
    if ($m -notmatch 'action_main = NoopNameplate,') { return 'nameplate-action-must-be-a-noop' }
    if ($m -notmatch 'private static void NoopNameplate\(NameplateManager pManager, NameplateAsset pAsset\) \{ \}') {
        return 'noop-nameplate-must-match-the-delegate-signature'
    }
    if ($m -notmatch 'asset\.draw_zones = MetaTypeLibrary\.kingdom != null \? MetaTypeLibrary\.kingdom\.draw_zones : null;') {
        return 'must-reuse-the-vanilla-zone-draw-loop'
    }

    if ($m -match 'zone_calculator') { return 'must-not-touch-the-internal-zone-calculator-field' }
    if ($m -notmatch 'World\.world\.GetComponentInChildren<ZoneCalculator>\(\)') { return 'must-reach-the-zone-calculator-publicly' }
    if ($m -notmatch 'calc\?\.dirtyAndClear\(\);') { return 'must-ask-the-vanilla-pipeline-to-redraw' }

    if ($m -notmatch 'UiPrefs\.ControlMapOn = _on;') { return 'toggle-must-persist-the-preference' }
    if ($m -notmatch 'internal static bool IsAllowed\(out string pReasonKey\)') { return 'must-expose-an-allow-check' }
    if ($m -notmatch 'if \(!cfg\.ControlEnabled\) \{ pReasonKey = "controlmap_disabled"; return false; \}') {
        return 'must-refuse-when-control-is-disabled'
    }
    if ($m -notmatch 'internal static void RestoreFromPrefs\(\)') { return 'must-restore-from-prefs' }
    if ($sv -notmatch 'ControlMapMode\.RestoreFromPrefs\(\);') { return 'restore-must-hook-the-world-ready-anchor' }
    if ($eu -match 'ControlMapMode\.RestoreFromPrefs\(\);') { return 'restore-must-not-be-only-in-initialize' }
    if ($eu -notmatch 'ControlMapMode\.Clear\(\);') { return 'world-unload-must-clear-the-mode' }
    if ($pf -notmatch 'ControlMapOn = dto\.ControlMapOn;') { return 'prefs-must-load-the-control-map-flag' }
    if ($pf -notmatch 'ControlMapOn = ControlMapOn,') { return 'prefs-must-save-the-control-map-flag' }

    if ($pt -notmatch 'typeof\(Zones\), "getCurrentMapBorderMode"') { return 'patch-must-hook-the-current-map-mode' }
    if ($pt -notmatch 'typeof\(MetaTypeAsset\), "getZoneOptionState"') { return 'patch-must-neutralize-the-option-state' }
    # 【2026-10-18 实机】原版 MetaTypeExtensions.AsString 对未知 MetaType 会刷 "missing option for : 221"
    # （AW3 同样补了这一处）
    if ($pt -notmatch 'typeof\(MetaTypeExtensions\), "AsString"') { return 'patch-must-name-our-metatype' }
    # 【2026-10-18 实机·关键】渲染真正读的是 Zones.getForcedMapMode()（ZoneCalculator → getMapMetaAsset），
    # 不接管它就永远按"玩家选中的地图模式权能"上色（表现为"开了没颜色"）
    if ($pt -notmatch 'typeof\(Zones\), "getForcedMapMode"') { return 'patch-must-take-over-the-forced-map-mode' }
    if ($pt -notmatch 'private static bool ForcedModePrefix\(ref MetaType __result\)') { return 'forced-mode-prefix-must-exist' }
    if ($pt -notmatch 'if \(\(int\)pType != ControlMapMode\.MetaTypeRaw\) return true;') { return 'asstring-patch-must-only-touch-our-metatype' }
    if ($pt -notmatch 'if \(!ControlMapMode\.IsOn\) return true;') { return 'patch-must-pass-through-when-off' }
    if ($pt -notmatch '__result = ControlMapMode\.MetaTypeId;') { return 'patch-must-return-our-map-mode' }
    if ($pt -notmatch 'if \(__instance\.id != ControlMapMode\.AssetId\) return true;') {
        return 'option-state-patch-must-only-touch-our-asset'
    }
    if ($pi -notmatch '\("PatchControlMapMode"') { return 'patch-must-be-registered-in-the-installer' }
    if ($dc -notmatch '(?m)^### \d+\. PatchControlMapMode') { return 'patch-must-be-documented' }

    if ($lg -notmatch 'ControlMapMode\.ColorFor\(vals\[i\]\)') { return 'legend-must-share-the-map-colors' }

    if ($sd -notmatch 'Id = "controlmap"') { return 'sidebar-must-expose-the-control-map' }
    if ($sd -notmatch 'Fire = \(\) => ControlMapMode\.Toggle\(\), IsOn = \(\) => ControlMapMode\.IsOn') {
        return 'control-map-entry-must-be-a-switch-on-the-mode'
    }
    if ($sd -notmatch 'LabelKey = "sidebar_controlmap"') { return 'control-map-entry-must-use-the-sidebar-label-key' }
    if ($sd -notmatch 'DescKey = "sidebar_controlmap_desc"') { return 'control-map-entry-must-use-the-sidebar-desc-key' }
    foreach ($k in @('sidebar_controlmap', 'sidebar_controlmap_desc', 'controlmap_title',
                     'controlmap_low', 'controlmap_mid', 'controlmap_high', 'controlmap_disabled')) {
        foreach ($lang in @('ch', 'zh_tw', 'en', 'ja', 'ru', 'de')) {
            $lp = Join-Path $locDir "$lang.json"
            if (-not (Test-Path -LiteralPath $lp -PathType Leaf)) { return "missing-locale: $lang.json" }
            $txt = [System.IO.File]::ReadAllText($lp, $utf8)
            if ($txt -notmatch ('"' + $k + '"\s*:')) { return "locale-key-missing: $lang/$k" }
        }
    }
    return ''
}

$violation = Get-Violation $mode $patch $legend $side $ui $save $inst $doc $prefs
if ($violation -ne '') { Write-Host "CONTROL_MAP_RED: $violation"; exit 1 }

$script:MutationCount = 0
function Test-Mutation([string]$Name, [string]$M, [string]$P, [string]$L, [string]$S, [string]$U,
                       [string]$V, [string]$I, [string]$D, [string]$F) {
    $v = Get-Violation $M $P $L $S $U $V $I $D $F
    if ($v -eq '') {
        Write-Host "CONTROL_MAP_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    Write-Host "MUTATION_RED_OK: $Name -> $v"
    $script:MutationCount++
}

Test-Mutation 'own-texture-reintroduced'   ($mode -replace 'internal static bool IsOn => _on;', 'internal static bool IsOn => _on; private static Texture2D _t = new Texture2D(1, 1);') $patch $legend $side $ui $save $inst $doc $prefs
Test-Mutation 'internal-tiles-list-used'   ($mode -replace 'internal static bool IsOn => _on;', 'internal static bool IsOn => _on; private static int _n = World.world.tiles_list.Length;') $patch $legend $side $ui $save $inst $doc $prefs
Test-Mutation 'asset-not-registered'       ($mode -replace 'AssetManager\.meta_type_library\.add\(asset\)', 'asset') $patch $legend $side $ui $save $inst $doc $prefs
Test-Mutation 'registration-not-idempotent' ($mode -replace 'AssetManager\.meta_type_library\.get\(AssetId\)', 'null') $patch $legend $side $ui $save $inst $doc $prefs
Test-Mutation 'map-mode-id-collides'       ($mode -replace 'internal const int MetaTypeRaw = 221;', 'internal const int MetaTypeRaw = 210;') $patch $legend $side $ui $save $inst $doc $prefs
Test-Mutation 'meta-object-gone'           ($mode -replace 'class ControlMapMetaObject : IMetaObject', 'class ControlMapMetaObject') $patch $legend $side $ui $save $inst $doc $prefs
Test-Mutation 'color-not-supplied'         ($mode -replace 'public ColorAsset getColor\(\)', 'public ColorAsset ColorX()') $patch $legend $side $ui $save $inst $doc $prefs
Test-Mutation 'meta-object-carries-cities' ($mode -replace 'public bool hasCities\(\) => false;', 'public bool hasCities() => true;') $patch $legend $side $ui $save $inst $doc $prefs
Test-Mutation 'meta-object-carries-kingdoms' ($mode -replace 'public bool hasKingdoms\(\) => false;', 'public bool hasKingdoms() => true;') $patch $legend $side $ui $save $inst $doc $prefs
Test-Mutation 'cursor-highlight-callback-missing' ($mode -replace 'asset\.check_cursor_highlight = \(pMetaTypeAsset, pTile, pAsset\) => \{ \};', '') $patch $legend $side $ui $save $inst $doc $prefs
Test-Mutation 'get-selected-callback-missing'   ($mode -replace 'asset\.get_selected = \(\) => null;', '') $patch $legend $side $ui $save $inst $doc $prefs
Test-Mutation 'unregistered-option-id'     ($mode -replace 'asset\.option_id = null;', 'asset.option_id = OptionId;') $patch $legend $side $ui $save $inst $doc $prefs
Test-Mutation 'nameplate-not-registered'   ($mode -replace 'RegisterNameplate\(\);', '') $patch $legend $side $ui $save $inst $doc $prefs
Test-Mutation 'nameplate-not-indexed'      ($mode -replace 'lib\.map_modes_nameplates\[MetaTypeId\] = plate;', '') $patch $legend $side $ui $save $inst $doc $prefs
Test-Mutation 'zone-getter-dropped'        ($mode -replace 'asset\.tile_get_metaobject_0 = GetMetaForZone;', '') $patch $legend $side $ui $save $inst $doc $prefs
Test-Mutation 'own-draw-loop-invented'     ($mode -replace 'asset\.draw_zones = MetaTypeLibrary\.kingdom != null \? MetaTypeLibrary\.kingdom\.draw_zones : null;', 'asset.draw_zones = MyOwnDraw;') $patch $legend $side $ui $save $inst $doc $prefs
Test-Mutation 'internal-calculator-field'  ($mode -replace 'var calc = World\.world\.GetComponentInChildren<ZoneCalculator>\(\);', 'var calc = World.world.zone_calculator;') $patch $legend $side $ui $save $inst $doc $prefs
Test-Mutation 'no-redraw-request'          ($mode -replace 'calc\?\.dirtyAndClear\(\);', '') $patch $legend $side $ui $save $inst $doc $prefs
Test-Mutation 'pref-not-persisted'         ($mode -replace 'UiPrefs\.ControlMapOn = _on;', '') $patch $legend $side $ui $save $inst $doc $prefs
Test-Mutation 'gate-removed'               ($mode -replace 'if \(!cfg\.ControlEnabled\) \{ pReasonKey = "controlmap_disabled"; return false; \}', '') $patch $legend $side $ui $save $inst $doc $prefs
Test-Mutation 'restore-not-at-world-ready' $mode $patch $legend $side $ui ($save -replace 'ControlMapMode\.RestoreFromPrefs\(\);', '') $inst $doc $prefs
Test-Mutation 'restore-in-initialize'      $mode $patch $legend $side ($ui + "`r`nControlMapMode.RestoreFromPrefs();") $save $inst $doc $prefs
Test-Mutation 'unload-leak'                $mode $patch $legend $side ($ui -replace 'ControlMapMode\.Clear\(\);', '') $save $inst $doc $prefs
Test-Mutation 'patch-not-installed'        $mode ($patch -replace 'typeof\(Zones\), "getCurrentMapBorderMode"', '') $legend $side $ui $save $inst $doc $prefs
Test-Mutation 'patch-does-not-pass-through' $mode ($patch -replace 'if \(!ControlMapMode\.IsOn\) return true;', 'if (false) return true;') $legend $side $ui $save $inst $doc $prefs
Test-Mutation 'forced-mode-not-taken-over'  $mode ($patch -replace 'typeof\(Zones\), "getForcedMapMode"', '') $legend $side $ui $save $inst $doc $prefs
Test-Mutation 'metatype-not-named'          $mode ($patch -replace 'typeof\(MetaTypeExtensions\), "AsString"', '') $legend $side $ui $save $inst $doc $prefs
Test-Mutation 'patch-hijacks-other-assets' $mode ($patch -replace 'if \(__instance\.id != ControlMapMode\.AssetId\) return true;', '') $legend $side $ui $save $inst $doc $prefs
Test-Mutation 'patch-not-registered'       $mode $patch $legend $side $ui $save ($inst -replace '\("PatchControlMapMode"', '("PatchControlMapModeX"') $doc $prefs
Test-Mutation 'patch-not-documented'       $mode $patch $legend $side $ui $save $inst ($doc -replace '### \d+\. PatchControlMapMode', '### 99. ControlMapPatch') $prefs
Test-Mutation 'legend-colors-diverge'      $mode $patch ($legend -replace 'ControlMapMode\.ColorFor\(vals\[i\]\)', 'Color.red') $side $ui $save $inst $doc $prefs
Test-Mutation 'entry-not-a-switch'         $mode $patch $legend ($side -replace 'Fire = \(\) => ControlMapMode\.Toggle\(\), IsOn = \(\) => ControlMapMode\.IsOn', 'Fire = () => ControlMapMode.Toggle()') $ui $save $inst $doc $prefs
Test-Mutation 'locale-key-dropped'         $mode $patch $legend ($side -replace 'DescKey = "sidebar_controlmap_desc"', 'DescKey = "sidebar_controlmap_desc_x"') $ui $save $inst $doc $prefs
Test-Mutation 'prefs-load-drops-the-flag'  $mode $patch $legend $side $ui $save $inst $doc ($prefs -replace 'ControlMapOn = dto\.ControlMapOn;', '')
Test-Mutation 'prefs-save-drops-the-flag'  $mode $patch $legend $side $ui $save $inst $doc ($prefs -replace 'ControlMapOn = ControlMapOn,', '')

Write-Host ("CONTROL_MAP_OK: green anchors + " + $script:MutationCount + " mutations RED")
exit 0
