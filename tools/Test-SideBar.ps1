param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 【W6 · 侧栏式 UI】v1 2026-10-18 ／ v2 2026-10-18（用户选定后重写）
#   ／ v3 2026-10-19（竖直滚动：手机太小 ⇒ 加滚动条，ui_scale 可以继续加大）
#   ／ v4 2-B 2026-11（用户第 7 条「那就允许并存」：互斥收窄成"面板类互斥、常驻类可并存"）
#
# 用户 v1 原话：「把现在分散的入口收敛成屏幕右侧的一条竖列按钮条」：
#   ① 点开、再点收回；② 点别的直接切换；③ 竖列贴屏幕右侧。
# 用户 v2 原话（看图后）：「效果不错，有点小，而且没有动画，我是想适配手机和电脑的，
#   同时减少 tab 内的按钮」，并选定：
#   · 尺寸 1-C 图标化大按钮（40px 图标 + 文字）
#   · 动画 2-B 切换面板交叉淡入 + 2-D 侧栏滑入
#   · 形态 3-B 可折叠（收起成细条 + 箭头，手机默认收起）
#   · tab 只留权能和模组设置，其他都放入侧栏
#   · 附加 分组 + 细分隔线、长按显示说明（手机没有 hover）
#   · 手机：模组已实测可直接在手机上跑
#
# 契约（逐条断言，每条都有对应变异证明它真的会红）：
#   【v4 改】面板类（内阁/富豪榜/事件流/国家选择/设置）互斥：至多一个可见、点同一个收回、点别的切换；
#           常驻类（HUD / 城市面板 / 王国面板 / 控制力图例）**不参与互斥**：可与任意面板并存，
#           开关它只影响它自己；常驻类开合写 UiPrefs（读档/重启恢复）。
#           为什么改：全互斥 ⇒「看数据(HUD)」与「下命令(内阁)」不能共存，对扮演国家领导人是致命的。
#   其余不变：右侧锚点 / 高亮同步（含 X·Esc 回流）/ 单一 TogglePanel 入口 /
#   图标化（原版或自有图标可解析）/ 手机-桌面双档尺寸 + 安全区 / 可折叠（手机默认收起）/
#   动画只走 UIFx 且可关（关掉立刻落终态）/ 分组细线 / 长按说明且长按抑制点击 /
#   设置窗口可开 / tab 已精简为「权能 + 模组设置」/ 六语言键齐备 /
#   【v3】竖直滚动：视口 + 掩码 + 只竖不横 + Clamped + 视口高按画布夹住 + 滚动条可见性由内容高驱动
#         （构建时算一次，**不得每帧算**）+ 滚动条素材取本体 + 拖动滚动不误触条目 / 收起滑视口。
# ─────────────────────────────────────────────────────────────────────────────

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)

function Read-T([string]$rel) {
    $p = Join-Path $Root $rel
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { return $null }
    return [System.IO.File]::ReadAllText($p, $utf8)
}

$side = Read-T 'UI\SideBar.cs'
$ui = Read-T 'UI\EconomyUI.cs'
$fw = Read-T 'UI\FloatingWindow.cs'
$fx = Read-T 'UI\UIFx.cs'
$set = Read-T 'UI\SettingsWindow.cs'
$prefs = Read-T 'Services\UiPrefs.cs'
$kw = Read-T 'Core\KingdomWindowIntegration.cs'
foreach ($pair in @(@('SideBar.cs', $side), @('EconomyUI.cs', $ui), @('FloatingWindow.cs', $fw),
                    @('UIFx.cs', $fx), @('SettingsWindow.cs', $set), @('UiPrefs.cs', $prefs),
                    @('KingdomWindowIntegration.cs', $kw))) {
    if ([string]::IsNullOrWhiteSpace($pair[1])) { Write-Host "SIDEBAR_RED: missing $($pair[0])"; exit 1 }
}

