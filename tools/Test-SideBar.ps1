param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 【W6 · 侧栏式 UI】2026-10-18
#
# 用户原话（契约来源）：
#   1. 第一次点某按钮 ⇒ 打开对应面板；再点同一个 ⇒ 收回（toggle）；
#   2. 已打开 A 时点 B ⇒ 直接切换成 B（不叠加、不留 A、不用先关 A）；
#   3. 竖列贴屏幕右侧。
#
# 契约（本门禁逐条断言）：
#   · 同一时刻至多一个面板可见（互斥）；
#   · 按钮高亮 = 当前打开的面板；关闭后取消高亮（含用 X / Esc 关掉时）；
#   · 键盘/工具栏与点击等价 —— 全部走同一条 TogglePanel(id) 路径，不许两套逻辑；
#   · 面板可见状态由一个入口维护（SideBar._current 是唯一状态源，禁止各面板各自记 _visible 后互相不知道）。
#
# 不在范围：城市面板 / 王国面板（跟随原版窗口自动出现，用户 2026-10-16 拍板）。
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
$kw = Read-T 'Core\KingdomWindowIntegration.cs'
foreach ($pair in @(@('SideBar.cs', $side), @('EconomyUI.cs', $ui), @('FloatingWindow.cs', $fw), @('KingdomWindowIntegration.cs', $kw))) {
    if ([string]::IsNullOrWhiteSpace($pair[1])) { Write-Host "SIDEBAR_RED: missing $($pair[0])"; exit 1 }
}

