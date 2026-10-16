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
    param([string]$State, [string]$Ui, [string]$Fw)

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
    foreach ($id in @('economy_toggle', 'economy_city_panel', 'economy_kingdom_panel', 'economy_rich', 'economy_events', 'economy_nation_pick')) {
        if ($Ui -notmatch [regex]::Escape($id)) { return "missing-state-button: $id" }
    }
    $markCount = ([regex]::Matches($Ui, 'StateButton\.Mark\(')).Count
    if ($markCount -lt 6) { return "state-buttons-must-all-be-registered (found $markCount, want >= 6)" }
    $refreshCount = ([regex]::Matches($Ui, 'StateButton\.Refresh\(\);')).Count
    if ($refreshCount -lt 6) { return "each-toggle-must-refresh-its-light (found $refreshCount, want >= 6)" }

    # ── 3) 状态源唯一 ──
    if ($Ui -notmatch 'StateButton\.Mark\(btnCityPanel, \(\) => CitySidePanel\.AutoMode\)') { return 'city-panel-state-must-come-from-auto-mode' }
    if ($Ui -notmatch 'StateButton\.Mark\(btnKingdomPanel, \(\) => KingdomSidePanel\.AutoMode\)') { return 'kingdom-panel-state-must-come-from-auto-mode' }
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
    param([string]$Name, [string]$State, [string]$Ui, [string]$Fw)
    $v = Get-Violation $State $Ui $Fw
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
Test-Mutation 'city-panel-unregistered'  $state ($ui -replace 'StateButton\.Mark\(btnCityPanel, \(\) => CitySidePanel\.AutoMode\);', '') $fw
Test-Mutation 'kingdom-state-faked'      $state ($ui -replace 'StateButton\.Mark\(btnKingdomPanel, \(\) => KingdomSidePanel\.AutoMode\);', 'StateButton.Mark(btnKingdomPanel, () => true);') $fw
Test-Mutation 'power-button-marked'      $state ($ui -replace 'StateButton\.Mark\(btnCityPanel', 'StateButton.Mark(btnSuppress') $fw
Test-Mutation 'toggle-stops-refreshing'  $state ($ui -replace 'StateButton\.Refresh\(\);', '') $fw
Test-Mutation 'close-x-leaves-light-on'  $state $ui ($fw -replace 'try \{ StateButton\.Refresh\(\); \} catch \(System\.Exception\) \{ \}', '')

Write-Host ("STATE_BUTTON_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