$LangFiles = @('ch.json', 'zh_tw.json', 'en.json', 'ja.json', 'ru.json', 'de.json')
$langs = @{}
foreach ($lf in $LangFiles) { $langs[$lf] = Read-T ('Locales\' + $lf) }

$IconDir = Join-Path $Root 'Icons'
$ModIcons = @('reset', 'settings', 'chevron', 'chevron_right')

function Strip-Comments([string]$s) {
    $s = [regex]::Replace($s, '(?s)/\*.*?\*/', '')
    return ($s -replace '(?m)//.*$', '')
}

# 取一个成员方法的**方法体**（从签名到它自己的闭合花括号），而不是"签名后 N 个字符"：
# 固定窗口会把下一个方法一起吞进来，导致"这个方法里出现了别人的标识符"这类误判
# （2-B 就踩到：HideExclusiveInternal 的 500 字符窗口吃掉了 HideResidentsInternal 的 ResidentPanels）。
function Get-MethodBody([string]$src, [string]$sig) {
    if ([string]::IsNullOrEmpty($src) -or [string]::IsNullOrEmpty($sig)) { return '' }
    $i = $src.IndexOf($sig)
    if ($i -lt 0) { return '' }
    $m = [regex]::Match($src.Substring($i), '(?s)^.*?\n        \}')
    if (-not $m.Success) { return $src.Substring($i) }
    return $m.Value
}

function Get-Violation {
    param([string]$Side, [string]$Ui, [string]$Fw, [string]$Fx, [string]$Set, [string]$Prefs,
          [string]$Kw, [hashtable]$Langs, [string]$IconDir)

    # ── ① 状态源 + 两类集合（【2-B · v4】面板类互斥 / 常驻类可并存）──
    # 用户第 7 条需求「那就允许并存」：原先全部面板互斥 ⇒「看数据(HUD)」与「下命令(内阁)」不能共存。
    # 新契约：ExclusivePanels（内阁/富豪榜/事件流/国家选择/设置）互斥；ResidentPanels（HUD 等）不参与。
    if ($Side -notmatch 'private static SideBarPanel _current = SideBarPanel\.None;') { return 'single-state-source-missing' }
    if ($Ui -match 'private static SideBarPanel') { return 'economyui-must-not-keep-its-own-state' }

    # 1a) 两个集合必须真实存在，且**互不交叉**（常驻类混进互斥集合 = 退回全互斥）
    $exSet = [regex]::Match($Side, '(?s)ExclusivePanels\s*=\s*\{([^}]*)\}')
    if (-not $exSet.Success) { return 'exclusive-panel-set-missing' }
    $exBody = $exSet.Groups[1].Value
    foreach ($p in @('SideBarPanel\.Cabinet', 'SideBarPanel\.RichList', 'SideBarPanel\.Events',
                     'SideBarPanel\.NationPick', 'SideBarPanel\.Settings')) {
        if ($exBody -notmatch $p) { return "exclusive-set-must-include: $p" }
    }
    if ($exBody -match 'SideBarPanel\.Hud') { return 'resident-hud-must-not-be-in-the-exclusive-set' }
    $rsSet = [regex]::Match($Side, '(?s)ResidentPanels\s*=\s*\{([^}]*)\}')
    if (-not $rsSet.Success) { return 'resident-panel-set-missing' }
    if ($rsSet.Groups[1].Value -notmatch 'SideBarPanel\.Hud') { return 'hud-must-be-in-the-resident-set' }
    if ($rsSet.Groups[1].Value -match 'SideBarPanel\.Cabinet') { return 'exclusive-panels-must-not-be-resident' }
    # 判定函数必须真的遍历各自的集合（恒真/恒假都不行）
    if ($Side -notmatch '(?s)internal static bool IsResident\(SideBarPanel pId\)\s*\{[^}]*ResidentPanels\[i\] == pId') { return 'isresident-must-read-the-resident-set' }
    if ($Side -notmatch '(?s)internal static bool IsExclusive\(SideBarPanel pId\)\s*\{[^}]*ExclusivePanels\[i\] == pId') { return 'isexclusive-must-read-the-exclusive-set' }

    # 1b) ShowPanel：常驻类只显示自己；面板类先收掉其它面板类再开目标
    $showIdx = $Side.IndexOf('internal static void ShowPanel(')
    if ($showIdx -lt 0) { return 'showpanel-missing' }
    $showBody = $Side.Substring($showIdx, [Math]::Min(1600, $Side.Length - $showIdx))
    $brIdx = $showBody.IndexOf('if (IsResident(pId))')
    if ($brIdx -lt 0) { return 'showpanel-must-branch-on-resident' }
    if ($showBody.IndexOf('ShowResident(pId);') -lt 0) { return 'showpanel-must-show-residents' }
    $hideIdx = $showBody.IndexOf('HideExclusiveInternal();')
    $openIdx = $showBody.IndexOf('w.Show();')
    if ($hideIdx -lt 0 -or $openIdx -lt 0) { return 'showpanel-must-hide-other-panels-and-open-target' }
    if ($hideIdx -gt $openIdx) { return 'showpanel-must-hide-before-show' }
    # 常驻分支里不得出现"关别人"的调用（并存契约的正面断言）
    if ($brIdx -ge 0 -and $hideIdx -gt $brIdx) {
        $resBranch = $showBody.Substring($brIdx, $hideIdx - $brIdx)
        if ($resBranch -match 'HideAllInternal\(\)|HideResident\(') { return 'showing-a-resident-must-not-close-others' }
    }

    # 1c) TogglePanel：常驻类先分流（只动自己）；面板类再点同一个才收回
    $toggleIdx = $Side.IndexOf('internal static void TogglePanel(')
    if ($toggleIdx -lt 0) { return 'togglepanel-missing' }
    $toggleBody = $Side.Substring($toggleIdx, [Math]::Min(700, $Side.Length - $toggleIdx))
    if ($toggleBody -notmatch 'if \(IsResident\(pId\)\) \{ ToggleResident\(pId\); return; \}') { return 'toggle-must-handle-residents-first' }
    if ($toggleBody -notmatch '(?s)if \(_current == pId\) \{ HideExclusive\(\); return; \}') { return 'toggle-must-close-the-exclusive-panel-on-second-click' }
    if ($toggleBody -notmatch 'ShowPanel\(pId\);') { return 'toggle-must-switch-to-other-panels' }

    # 1d) 两条 hide 路径必须**不交叉**；关一个常驻类不得顺手关别人
    $hideExBody = Get-MethodBody $Side 'private static void HideExclusiveInternal()'
    if ([string]::IsNullOrEmpty($hideExBody)) { return 'hideexclusiveinternal-missing' }
    if ($hideExBody -notmatch 'w\.IsVisible\) w\.Hide\(\);') { return 'hideexclusive-must-hide-visible-panels' }
    if ($hideExBody -notmatch '_current = SideBarPanel\.None;') { return 'hideexclusive-must-reset-state' }
    if ($hideExBody -match 'SideBarPanel\.Hud|ResidentPanels') { return 'hideexclusive-must-not-touch-residents' }
    $hideResBody = Get-MethodBody $Side 'private static void HideResidentsInternal()'
    if ([string]::IsNullOrEmpty($hideResBody)) { return 'hideresidentsinternal-missing' }
    if ($hideResBody -notmatch 'ResidentPanels\[i\]') { return 'hideresidents-must-walk-the-resident-set' }
    if ($hideResBody -match 'HideExclusiveInternal\(\)|HideAllInternal\(\)|_current = SideBarPanel\.None') { return 'hideresidents-must-not-touch-exclusive-panels' }
    $hidOneBody = Get-MethodBody $Side 'private static void HideResident(SideBarPanel pId)'
    if ([string]::IsNullOrEmpty($hidOneBody)) { return 'hideresident-missing' }
    if ($hidOneBody -match 'HideExclusiveInternal\(\)|HideAllInternal\(\)|HideResidentsInternal\(\)') { return 'hiding-one-resident-must-not-touch-others' }

    # 1e) IsOpen 两类分流：常驻看窗口可见性，面板类看互斥状态
    if ($Side -notmatch '(?s)internal static bool IsOpen\(SideBarPanel pId\)[\s\S]{0,600}?if \(IsResident\(pId\)\) return visible;') { return 'isopen-must-treat-residents-by-window-visibility' }
    if ($Side -notmatch '_current == pId && visible') { return 'isopen-must-read-the-exclusive-state' }

    # 1f) 常驻类开合必须持久化（UiPrefs 读写成对，否则"关掉重启又开"）
    if ($Prefs -notmatch 'internal static bool ResidentHud') { return 'ui-prefs-must-store-resident-hud' }
    if ($Prefs -notmatch 'ResidentHud = dto\.ResidentHud;') { return 'ui-prefs-must-load-the-resident-state' }
    if ($Prefs -notmatch 'ResidentHud = ResidentHud,') { return 'ui-prefs-must-save-the-resident-state' }
    if ($Prefs -notmatch 'public bool ResidentHud \{ get; set; \} = true;') { return 'resident-hud-default-must-be-on' }
    if ($Prefs -notmatch 'internal static bool CityPanelAuto') { return 'ui-prefs-must-store-city-panel-auto' }
    if ($Prefs -notmatch 'internal static bool KingdomPanelAuto') { return 'ui-prefs-must-store-kingdom-panel-auto' }
    if ($Side -notmatch 'UiPrefs\.ResidentHud = pOn;') { return 'sidebar-must-persist-the-resident-toggle' }
    if ($Side -notmatch 'UiPrefs\.ResidentHud != hud\.IsVisible') { return 'sidebar-must-restore-the-resident-state' }
    if ($Side -notmatch 'UiPrefs\.CityPanelAuto = CitySidePanel\.AutoMode;') { return 'sidebar-must-persist-city-panel-auto' }
    if (-not $Side.Contains('ScrollWindow.showWindow("kingdom")')) { return 'kingdom-panel-button-must-open-native-window' }
    if (-not $Side.Contains('ScrollWindow.isCurrentWindow("kingdom")')) { return 'kingdom-panel-button-state-must-follow-native-window' }

    # ── ② 右侧锚点（用户：竖列贴屏幕右侧）──
    if ($Side -notmatch 'rt\.anchorMin = new Vector2\(1f, 0\.5f\);') { return 'sidebar-must-anchor-right' }
    if ($Side -notmatch 'rt\.anchorMax = new Vector2\(1f, 0\.5f\);') { return 'sidebar-must-anchor-right-max' }
    if ($Side -notmatch 'rt\.pivot = new Vector2\(1f, 0\.5f\);') { return 'sidebar-must-pivot-right' }
    # 【v3 换锚点】内缩偏移现在挂在**视口**上（内容条改成视口内的滚动内容，坐标语义变了）；
    # 断言本身不删：侧栏必须离屏幕右缘内缩 (6 + 安全区)。
    if ($Side -notmatch '_scrollRoot\.anchoredPosition = new Vector2\(-\(6f \+ inset\), 0f\);') { return 'sidebar-must-offset-inward' }

    # ── ③ 高亮同步（含 X / Esc 关掉时）──
    if ($Side -notmatch 'Color c = on \? StateButton\.OnColor : StateButton\.OffColor;') { return 'highlight-must-use-state-colors' }
    if ($Side -notmatch 'if \(e\.Kind == SideBarKind\.Panel\) on = IsOpen\(e\.Panel\);') { return 'highlight-must-cover-panels' }
    if ($Side -notmatch 'else if \(e\.Kind == SideBarKind\.Switch\)') { return 'highlight-must-cover-switches' }
    $notifyBody = Get-MethodBody $Side 'internal static void NotifyClosed(FloatingWindow pWindow)'
    if ([string]::IsNullOrEmpty($notifyBody)) { return 'notifyclosed-missing' }
    if ($notifyBody -notmatch 'if \(_switching \|\| pWindow == null\) return;') { return 'notifyclosed-must-be-guarded' }
    # 【2-B】常驻类 / 面板类两条退出路径**各自**都要刷新高亮 ⇒ 至少两次（去掉任一条都必须红）
    if (([regex]::Matches($notifyBody, 'RefreshHighlight\(\);')).Count -lt 2) { return 'notifyclosed-must-refresh-highlight-on-every-exit-path' }
    if ($Fw -notmatch 'UI\.SideBar\.NotifyClosed\(this\);') { return 'floatingwindow-hide-must-notify-sidebar' }

    # ── ④ 单一入口 + tab 精简 ──
    if ($Side -notmatch 'btn\.onClick\.AddListener\(\(\) => OnEntryClicked\(pEntry\)\);') { return 'sidebar-button-must-route-through-onentryclicked' }
    if ($Side -notmatch '(?s)private static void OnEntryClicked\(Entry pEntry\)[\s\S]*?TogglePanel\(pEntry\.Panel\);') { return 'panel-entry-must-go-through-togglepanel' }
    if ($Ui -match 'Instance\?\.Toggle\(\)') { return 'panels-must-not-be-toggled-directly' }
    if ($Ui -notmatch 'SideBar\.EnsureBuilt\(\);') { return 'sidebar-must-be-built' }
    if ($Ui -notmatch 'SideBar\.Clear\(\);') { return 'sidebar-must-be-cleared-on-world-unload' }
    # 【2026-12-01 换锚点】旧内阁停用（SideBarPanel.Cabinet → null），入口统一为 CabinetV6Window.OpenForRoleplay()。
    # 契约不变：快捷键/国家窗口集成打开内阁必须走**唯一入口**，不许各自 new 一个窗口。
    if ($Kw -notmatch 'UI\.CabinetV6Window\.OpenForRoleplay\(\);') { return 'cabinet-entry-must-route-through-sidebar' }
    foreach ($gone in @('economy_toggle', 'economy_collect', 'economy_clear', 'economy_rich',
                        'economy_nation_pick', 'economy_city_panel', 'economy_kingdom_panel',
                        'economy_hud_reset', 'economy_events', 'economy_cycle_phase')) {
        if ($Ui -match [regex]::Escape($gone)) { return "tab-must-not-keep-moved-button: $gone" }
    }
    if ($Ui -notmatch 'CreateGodPowerButton\(\s*\r?\n?\s*KingdomPowers\.SuppressId') { return 'tab-must-keep-the-suppress-power' }
    if ($Ui -notmatch 'CreateGodPowerButton\(\s*\r?\n?\s*KingdomPowers\.AgitateId\b') { return 'tab-must-keep-the-incite-power' }
    # 【2026-10-18 实机事故】tab 精简时漏掉 `KingdomPowers.Register()`：按钮还在、点了没效果（用户报「镇压没了」）。
    # 契约：Register() 必须被调用，且**在建按钮之前**（资产没进权能库，按钮就是死的）。
    $regIdx = $Ui.IndexOf('KingdomPowers.Register();')
    $btnIdx = $Ui.IndexOf('CreateGodPowerButton(')
    if ($regIdx -lt 0) { return 'suppress-power-must-be-registered' }
    if ($btnIdx -lt 0 -or $regIdx -gt $btnIdx) { return 'power-must-be-registered-before-the-button' }
    if ($Ui -notmatch '"economy_settings"') { return 'tab-must-keep-the-settings-button' }
    if ($Ui -notmatch 'SettingsWindow\.Create\(\)') { return 'settings-window-must-be-created' }

    # ── ⑤ 图标化（1-C）：每个条目都要有图标，且图标能解析 ──
    $iconMatches = [regex]::Matches($Side, 'Icon = "([^"]+)"')
    # 【2026-10-18】改为"图标数必须等于条目数"：原先写死 >= 12，条目增到 13 后
# "删掉某个条目的图标"这类变异就不再敏感（少一个也仍 >= 12）。
    $entryCount = [regex]::Matches($Side, 'new Entry \{').Count
    if ($iconMatches.Count -ne $entryCount) { return "every-entry-must-have-an-icon (icons $($iconMatches.Count) / entries $entryCount)" }
    foreach ($m in $iconMatches) {
        $name = $m.Groups[1].Value
        if ($name.StartsWith('vanilla:')) {
            if ($name -notmatch '^vanilla:ui/Icons/icon[A-Za-z0-9]+$') { return "vanilla-icon-path-looks-wrong: $name" }
        } else {
            $png = Join-Path $IconDir ($name + '.png')
            if (-not (Test-Path -LiteralPath $png -PathType Leaf)) { return "mod-icon-missing-on-disk: $name" }
        }
    }
    foreach ($ic in $ModIcons) {
        if (-not (Test-Path -LiteralPath (Join-Path $IconDir ($ic + '.png')) -PathType Leaf)) { return "mod-icon-missing-on-disk: $ic" }
    }
    if ($Side -notmatch 'img\.preserveAspect = true;') { return 'icons-must-preserve-aspect' }
    if ($Side -notmatch 'if \(s != null\) \{ _cache\[pName\] = s; return s; \}') { return 'icon-failure-must-degrade-to-text-only' }

    # ── ⑥ 双档尺寸 + 安全区（适配手机和电脑）──
    if ($Side -notmatch 'internal static bool IsPhoneTier\(\)') { return 'phone-tier-detection-missing' }
    if ($Side -notmatch 'if \(Screen\.dpi >= 250f\) return true;') { return 'phone-tier-must-use-dpi' }
    if ($Side -notmatch 'private const float PhoneButtonW = 120f, PhoneButtonH = 48f, PhoneIcon = 40f') { return 'phone-tier-sizes-missing' }
    if ($Side -notmatch 'private const float DeskButtonW = 96f,\s*DeskButtonH = 40f,\s*DeskIcon = 32f') { return 'desk-tier-sizes-missing' }
    if ($Side -notmatch 'private static float SafeRightInset\(\)') { return 'safe-area-missing' }
    if ($Side -notmatch 'var sa = Screen\.safeArea;') { return 'safe-area-must-read-Screen.safeArea' }
    if ($Side -notmatch 'float inset = SafeRightInset\(\);') { return 'safe-area-must-be-applied' }

    # ── ⑦ 可折叠（手机默认收起）──
    if ($Side -notmatch 'internal static void SetCollapsed\(bool pCollapsed\)') { return 'collapse-api-missing' }
    if ($Side -notmatch 'internal static void ToggleCollapsed\(\)') { return 'collapse-toggle-missing' }
    if ($Side -notmatch 'if \(_strip != null\) _strip\.SetActive\(_collapsed\);') { return 'collapse-must-show-the-strip' }
    if ($Side -notmatch '_collapsed = UiPrefs\.ResolveStartCollapsed\(phone\);') { return 'collapse-default-must-come-from-prefs' }
    if ($Prefs -notmatch 'return pIsPhone && SideBarCollapsedOnPhone;') { return 'phone-must-default-to-collapsed' }
    if ($Side -notmatch 'internal static bool Collapsed') { return 'collapse-state-must-be-readable' }

    # ── ⑧ 动画：只走 UIFx，且可关（关掉立刻落终态）──
    if ($Fx -notmatch 'internal static bool AnimationsEnabled = true;') { return 'animation-switch-missing' }
    # 【2026-10-18 用户要求】面板一律从右侧滑入滑出：起点必须在屏幕外、终点是它自己的位置、
    # 位移必须按"画布右边缘 − 面板左边缘"算（各窗口 anchor/pivot 不同，手写加减会算错）。
    if ($Fx -notmatch '(?s)internal static void SlideInFromRight\(RectTransform pPanel, float pRestX, Action pOnDone = null\)') { return 'slide-in-must-take-the-resting-position' }
    if ($Fx -notmatch '(?s)internal static void SlideOutToRight\(RectTransform pPanel, float pRestX, Action pOnDone = null\)') { return 'slide-out-must-take-the-resting-position' }
    if ($Fx -notmatch 'internal static float OffScreenDeltaX\(RectTransform pPanel\)') { return 'slide-must-compute-the-offscreen-distance' }
    if ($Fx -notmatch 'canvasRt\.rect\.xMax - leftX') { return 'slide-distance-must-use-the-canvas-right-edge' }
    if ($Fx -notmatch '(?s)Run\(SlideXCo\(pPanel, pRestX \+ dist, pRestX, pOnDone') { return 'slide-in-must-start-offscreen' }
    if ($Fx -notmatch '(?s)Run\(SlideXCo\(pPanel, pRestX, pRestX \+ dist,') { return 'slide-out-must-end-offscreen' }
    if ($Fx -notmatch '(?s)SlideInFromRight\(RectTransform pPanel[^{]*\{(?:(?!internal static void).)*?if \(!AnimationsEnabled\)') { return 'slide-in-must-land-instantly-when-disabled' }
    if ($Fx -notmatch '(?s)SlideOutToRight\(RectTransform pPanel[^{]*\{(?:(?!internal static void).)*?if \(!AnimationsEnabled\)') { return 'slide-out-must-land-instantly-when-disabled' }
    # 不许拿「当前位置」当终点：收回动画没跑完就又打开时会滑到错位置（停靠位置必须由窗口自己记住）
    if ($Fx -match 'float restX = pPanel\.anchoredPosition\.x;') { return 'slide-must-not-guess-the-resting-position' }
    if ($Fw -notmatch 'protected float _restingX;') { return 'window-must-remember-its-resting-position' }
    if ($Fw -notmatch 'CaptureRestingX\(\);') { return 'window-must-capture-its-resting-position' }
    # 2026-12-08: polish renamed the local `rect` to `_panelRect`; regex accepts any identifier.
    # Direction stays ToRight (the floating-window base keeps its own slide direction).
    if ($Fw -notmatch 'UIFx\.SlideOutToRight\([A-Za-z_]+, _restingX,') { return 'window-hide-must-slide-out-to-the-right' }
    if ($Fx -notmatch '(?s)if \(!AnimationsEnabled\)\s*\{\s*pGroup\.alpha = 0f;\s*if \(pOnDone != null\) pOnDone\(\);\s*return;\s*\}') { return 'fadeout-must-land-instantly-when-disabled' }
    if ($Fx -notmatch '(?s)if \(!AnimationsEnabled\)\s*\{\s*pRect\.anchoredPosition = new Vector2\(pToX, pRect\.anchoredPosition\.y\);\s*if \(pOnDone != null\) pOnDone\(\);\s*return;\s*\}') { return 'slide-must-land-instantly-when-disabled' }
    if ($Fx -notmatch 'Time\.unscaledDeltaTime') { return 'animations-must-use-unscaled-time' }
    # 【2026-10-18 实机事故】淡入若从"当前 alpha"补间，首次显示时 alpha=1 ⇒ 补间 1→1 = 没有任何动画
    # （用户报「面板和内阁没有动画」）。契约：起点写死。
    if ($Fx -notmatch 'internal const float FadeInStartAlpha = 0f;') { return 'fadein-start-alpha-must-be-fixed' }
    if ($Fx -notmatch 'internal const float FadeInStartScale = 0\.96f;') { return 'fadein-start-scale-must-be-fixed' }
    if ($Fx -notmatch 'float startAlpha = FadeInStartAlpha;') { return 'fadein-must-not-tween-from-current-alpha' }
    if ($Fx -notmatch 'pGroup\.alpha = startAlpha;') { return 'fadein-must-apply-the-start-alpha' }
    if ($Fw -notmatch 'UIFx\.SlideInFromRight\(_panelRect, _restingX\);') { return 'window-show-must-slide-in-from-the-right' }
    if ($Fw -notmatch 'SlideOutThenHide\(\);') { return 'window-hide-must-slide-out-to-the-right' }
    if ($Fw -notmatch 'if \(!_visible && root != null\) root\.SetActive\(false\);') { return 'fadeout-callback-must-recheck-visibility' }
    # 【v3 换锚点】收起动画作用在**视口**上（视口才是"看得见的那块面板"；滑内容条会被掩码裁成"擦除"）；
    # 断言本身不删：收起必须走动画（UIFx.SlideX），不能瞬移。
    if ($Side -notmatch 'UIFx\.SlideX\(_scrollRoot, fromX, targetX\);') { return 'sidebar-collapse-must-slide' }
    if ($Set -notmatch 'UIFx\.AnimationsEnabled = UiPrefs\.Animations;') { return 'settings-must-drive-the-animation-switch' }

    # ── ⑨ 分组细线 ──
    if ($Side -notmatch 'internal int Group;') { return 'entries-must-declare-a-group' }
    if ($Side -notmatch 'dimg\.color = UIStyles\.DividerGold;') { return 'groups-must-be-separated-by-a-divider' }
    $groupCount = ([regex]::Matches($Side, 'Group = [0-9]')).Count
    if ($groupCount -lt 12) { return "every-entry-must-declare-its-group (found $groupCount)" }
    if (([regex]::Matches($Side, 'Group = 0')).Count -lt 4) { return 'panel-group-must-exist' }
    if (([regex]::Matches($Side, 'Group = 1')).Count -lt 3) { return 'nation-group-must-exist' }
    if (([regex]::Matches($Side, 'Group = 2')).Count -lt 5) { return 'system-group-must-exist' }

    # ── ⑩ 长按说明（手机没有 hover）+ 长按抑制点击 ──
    if ($Side -notmatch 'internal sealed class SideBarButtonFx : MonoBehaviour, IPointerDownHandler') { return 'long-press-component-missing' }
    if ($Side -notmatch 'private const float LongPressSeconds = 0\.6f;') { return 'long-press-duration-missing' }
    if ($Side -notmatch 'if \(SideBarButtonFx\.ConsumeLongPress\(pEntry\.Id\)\) return;') { return 'long-press-must-suppress-the-click' }
    if ($Side -notmatch 'internal static void ShowTip\(string pDescKey, RectTransform pButton\)') { return 'long-press-must-show-a-tip' }
    if ($Side -notmatch 'if \(!SideBar\.IsPhoneTier\(\)\) SideBar\.ShowTip\(_descKey, transform as RectTransform\);') { return 'desktop-hover-must-also-show-the-tip' }
    if ($Side -notmatch 'if \(e\.Group != lastGroup\)') { return 'group-boundary-detection-missing' }
    # 【2026-10-18 用户反馈】「无法点击回收箭头，只有打开箭头」：
    # 收起态有展开箭头，展开态也必须有**对称的收回归入口**（顶部的收回按钮），否则只能进设置窗口。
    if ($Side -notmatch 'private static GameObject _collapseBtn;') { return 'expanded-sidebar-must-have-a-collapse-entry' }
    if ($Side -notmatch 'BuildCollapseButton\(bw, collapseH, pScale\);') { return 'collapse-button-must-be-built' }
    if ($Side -notmatch '(?s)private static void BuildCollapseButton[\s\S]{0,1200}?SetCollapsed\(true\)') { return 'collapse-button-must-collapse-the-bar' }
    if ($Side -notmatch '_collapseBtn\.SetActive\(!_collapsed\);') { return 'collapse-button-must-hide-when-collapsed' }
    if ($Side -notmatch 'float collapseH = 22f \* pScale;') { return 'collapse-button-must-be-counted-in-the-height' }
    # 【2026-10-18 用户截图：有些重合了】条目起点必须让出「收回」按钮那一行，否则两者重叠 (collapseH − padY)
    if ($Side -notmatch 'float y = total \* 0\.5f - padY - collapseH - gap;') { return 'entries-must-start-below-the-collapse-button' }
    # 【2026-10-18 用户截图：略微错位】纵向对齐：y 是"行的顶边"，按钮锚点是中心 ⇒ 必须减半个高度，
    # 否则首行顶边会高出背景板上沿 (bh/2 − padY)（桌面档约 38px，实机可见"按钮戳出背景板"）。
    if ($Side -notmatch 'BuildEntryButton\(e, bw, bh, icon, label, pScale, y - bh \* 0\.5f\);') { return 'entry-row-must-convert-top-edge-to-center' }
    if ($Side -notmatch 'rt\.offsetMin = new Vector2\(PadX \* scale, y - bh \* 0\.5f\);') { return 'entry-button-must-follow-the-bar-inner-width' }
    if ($Side -notmatch 'rt\.anchoredPosition = new Vector2\(-\(6f \+ inset\), 0f\);') { return 'strip-must-share-the-bar-offset' }

    # ── ⑬ 【v3 · 2026-10-19】竖直滚动（用户：「侧边栏对于手机还是小，可以再加个滚动条吗，
    #        这样 ui 大小就可以继续增加而不用担心按键被放在框外了」）──
    if ($Side -notmatch 'private static RectTransform _scrollRoot;') { return 'scroll-viewport-missing' }
    # 视口必须同时有 ScrollRect 与 RectMask2D：没有掩码 ⇒ 滚出视口的条目还画在屏幕外/压在别处
    if ($Side -notmatch 'typeof\(ScrollRect\), typeof\(RectMask2D\)') { return 'scroll-viewport-must-mask-and-scroll' }
    if ($Side -notmatch 'sr\.content = _bar;') { return 'scroll-rect-must-drive-the-bar' }
    if ($Side -notmatch 'sr\.viewport = _scrollRoot;') { return 'scroll-rect-must-use-the-viewport' }
    if ($Side -notmatch 'sr\.horizontal = false;\s*\r?\n\s*sr\.vertical = true;') { return 'sidebar-scroll-must-be-vertical-only' }
    # Clamped：允许把条目拖出可视范围又不回弹 ⇒ 条目会"漂"到框外再也点不到（用户要修的正是这个）
    if ($Side -notmatch 'ScrollRect\.MovementType\.Clamped') { return 'scroll-must-clamp-so-entries-cannot-be-lost' }
    if ($Side -notmatch 'sr\.scrollSensitivity = ') { return 'scroll-must-respond-to-the-wheel' }
    # 视口自己要有命中区（否则指针落在条目之间的空隙上，滚轮会去缩放地图）
    if ($Side -notmatch 'viewImg\.raycastTarget = true;') { return 'scroll-viewport-must-catch-the-wheel' }
    # 视口高必须被画布高夹住，否则"UI 放大"就又把条目推出屏幕（= 本轮要修的问题本身）
    if ($Side -notmatch 'float available = CanvasHeight\(\) - 2f \* verticalMargin;') { return 'viewport-must-leave-a-vertical-margin' }
    if ($Side -notmatch 'float viewH = Mathf\.Min\(total, available\);') { return 'viewport-height-must-be-clamped-to-the-screen' }
    if ($Side -notmatch '_bar\.sizeDelta = new Vector2\(0f, total\);') { return 'content-height-must-be-the-same-total' }
    if ($Side -notmatch 'private static float CanvasHeight\(\)') { return 'canvas-height-probe-missing' }
    # 【2026-10-19 修·ui_scale=3.0 侧栏比屏幕还高】画布高**不能**读 canvas.scaleFactor / 画布 rect：
    # Build() 每次都新建画布，而 CanvasScaler 下一帧才落值 —— 构建那一帧读到的永远是未缩放状态
    # （实机 [UnitDiag] `sf=1 rect=2560x1459`，而真实因子 1.342）⇒ available 高估 1.34 倍 ⇒
    # 夹过之后面板仍超屏：钉顶的「收回」行落到屏幕上方(y=-0.086)、最底部条目落到屏幕下方(y=1.014)。
    # 契约：必须**按 CanvasScaler 自己的配置复算**缩放因子（ScaleWithScreenSize + match/Expand/Shrink）。
    if ($Side -notmatch 'sc\.uiScaleMode == CanvasScaler\.ScaleMode\.ScaleWithScreenSize') { return 'canvas-height-must-recompute-the-scaler-factor' }
    if ($Side -notmatch 'float units = Screen\.height / \(sf > 0\.01f \? sf : 1f\);') { return 'canvas-height-must-divide-the-screen-by-that-factor' }
    if ($Side -match 'if \(_root != null && _root\.rect\.height > 1f\) return _root\.rect\.height;') { return 'canvas-height-must-not-trust-the-fresh-canvas-rect' }
    # 可视高度进构建键：窗口缩放/手机转屏后必须按新高度重算（否则滚动条按旧高度算 ⇒ 条目又跑出框）
    if ($Side -notmatch 'float canvasH = CanvasHeight\(\);') { return 'build-key-must-read-the-canvas-height' }
    if ($Side -notmatch 'Mathf\.Abs\(_builtCanvasH - canvasH\) < 1f') { return 'canvas-height-must-trigger-a-rebuild' }
    # 滚动条：存在、竖直、底部到顶部（值 1 = 顶部，与 ScrollRect 归一化位置一致）、接到 ScrollRect 上
    if ($Side -notmatch 'private static Scrollbar _scrollbar;') { return 'scrollbar-missing' }
    if ($Side -notmatch 'sc\.direction = Scrollbar\.Direction\.BottomToTop;') { return 'scrollbar-direction-must-be-bottom-to-top' }
    if ($Side -notmatch 'sr\.verticalScrollbar = _scrollbar;') { return 'scrollbar-must-drive-the-scroll-rect' }
    # 可见性由**内容高度**驱动（不是恒显/恒隐），且不超出时不占位；两条路径（构建 / 收起）都要管
    if ($Side -notmatch '_scrollNeeded = total > viewH \+ 0\.5f;') { return 'scrollbar-visibility-must-follow-the-content-height' }
    if ($Side -notmatch 'go\.SetActive\(_scrollNeeded && !_collapsed\);') { return 'scrollbar-must-auto-hide-when-content-fits' }
    if ($Side -notmatch '_scrollbarGo\.SetActive\(_scrollNeeded && !_collapsed\);') { return 'collapse-must-also-toggle-the-scrollbar' }
    # 外观取自本体（UI 风格规范）；取不到才回退纯色
    if ($Side -notmatch 'class SideBarScrollSkin') { return 'scrollbar-skin-probe-missing' }
    if ($Side -notmatch 'Resources\.Load\("windows/') { return 'scrollbar-skin-must-probe-the-base-game-prefab' }
    if ($Side -notmatch 'Sprite h = SideBarScrollSkin\.HandleSprite;') { return 'scrollbar-handle-must-use-the-vanilla-sprite' }
    if ($Side -notmatch '_handleColor = handleColor;') { return 'scrollbar-skin-must-take-the-base-game-colors' }
    # 触屏：拖动滚动（滑列表）不能顺手触发条目
    if ($Side -notmatch 'if \(SideBarButtonFx\.ConsumeDrag\(pEntry\.Id\)\) return;') { return 'scroll-drag-must-not-trigger-the-entry' }
    if ($Side -notmatch '_dragged\.Add\(_id\);') { return 'drag-release-must-set-the-suppression-flag' }
    # 判据必须是"**滚动内容真的动了**"：指针位移在合成/自动化输入下与真实光标不一致（会误判），
    # 且"内容没动"时不抑制点击 ⇒ 不改变侧栏原本的点击手感（Unity Button 也不因位移取消点击）。
    if ($Side -notmatch 'if \(!_moved && Mathf\.Abs\(SideBar\.ContentY\(\) - _downContentY\) > 1f\) _moved = true;') { return 'drag-must-be-detected-by-content-movement' }
    if ($Side -notmatch '_downContentY = SideBar\.ContentY\(\);') { return 'drag-baseline-must-be-captured-on-press' }
    if ($Side -notmatch 'internal static float ContentY\(\)') { return 'content-y-accessor-missing' }
    # 常驻 UI 性能纪律：侧栏本体不得有每帧布局回调（滚动条可见性只在构建/收起两个入口算）
    $sbStart = $Side.IndexOf('internal static class SideBar')
    $sbEnd = $Side.IndexOf('internal static class SideBarIcon')
    if ($sbStart -lt 0 -or $sbEnd -le $sbStart) { return 'sidebar-class-extent-unknown' }
    $sbBody = $Side.Substring($sbStart, $sbEnd - $sbStart)
    if ($sbBody -match 'void (Update|LateUpdate)\s*\(') { return 'resident-sidebar-must-not-recompute-every-frame' }

    # ── ⑪ 设置窗口 ──
    if ($Set -notmatch 'class SettingsWindow : FloatingWindow') { return 'settings-window-must-be-a-floating-window' }
    if ($Set -notmatch 'protected override string TitleKey => "settings_title";') { return 'settings-window-title-key-missing' }
    if ($Side -notmatch 'case SideBarPanel\.Settings: return SettingsWindow\.Instance;') { return 'settings-must-be-mapped-in-sidebar' }
    if ($Side -notmatch 'if \(pWindow is SettingsWindow\) return SideBarPanel\.Settings;') { return 'settings-must-be-identified-by-sidebar' }
    # 【2026-10-19 用户要求「把上限调成 3.0」】上限只换锚点（1.6f → 3.0f），断言本身不删：
    # 设置窗口必须能改 ui_scale，且**上限必须是 3.0**（改回 1.6 必须变红）。
    if ($Set -notmatch 'cfg\.UiScale = Mathf\.Clamp\(cfg\.UiScale \+ pDelta, 0\.8f, 3\.0f\);') { return 'settings-must-adjust-ui-scale-to-3.0' }
    if ($Set -notmatch 'SideBar\.EnsureBuilt\(\);') { return 'settings-must-rebuild-the-sidebar-after-scale-change' }
    # 侧栏自己也会钳一次（否则设置里调到 3.0、侧栏仍按 1.6 画）
    if ($Side -notmatch 'scale = Mathf\.Clamp\(scale, 0\.8f, 3\.0f\);') { return 'sidebar-must-honour-the-3.0-ui-scale-cap' }
    # 全部悬浮窗的字号/行高走 FloatingWindow.Fs()：它钳到 1.6 的话，用户调 3.0 面板纹丝不动
    # 【2-B 追平 2-A 重构】`Fs()` 的实现已搬到 `UI\WideKit.cs`（`UiScaleMax = 3.0f`），
    # FloatingWindow 只剩一行转发 ⇒ 断言同时接受"直接钳 3.0"与"转发到 WideKit"两种形态，
    # 但**不接受都没有**（那说明 3.0 上限这一层彻底断了）。
    if ($Fw -notmatch 'return size \* Mathf\.Clamp\(scale, 0\.8f, 3\.0f\);' -and
        $Fw -notmatch 'protected static float Fs\(float size\) => WideKit\.Fs\(size\);') { return 'floating-windows-must-honour-the-3.0-ui-scale-cap' }

    # ── ⑪·补 【2026-10-18 用户截图：挤一块了，略微错位】设置窗口必须参与布局 ──
    # 内容区是 VerticalLayoutGroup 且 childControlHeight=true ⇒ 子物体高度取 preferredHeight；
    # 裸 RectTransform 的 preferredHeight 为 0 ⇒ 行高塌成 0 ⇒ 文字互压、按钮错位（实机已复现）。
    if ($Set -notmatch 'new GameObject\("SettingRow", typeof\(RectTransform\),\s*\r?\n?\s*typeof\(HorizontalLayoutGroup\), typeof\(LayoutElement\)\)') { return 'settings-rows-must-participate-in-layout' }
    if ($Set -notmatch 'le\.preferredHeight = Fs\(30f\);') { return 'settings-rows-must-declare-preferred-height' }
    if ($Set -notmatch 'le\.preferredWidth = pWidth;') { return 'settings-buttons-must-declare-preferred-width' }
    if ($Set -match 'rt\.anchoredPosition = new Vector2\(x, 0f\);') { return 'settings-buttons-must-not-hand-place-themselves' }
    if ($Set -match 'AutoFitHeight => true') { return 'settings-window-must-scroll-instead-of-autofit' }
    if ($Set -notmatch 'private const float PanelHeight = 470f;') { return 'settings-panel-must-be-tall-enough-or-scroll' }

    # ── ⑫ 六语言键齐备（标签 + 长按说明 + 设置窗口 + tab 工具提示）──
    $need = @()
    foreach ($m in [regex]::Matches($Side, 'LabelKey = "([a-z_]+)"')) { $need += $m.Groups[1].Value }
    foreach ($m in [regex]::Matches($Side, 'DescKey = "([a-z_]+)"')) { $need += $m.Groups[1].Value }
    foreach ($m in [regex]::Matches($Set, 'UIHelpers\.L(?:f)?\("([a-z_]+)"')) { $need += $m.Groups[1].Value }
    $need += 'economy_settings', 'economy_settings_description'
    $need = @($need | Sort-Object -Unique)
    if ($need.Count -lt 24) { return "locale-key-derivation-looks-broken (found $($need.Count))" }
    foreach ($lf in $LangFiles) {
        $body = $Langs[$lf]
        if ([string]::IsNullOrWhiteSpace($body)) { return "locale-missing: $lf" }
        foreach ($k in $need) {
            if ($body -notmatch ('"' + [regex]::Escape($k) + '"\s*:')) { return "locale-key-missing: $lf/$k" }
        }
    }
    return ''
}

$v = Get-Violation (Strip-Comments $side) (Strip-Comments $ui) (Strip-Comments $fw) (Strip-Comments $fx) `
    (Strip-Comments $set) (Strip-Comments $prefs) (Strip-Comments $kw) $langs $IconDir
if ($v -ne '') { Write-Host "SIDEBAR_RED: $v"; exit 1 }
Write-Host 'SIDEBAR_GREEN: 右侧竖列 + 面板类互斥/常驻类可并存 + toggle/切换 + 高亮回流 + 单一入口 + 图标化大按钮(手机120x48/桌面96x40)+安全区 + 可折叠(手机默认收起) + 动画走UIFx可关 + 分组细线 + 长按说明(抑制点击) + 设置窗口 + tab只剩权能/设置 + 六语言 + 常驻类开合持久化'

$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$Side2, [string]$Ui2, [string]$Fw2, [string]$Fx2, [string]$Set2,
          [string]$Prefs2, [string]$Kw2, [hashtable]$Langs2, [string]$IconDir2)
    $vv = Get-Violation (Strip-Comments $Side2) (Strip-Comments $Ui2) (Strip-Comments $Fw2) (Strip-Comments $Fx2) `
        (Strip-Comments $Set2) (Strip-Comments $Prefs2) (Strip-Comments $Kw2) $Langs2 $IconDir2
    if ($vv -eq '') { Write-Host "SIDEBAR_RED: mutation '$Name' did not turn RED"; exit 1 }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $vv"
}

$langsNoKey = @{}
foreach ($lf in $LangFiles) { $langsNoKey[$lf] = ($langs[$lf] -replace '"sidebar_collect_desc"\s*:[^\r\n]*', '') }

Test-Mutation -Name 'exclusive-panel-not-hidden-on-switch' -Side2 ([regex]::Replace($side, '(?s)(internal static void ShowPanel\(SideBarPanel pId\)[\s\S]{0,500}?)HideExclusiveInternal\(\);', '$1')) `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'resident-hud-moved-into-the-exclusive-set' -Side2 ($side -replace 'SideBarPanel\.NationPick, SideBarPanel\.Settings,', 'SideBarPanel.NationPick, SideBarPanel.Settings, SideBarPanel.Hud,') `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'ui-prefs-stops-loading-the-resident-state' -Side2 $side `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 ($prefs -replace 'ResidentHud = dto\.ResidentHud;', '') -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'resident-hide-also-closes-the-panels' -Side2 ([regex]::Replace($side, '(?s)(private static void HideResident\(SideBarPanel pId\)\s*\{)', '$1 HideExclusiveInternal();')) `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'hud-removed-from-the-resident-set' -Side2 ([regex]::Replace($side, '(?s)ResidentPanels\s*=\s*\{\s*SideBarPanel\.Hud,\s*\}', 'ResidentPanels = { }')) `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'toggle-loses-the-resident-branch' -Side2 ($side -replace 'if \(IsResident\(pId\)\) \{ ToggleResident\(pId\); return; \}', '') `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'resident-highlight-falls-back-to-the-exclusive-state' -Side2 ($side -replace 'if \(IsResident\(pId\)\) return visible;', '') `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'toggle-no-close' -Side2 ($side -replace 'if \(_current == pId\) \{ HideExclusive\(\); return; \}', '') `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'anchor-left' -Side2 ($side -replace 'rt\.anchorMin = new Vector2\(1f, 0\.5f\);', 'rt.anchorMin = new Vector2(0f, 0.5f);') `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'no-highlight-on-external-close' -Side2 ([regex]::Replace($side, '(?s)(internal static void NotifyClosed\(FloatingWindow pWindow\)[\s\S]{0,700}?)\s*RefreshHighlight\(\);', '$1')) `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'hide-does-not-notify' -Side2 $side -Ui2 $ui -Fw2 ($fw -replace 'UI\.SideBar\.NotifyClosed\(this\);', '') -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'panel-direct-toggle' -Side2 $side -Ui2 ($ui -replace 'SideBar\.TogglePanel\(SideBarPanel\.Settings\);', 'SettingsWindow.Instance?.Toggle();') -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'cabinet-entry-bypasses-sidebar' -Side2 $side -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs `
    -Kw2 ($kw -replace 'UI\.CabinetV6Window\.OpenForRoleplay\(\);', 'if (UI.CabinetWindow.Instance != null) UI.CabinetWindow.Instance.Show();') -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'no-clear-on-unload' -Side2 $side -Ui2 ($ui -replace 'SideBar\.Clear\(\);', '') -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir

Test-Mutation -Name 'entry-without-icon' -Side2 ($side -replace 'Icon = "vanilla:ui/Icons/iconResPie",', '') `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'vanilla-icon-path-wrong' -Side2 ($side -replace 'vanilla:ui/Icons/iconCrown', 'vanilla:wrong/path/crown') `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'phone-tier-removed' -Side2 ($side -replace 'internal static bool IsPhoneTier\(\)', 'internal static bool IsPhoneTierRemoved()') `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'safe-area-ignored' -Side2 ($side -replace 'float inset = SafeRightInset\(\);', 'float inset = 0f;') `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'collapse-not-default-on-phone' -Side2 $side -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set `
    -Prefs2 ($prefs -replace 'return pIsPhone && SideBarCollapsedOnPhone;', 'return false;') -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'collapse-does-not-slide' -Side2 ($side -replace 'UIFx\.SlideX\(_scrollRoot, fromX, targetX\);', '') `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'sidebar-offset-removed' -Side2 ($side -replace '_scrollRoot\.anchoredPosition = new Vector2\(-\(6f \+ inset\), 0f\);', '_scrollRoot.anchoredPosition = new Vector2(0f, 0f);') `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'animation-switch-ignored' -Side2 $side -Ui2 $ui -Fw2 $fw -Fx2 ($fx -replace 'internal static bool AnimationsEnabled = true;', '') -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'animations-use-scaled-time' -Side2 $side -Ui2 $ui -Fw2 $fw -Fx2 ($fx -replace 'Time\.unscaledDeltaTime', 'Time.deltaTime') -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'window-slideout-call-removed' -Side2 $side -Ui2 $ui -Fw2 ($fw -replace 'UIFx\.SlideOutToRight\(_panelRect, _restingX,', 'SlideOutThenHideNoop(_panelRect,') -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'fadeout-does-not-recheck' -Side2 $side -Ui2 $ui -Fw2 ($fw -replace 'if \(!_visible && root != null\) root\.SetActive\(false\);', 'if (root != null) root.SetActive(false);') -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'group-divider-removed' -Side2 ($side -replace 'dimg\.color = UIStyles\.DividerGold;', '') `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'long-press-does-not-suppress-click' -Side2 ($side -replace 'if \(SideBarButtonFx\.ConsumeLongPress\(pEntry\.Id\)\) return;', '') `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'long-press-tip-removed' -Side2 ($side -replace 'internal static void ShowTip\(string pDescKey, RectTransform pButton\)', 'internal static void ShowTipRemoved(string pDescKey, RectTransform pButton)') `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'settings-not-mapped' -Side2 ($side -replace 'case SideBarPanel\.Settings: return SettingsWindow\.Instance;', '') `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'tab-keeps-moved-button' -Side2 $side -Ui2 ($ui -replace '"economy_settings",', '"economy_settings", "economy_rich",') -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'incite-power-removed' -Side2 $side -Ui2 ($ui -replace 'AgitateId', 'AgitateIdent') -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'suppress-power-removed' -Side2 $side -Ui2 ($ui -replace 'CreateGodPowerButton\(\s*\r?\n?\s*KingdomPowers\.SuppressId', 'CreateGodPowerButtonRemoved(KingdomPowers.SuppressId') -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'settings-window-not-created' -Side2 $side -Ui2 ($ui -replace 'SettingsWindow\.Create\(\)', '') -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'slide-guesses-current-position' -Side2 $side -Ui2 $ui -Fw2 $fw -Fx2 ($fx -replace 'float y = pPanel\.anchoredPosition\.y;', 'float y = pPanel.anchoredPosition.y; float restX = pPanel.anchoredPosition.x;') -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'window-forgets-resting-position' -Side2 $side -Ui2 $ui -Fw2 ($fw -replace 'protected float _restingX;', '') -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'entries-overlap-collapse-button' -Side2 ($side -replace 'float y = total \* 0\.5f - padY - collapseH - gap;', 'float y = total * 0.5f - padY;') -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'collapse-button-missing' -Side2 ($side -replace 'BuildCollapseButton\(bw, collapseH, pScale\);', '') -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'collapse-button-visible-when-collapsed' -Side2 ($side -replace '_collapseBtn\.SetActive\(!_collapsed\);', '_collapseBtn.SetActive(true);') -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'row-top-edge-ignored' -Side2 ($side -replace 'pScale, y - bh \* 0\.5f\);', 'pScale, y);') -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'button-width-hardcoded-again' -Side2 ($side -replace 'rt\.offsetMin = new Vector2\(PadX \* scale, y - bh \* 0\.5f\);', 'rt.offsetMin = new Vector2(0f, y - bh * 0.5f);') -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'panel-slide-removed' -Side2 $side -Ui2 $ui -Fw2 ($fw -replace 'UIFx\.SlideInFromRight\(_panelRect, _restingX\);', '') -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'panel-slideout-removed' -Side2 $side -Ui2 $ui -Fw2 ($fw -replace 'SlideOutThenHide\(\);', '') -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'slide-starts-at-rest-position' -Side2 $side -Ui2 $ui -Fw2 $fw -Fx2 ($fx -replace 'Run\(SlideXCo\(pPanel, pRestX \+ dist, pRestX, pOnDone', 'Run(SlideXCo(pPanel, pRestX, pRestX, pOnDone') -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'slide-distance-naive' -Side2 $side -Ui2 $ui -Fw2 $fw -Fx2 ($fx -replace 'canvasRt\.rect\.xMax - leftX', '0f') -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'slide-instant-path-removed' -Side2 $side -Ui2 $ui -Fw2 $fw -Fx2 ($fx -replace '(?s)(internal static void SlideInFromRight\(RectTransform pPanel, float pRestX, Action pOnDone = null\)\s*\{[\s\S]{0,300}?)\s*if \(!AnimationsEnabled\)', '$1') -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'power-not-registered' -Side2 $side -Ui2 ($ui -replace 'KingdomPowers\.Register\(\);', '') -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'power-registered-after-button' -Side2 $side -Ui2 (($ui -replace 'KingdomPowers\.Register\(\);', '') + "`n KingdomPowers.Register();") -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'fadein-from-current-alpha' -Side2 $side -Ui2 $ui -Fw2 $fw -Fx2 ($fx -replace 'float startAlpha = FadeInStartAlpha;', 'float startAlpha = pGroup.alpha;') -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'settings-rows-collapse' -Side2 $side -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 ($set -replace 'le\.preferredHeight = Fs\(30f\);', '') -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'locale-key-missing' -Side2 $side -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langsNoKey -IconDir2 $IconDir

# ── ⑬ 【v3】竖直滚动的变异：每条都要能把新断言打红 ──
Test-Mutation -Name 'scroll-viewport-mask-removed' -Side2 ($side -replace 'typeof\(ScrollRect\), typeof\(RectMask2D\)', 'typeof(ScrollRect)') `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'scroll-rect-does-not-drive-the-bar' -Side2 ($side -replace 'sr\.content = _bar;', 'sr.content = null;') `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'scroll-becomes-horizontal' -Side2 ($side -replace 'sr\.vertical = true;', 'sr.vertical = false;') `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'scroll-unclamped' -Side2 ($side -replace 'ScrollRect\.MovementType\.Clamped', 'ScrollRect.MovementType.Unrestricted') `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'viewport-not-clamped-to-screen' -Side2 ($side -replace 'float viewH = Mathf\.Min\(total, available\);', 'float viewH = total;') `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'canvas-height-not-in-build-key' -Side2 ($side -replace 'Mathf\.Abs\(_builtCanvasH - canvasH\) < 1f', 'true') `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'scrollbar-visibility-ignores-content' -Side2 ($side -replace '_scrollNeeded = total > viewH \+ 0\.5f;', '_scrollNeeded = true;') `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'scrollbar-always-visible' -Side2 ($side -replace 'go\.SetActive\(_scrollNeeded && !_collapsed\);', 'go.SetActive(true);') `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'scrollbar-not-toggled-on-collapse' -Side2 ($side -replace '_scrollbarGo\.SetActive\(_scrollNeeded && !_collapsed\);', '') `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'viewport-does-not-catch-the-wheel' -Side2 ($side -replace 'viewImg\.raycastTarget = true;', 'viewImg.raycastTarget = false;') `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'scrollbar-skin-no-longer-from-vanilla' -Side2 ($side -replace 'Sprite h = SideBarScrollSkin\.HandleSprite;', 'Sprite h = null;') `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'scrollbar-skin-probe-not-reading-the-prefab' -Side2 ($side -replace 'Resources\.Load\("windows/', 'Resources.Load("mods/') `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'drag-does-not-suppress-the-click' -Side2 ($side -replace 'if \(SideBarButtonFx\.ConsumeDrag\(pEntry\.Id\)\) return;', '') `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'drag-detection-by-pointer-not-content' -Side2 ($side -replace 'if \(!_moved && Mathf\.Abs\(SideBar\.ContentY\(\) - _downContentY\) > 1f\) _moved = true;', 'if (!_moved && Vector2.Distance(Vector2.zero, Vector2.one) > 1f) _moved = true;') `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'resident-sidebar-recomputes-every-frame' -Side2 ($side -replace 'internal static class SideBar\b', "internal static class SideBar`n    {`n        private static void Update() { }") `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir

# ── ⑭ 【task-6】ui_scale 上限 3.0 的变异：把 3.0 改回 1.6 必须变红 ──
Test-Mutation -Name 'settings-scale-cap-reverted-to-1.6' -Side2 $side -Ui2 $ui -Fw2 $fw -Fx2 $fx `
    -Set2 ($set -replace 'cfg\.UiScale \+ pDelta, 0\.8f, 3\.0f\);', 'cfg.UiScale + pDelta, 0.8f, 1.6f);') `
    -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'sidebar-scale-cap-reverted-to-1.6' -Side2 ($side -replace 'scale = Mathf\.Clamp\(scale, 0\.8f, 3\.0f\);', 'scale = Mathf.Clamp(scale, 0.8f, 1.6f);') `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
Test-Mutation -Name 'floating-window-scale-cap-reverted-to-1.6' -Side2 $side -Ui2 $ui `
    -Fw2 ($fw -replace 'protected static float Fs\(float size\) => WideKit\.Fs\(size\);', 'protected static float Fs(float size) => size;') `
    -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir
# 【2026-10-19】画布高回退成"只信刚建好的画布 rect" ⇒ 大缩放下面板重新超屏（3.0 实机复现过）
Test-Mutation -Name 'canvas-height-trusts-the-fresh-canvas-rect' -Side2 ($side -replace 'float units = Screen\.height / \(sf > 0\.01f \? sf : 1f\);', 'float units = _root != null ? _root.rect.height : Screen.height;') `
    -Ui2 $ui -Fw2 $fw -Fx2 $fx -Set2 $set -Prefs2 $prefs -Kw2 $kw -Langs2 $langs -IconDir2 $IconDir

Write-Host ("SIDEBAR_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