$LangFiles = @('ch.json', 'zh_tw.json', 'en.json', 'ja.json', 'ru.json', 'de.json')
$langs = @{}
foreach ($lf in $LangFiles) { $langs[$lf] = Read-T ('Locales\' + $lf) }
$SideKeys = @('sidebar_hud', 'sidebar_cabinet', 'sidebar_rich', 'sidebar_events', 'sidebar_nation')

function Strip-Comments([string]$s) {
    $s = [regex]::Replace($s, '(?s)/\*.*?\*/', '')
    return ($s -replace '(?m)//.*$', '')
}

function Get-Violation {
    param([string]$Side, [string]$Ui, [string]$Fw, [string]$Kw, [hashtable]$Langs)

    # ── ① 唯一状态源 ──
    if ($Side -notmatch 'private static SideBarPanel _current = SideBarPanel\.None;') { return 'single-state-source-missing' }
    if ($Side -notmatch '(?s)internal static bool IsOpen\(SideBarPanel pId\)\s*\{[^}]*_current != pId[^}]*\}') { return 'isopen-must-read-the-single-state' }
    if ($Ui -match 'private static SideBarPanel') { return 'economyui-must-not-keep-its-own-state' }

    # ── ② 互斥：ShowPanel 必须先关掉其余全部，再打开目标 ──
    $showIdx = $Side.IndexOf('internal static void ShowPanel(')
    if ($showIdx -lt 0) { return 'showpanel-missing' }
    $showBody = $Side.Substring($showIdx, [Math]::Min(900, $Side.Length - $showIdx))
    $hideIdx = $showBody.IndexOf('HideAllInternal();')
    $openIdx = $showBody.IndexOf('w.Show();')
    if ($hideIdx -lt 0) { return 'showpanel-must-hide-others-first' }
    if ($openIdx -lt 0) { return 'showpanel-must-open-the-target' }
    if ($hideIdx -gt $openIdx) { return 'showpanel-must-hide-before-show' }

    # ── ③ toggle 语义：再点同一个 ⇒ 收回 ──
    $toggleIdx = $Side.IndexOf('internal static void TogglePanel(')
    if ($toggleIdx -lt 0) { return 'togglepanel-missing' }
    $toggleBody = $Side.Substring($toggleIdx, [Math]::Min(600, $Side.Length - $toggleIdx))
    if ($toggleBody -notmatch '(?s)if \(_current == pId\) \{ HideAll\(\); return; \}') { return 'toggle-must-close-on-second-click' }
    if ($toggleBody -notmatch 'ShowPanel\(pId\);') { return 'toggle-must-switch-to-other-panels' }

    # ── ④ HideAllInternal 必须真的关掉每一个可见面板并复位状态 ──
    $hideAllIdx = $Side.IndexOf('private static void HideAllInternal()')
    if ($hideAllIdx -lt 0) { return 'hideallinternal-missing' }
    $hideAllBody = $Side.Substring($hideAllIdx, [Math]::Min(500, $Side.Length - $hideAllIdx))
    if ($hideAllBody -notmatch 'w\.IsVisible\) w\.Hide\(\);') { return 'hideall-must-hide-visible-panels' }
    if ($hideAllBody -notmatch '_current = SideBarPanel\.None;') { return 'hideall-must-reset-state' }

    # ── ⑤ 右侧锚点（用户明确要求贴右侧）──
    if ($Side -notmatch '(?s)rt\.anchorMin = new Vector2\(1f, 0\.5f\);') { return 'sidebar-must-anchor-right' }
    if ($Side -notmatch '(?s)rt\.anchorMax = new Vector2\(1f, 0\.5f\);') { return 'sidebar-must-anchor-right-max' }
    if ($Side -notmatch '(?s)rt\.pivot = new Vector2\(1f, 0\.5f\);') { return 'sidebar-must-pivot-right' }
    if ($Side -notmatch '(?s)rt\.anchoredPosition = new Vector2\(-RightMargin,') { return 'sidebar-must-offset-inward' }

    # ── ⑥ 高亮同步（含 X / Esc 关掉时）──
    if ($Side -notmatch '(?s)internal static void RefreshHighlight\(\)[\s\S]*?StateButton\.OnColor[\s\S]*?StateButton\.OffColor') { return 'highlight-must-use-state-colors' }
    if ($Side -notmatch '(?s)internal static void NotifyClosed\(FloatingWindow pWindow\)[\s\S]*?if \(_switching \|\| pWindow == null\) return;') { return 'notifyclosed-must-be-guarded' }
    $notifyIdx = $Side.IndexOf('internal static void NotifyClosed(')
    $notifyBody = $Side.Substring($notifyIdx, [Math]::Min(700, $Side.Length - $notifyIdx))
    if ($notifyBody -notmatch 'RefreshHighlight\(\);') { return 'notifyclosed-must-refresh-highlight' }
    if ($Fw -notmatch 'UI\.SideBar\.NotifyClosed\(this\);') { return 'floatingwindow-hide-must-notify-sidebar' }

    # ── ⑦ 单一入口：工具栏/键盘与点击同路径 ──
    if ($Side -notmatch 'btn\.onClick\.AddListener\(\(\) => TogglePanel\(id\)\);') { return 'sidebar-button-must-call-togglepanel' }
    if ($Ui -match 'Instance\?\.Toggle\(\)') { return 'panels-must-not-be-toggled-directly' }
    foreach ($k in @('Hud', 'RichList', 'NationPick', 'Events')) {
        if ($Ui -notmatch ("SideBar\.TogglePanel\(SideBarPanel\." + $k + "\);")) { return "toolbar-must-route-through-sidebar: $k" }
        if ($Ui -notmatch ("StateButton\.Mark\([^;]*SideBar\.IsOpen\(SideBarPanel\." + $k + "\)\);")) { return "state-button-must-read-sidebar: $k" }
    }
    if ($Ui -notmatch 'SideBar\.EnsureBuilt\(\);') { return 'sidebar-must-be-built' }
    if ($Ui -notmatch 'SideBar\.Clear\(\);') { return 'sidebar-must-be-cleared-on-world-unload' }
    if ($Kw -match 'CabinetWindow\.Instance\.Show\(\)') { return 'cabinet-entry-must-route-through-sidebar' }
    if ($Kw -notmatch 'UI\.SideBar\.ShowPanel\(UI\.SideBarPanel\.Cabinet\);') { return 'cabinet-entry-must-route-through-sidebar' }

    # ── ⑧ 六语言短标签 ──
    foreach ($lf in $LangFiles) {
        $body = $Langs[$lf]
        if ([string]::IsNullOrWhiteSpace($body)) { return "locale-missing: $lf" }
        foreach ($k in $SideKeys) {
            if ($body -notmatch ('"' + [regex]::Escape($k) + '"\s*:')) { return "locale-key-missing: $lf/$k" }
        }
    }
    return ''
}

$v = Get-Violation (Strip-Comments $side) (Strip-Comments $ui) (Strip-Comments $fw) (Strip-Comments $kw) $langs
if ($v -ne '') { Write-Host "SIDEBAR_RED: $v"; exit 1 }
Write-Host 'SIDEBAR_GREEN: 右侧竖列 + 互斥可见性 + toggle/切换语义 + 高亮同步（含 X/Esc 回流）+ 单一 TogglePanel 入口 + 六语言'

$script:SideRaw = $side
$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$Side2, [string]$Ui2, [string]$Fw2, [string]$Kw2, [hashtable]$Langs2)
    $vv = Get-Violation (Strip-Comments $Side2) (Strip-Comments $Ui2) (Strip-Comments $Fw2) (Strip-Comments $Kw2) $Langs2
    if ($vv -eq '') { Write-Host "SIDEBAR_RED: mutation '$Name' did not turn RED"; exit 1 }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $vv"
}

