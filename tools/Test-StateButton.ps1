param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 【状态按钮契约】2026-10-16 用户要求：
#   「这种开关按钮做成状态按钮，开启的时候显示绿色，不开启的不显示绿色，
#     不要做成普通按钮，也不要做成权能按钮。」
#
# 本门禁把这三句话说成机器可查的契约：
#   1. **开=绿 / 关=原色**：OnColor 必须是绿（G 明显大于 R、B），OffColor 必须是白（不绿）；
#      着色点唯一：`icon.color = on ? OnColor : OffColor;`
#   2. **不是权能按钮**：开关型按钮用 CreateSimpleButton（点击型）创建，且**不许**把
#      权能按钮（CreateGodPowerButton 的产物，如镇压）登记成状态按钮；
#   3. **状态源唯一**：每个状态按钮登记一个取值函数（HUD 可见性 / 面板 AutoMode / 窗口可见性），
#      不从按钮自己猜状态；状态没变不写 UI（避免每帧刷 UI）。
# 另：显隐变化（Toggle/Show/Hide 三条路径）都必须刷新，否则用 X 关窗后灯还亮着。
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

$state = Read-T 'UI\StateButton.cs'
$side = Read-T 'UI\SideBar.cs'
$script:sideSrc = $side   # 供 Get-Violation 默认取值（变异时可覆盖）
$ui = Read-T 'UI\EconomyUI.cs'
$fw = Read-T 'UI\FloatingWindow.cs'
foreach ($pair in @(@('UI\StateButton.cs', $state), @('UI\EconomyUI.cs', $ui), @('UI\FloatingWindow.cs', $fw))) {
    if ([string]::IsNullOrWhiteSpace($pair[1])) { Write-Host "STATE_BUTTON_RED: missing $($pair[0])"; exit 1 }
}

function Get-ColorParts([string]$text, [string]$name) {
    $m = [regex]::Match($text, [regex]::Escape($name) + '\s*=\s*new Color\(([0-9.]+)f?,\s*([0-9.]+)f?,\s*([0-9.]+)f?')
    if (-not $m.Success) { return $null }
    return @([double]$m.Groups[1].Value, [double]$m.Groups[2].Value, [double]$m.Groups[3].Value)
}

function Get-Violation {
    param([string]$State, [string]$Ui, [string]$Fw, [string]$Side = $null)
    if (-not $Side) { $Side = $script:sideSrc }

    # ── 1) 开=绿 / 关=原色 ──
    $on = Get-ColorParts $State 'OnColor'
    $off = Get-ColorParts $State 'OffColor'
    if ($null -eq $on) { return 'on-color-must-be-a-green-literal' }
    if ($null -eq $off) { return 'off-color-must-be-defined' }
    if (-not ($on[1] -gt $on[0] + 0.2 -and $on[1] -gt $on[2] + 0.2)) { return 'on-color-must-actually-be-green' }
    if ($off[1] -ge $off[0] + 0.2) { return 'off-color-must-not-be-green' }
    if ($State -notmatch 'icon\.color = on \? OnColor : OffColor;') { return 'state-button-must-paint-the-icon-by-state' }
    if ($State -notmatch 'if \(pEntry\.HasApplied && pEntry\.LastApplied == on\) return;') { return 'state-button-must-skip-unchanged-paints' }

    # ── 2) 不是权能按钮 ──
    if ($Ui -notmatch 'StateButton\.Mark\(btnSuppress') { } else { return 'power-buttons-must-not-be-state-buttons' }
    # 【W6.2 · 2026-10-18】面板/开关入口搬到侧栏后，状态按钮分两处：
#   ① tab 上只剩「模组设置」（状态按钮，绿色 = 设置窗开着）；
#   ② 侧栏自带高亮（同一套 StateButton 颜色），必须覆盖 Panel 与 Switch 两类条目。
if ($Ui -notmatch 'StateButton\.Mark\(btnSettings, \(\) => SideBar\.IsOpen\(SideBarPanel\.Settings\)\);') { return 'missing-state-button: economy_settings' }
$side = $Side   # 用传入的（变异）源码，禁止再从磁盘读，否则变异被覆盖
if ($side -notmatch 'Color c = on \? StateButton\.OnColor : StateButton\.OffColor;') { return 'sidebar-highlight-must-use-state-colors' }
if ($side -notmatch 'if \(e\.Kind == SideBarKind\.Panel\) on = IsOpen\(e\.Panel\);') { return 'sidebar-highlight-must-cover-panels' }
if ($side -notmatch 'else if \(e\.Kind == SideBarKind\.Switch\)') { return 'sidebar-highlight-must-cover-switches' }
foreach ($id in @('economy_settings')) {
        if ($Ui -notmatch [regex]::Escape($id)) { return "missing-state-button: $id" }
    }
    $markCount = ([regex]::Matches($Ui, 'StateButton\.Mark\(')).Count
    # 【W6.2 · 2026-10-18】面板/开关入口搬到侧栏后，tab 上只剩「模组设置」这一个状态按钮；
# 覆盖面由侧栏自带高亮接手（上面已断言 Panel/Switch 两类 + StateButton 颜色）。
if ($markCount -lt 1) { return "state-buttons-must-all-be-registered (found $markCount, want >= 1)" }
$sideSwitchCount = ([regex]::Matches($side, 'Kind = SideBarKind\.Switch')).Count
if ($sideSwitchCount -lt 2) { return "sidebar-must-register-switch-entries (found $sideSwitchCount, want >= 2)" }
    $refreshCount = ([regex]::Matches($Ui, 'StateButton\.Refresh\(\);')).Count
    # 【W6.2】侧栏点击后必须刷新自己的高亮（原 tab 按钮的每条 toggle 都要刷灯，现在由侧栏承担）。
$sideRefresh = ([regex]::Matches($side, 'RefreshHighlight\(\);')).Count
if ($sideRefresh -lt 4) { return "each-toggle-must-refresh-its-light (found $sideRefresh sidebar refreshes, want >= 4)" }
if ($refreshCount -lt 1) { return "each-toggle-must-refresh-its-light (found $refreshCount tab refreshes, want >= 1)" }

    # ── 3) 状态源唯一 ──
    if ($side -notmatch 'IsOn = \(\) => CitySidePanel\.AutoMode') { return 'city-panel-state-must-come-from-auto-mode' }
    # 【2026-12-01 换锚点】「王国面板」开关按钮已按用户要求删除（原版窗口自己会出现）；保留的退役条目
    # 状态必须读真实来源（原版王国窗口是否打开），不许写死。契约不变：状态源唯一、不从按钮自己猜。
    if ($side -notmatch 'Id = "kingdompanel_disabled"') { return 'kingdom-panel-state-must-come-from-auto-mode' }
    if ($side -notmatch 'IsOn = \(\) => ScrollWindow\.isCurrentWindow\("kingdom"\)') { return 'kingdom-panel-state-must-come-from-auto-mode' }
    if ($Ui -notmatch 'EconomyHUD\.Instance\.IsVisible') { return 'hud-state-must-come-from-hud-visibility' }
    if ($Ui -notmatch 'StateButton\.Clear\(\);') { return 'registration-must-be-cleared-on-rebuild' }

    # ── 4) 显隐三条路径都要刷新 ──
    $fwRefresh = ([regex]::Matches($Fw, 'StateButton\.Refresh\(\);')).Count
    if ($fwRefresh -lt 3) { return "toggle-show-hide-must-all-refresh (found $fwRefresh, want 3)" }

    return ''
}

$violation = Get-Violation $state $ui $fw
if ($violation -ne '') { Write-Host "STATE_BUTTON_RED: $violation"; exit 1 }
Write-Host 'STATE_BUTTON_GREEN: 开=绿/关=原色 + 着色点唯一 + 状态源唯一 + 三条显隐路径刷新 + 权能按钮未登记'

$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$State, [string]$Ui, [string]$Fw, [string]$Side = $null)
    $v = Get-Violation $State $Ui $Fw $Side
    if ($v -eq '') {
        Write-Host "STATE_BUTTON_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

Test-Mutation 'on-color-turned-red'      ($state -replace 'OnColor = new Color\(0.35f, 0.92f, 0.42f, 1f\)', 'OnColor = new Color(0.92f, 0.35f, 0.42f, 1f)') $ui $fw
Test-Mutation 'off-color-also-green'     ($state -replace 'OffColor = new Color\(1f, 1f, 1f, 1f\)', 'OffColor = new Color(0.35f, 0.92f, 0.42f, 1f)') $ui $fw
Test-Mutation 'paint-removed'            ($state -replace 'icon\.color = on \? OnColor : OffColor;', '') $ui $fw
Test-Mutation 'unchanged-guard-removed'  ($state -replace 'if \(pEntry\.HasApplied && pEntry\.LastApplied == on\) return;', '') $ui $fw
Test-Mutation 'city-panel-unregistered'  $state $ui $fw -Side ($side -replace 'IsOn = \(\) => CitySidePanel\.AutoMode', 'IsOn = () => false')
Test-Mutation 'kingdom-state-faked'     $state $ui $fw -Side ($side -replace 'IsOn = \(\) => ScrollWindow\.isCurrentWindow\("kingdom"\)', 'IsOn = () => true')
Test-Mutation 'power-button-marked'      $state ($ui -replace 'var btnSettings', 'StateButton.Mark(btnSuppress, () => true); var btnSettings') $fw
Test-Mutation 'toggle-stops-refreshing'  $state ($ui -replace 'StateButton\.Refresh\(\);', '') $fw
Test-Mutation 'close-x-leaves-light-on'  $state $ui ($fw -replace 'try \{ StateButton\.Refresh\(\); \} catch \(System\.Exception\) \{ \}', '')

Write-Host ("STATE_BUTTON_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