$langsNoKey = @{}
foreach ($lf in $LangFiles) { $langsNoKey[$lf] = ($langs[$lf] -replace '"sidebar_hud"\s*:[^\r\n]*', '') }

# 变异 1：ShowPanel 改成"先打开再关其余"（= 会叠加/留 A）
$m1 = $side -replace '(?s)(HideAllInternal\(\);\s*\r?\n\s*var w = WindowOf\(pId\);)', 'var w = WindowOf(pId);'
Test-Mutation -Name 'showpanel-no-mutual-exclusion' -Side2 $m1 -Ui2 $ui -Fw2 $fw -Kw2 $kw -Langs2 $langs

# 变异 2：toggle 不再"再点收回"
$m2 = $side -replace 'if \(_current == pId\) \{ HideAll\(\); return; \}', ''
Test-Mutation -Name 'toggle-no-close' -Side2 $m2 -Ui2 $ui -Fw2 $fw -Kw2 $kw -Langs2 $langs

# 变异 3：锚点改成左侧
$m3 = $side -replace 'rt\.anchorMin = new Vector2\(1f, 0\.5f\);', 'rt.anchorMin = new Vector2(0f, 0.5f);'
Test-Mutation -Name 'anchor-left' -Side2 $m3 -Ui2 $ui -Fw2 $fw -Kw2 $kw -Langs2 $langs

# 变异 4：外部关闭后不刷高亮（按钮一直绿着）
$m4 = [regex]::Replace($side, '(?s)(internal static void NotifyClosed\(FloatingWindow pWindow\)[\s\S]{0,700}?)\s*RefreshHighlight\(\);', '$1')
Test-Mutation -Name 'no-highlight-on-external-close' -Side2 $m4 -Ui2 $ui -Fw2 $fw -Kw2 $kw -Langs2 $langs

# 变异 5：FloatingWindow.Hide 不再回流
$m5 = $fw -replace 'UI\.SideBar\.NotifyClosed\(this\);', ''
Test-Mutation -Name 'hide-does-not-notify' -Side2 $side -Ui2 $ui -Fw2 $m5 -Kw2 $kw -Langs2 $langs

# 变异 6：去掉切换守卫（切换时状态被 Hide 回流改写）
$m6 = $side -replace 'if \(_switching \|\| pWindow == null\) return;', 'if (pWindow == null) return;'
Test-Mutation -Name 'no-switching-guard' -Side2 $m6 -Ui2 $ui -Fw2 $fw -Kw2 $kw -Langs2 $langs

# 变异 7：某个面板回到"直连 Toggle"（两套逻辑）
$m7 = $ui -replace 'SideBar\.TogglePanel\(SideBarPanel\.RichList\);', 'RichListWindow.Instance?.Toggle();'
Test-Mutation -Name 'panel-direct-toggle' -Side2 $side -Ui2 $m7 -Fw2 $fw -Kw2 $kw -Langs2 $langs

# 变异 8：状态按钮读面板自己的 IsVisible（不再读侧栏）
$m8 = $ui -replace 'StateButton\.Mark\(btnRich, \(\) => SideBar\.IsOpen\(SideBarPanel\.RichList\)\);', 'StateButton.Mark(btnRich, () => RichListWindow.Instance != null && RichListWindow.Instance.IsVisible);'
Test-Mutation -Name 'state-button-reads-panel' -Side2 $side -Ui2 $m8 -Fw2 $fw -Kw2 $kw -Langs2 $langs

# 变异 9：内阁入口绕过侧栏
$m9 = $kw -replace 'UI\.SideBar\.ShowPanel\(UI\.SideBarPanel\.Cabinet\);', 'if (UI.CabinetWindow.Instance != null) UI.CabinetWindow.Instance.Show();'
Test-Mutation -Name 'cabinet-entry-bypasses-sidebar' -Side2 $side -Ui2 $ui -Fw2 $fw -Kw2 $m9 -Langs2 $langs

# 变异 10：世界卸载不清理侧栏
$m10 = $ui -replace 'SideBar\.Clear\(\);', ''
Test-Mutation -Name 'no-clear-on-unload' -Side2 $side -Ui2 $m10 -Fw2 $fw -Kw2 $kw -Langs2 $langs

# 变异 11：缺语言键
Test-Mutation -Name 'locale-key-missing' -Side2 $side -Ui2 $ui -Fw2 $fw -Kw2 $kw -Langs2 $langsNoKey

Write-Host ("SIDEBAR_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
