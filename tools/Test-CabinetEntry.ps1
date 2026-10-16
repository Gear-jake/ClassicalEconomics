param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 【内阁入口按钮契约】2026-10-16 用户反馈「这个按钮没有用」。
#
# 根因：工具栏那个按钮与大地图快捷键共用 TryHotkeyOpen()，而后者只认**鼠标悬停的城市**；
# 点工具栏按钮时鼠标在按钮上 ⇒ 悬停不到城市 ⇒ 静默什么都做（等于死按钮）。
#
# 契约（本门禁钉死）：
#   1. 按钮走**自己**的入口 TryToolbarOpen()，不许再共用只认悬停的快捷键实现；
#   2. 该入口必须四条分支齐全，**任何情况下都有反应**：
#      ① 玩法关闭 → 提示；② 已认领 → 直接开内阁；③ 鼠标在城市上 → 认领 + 开内阁；
#      ④ 兜底 → 打开「选择扮演国家」列表 + 提示（没有这条就等于死按钮）；
#   3. 兜底分支必须真的 Show() 列表并给出提示键（键本身由语言覆盖门禁查齐全）。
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

$ui = Read-T 'UI\EconomyUI.cs'
$kw = Read-T 'Core\KingdomWindowIntegration.cs'
foreach ($pair in @(@('UI\EconomyUI.cs', $ui), @('Core\KingdomWindowIntegration.cs', $kw))) {
    if ([string]::IsNullOrWhiteSpace($pair[1])) { Write-Host "CABINET_ENTRY_RED: missing $($pair[0])"; exit 1 }
}

function Get-Violation {
    param([string]$Ui, [string]$Kw)

    # ── 1) 按钮走自己的入口 ──
    if ($Ui -notmatch 'KingdomWindowIntegration\.TryToolbarOpen\(\)') { return 'entry-button-must-use-its-own-open-path' }
    if ($Ui -match 'KingdomWindowIntegration\.TryHotkeyOpen\(\)') { return 'entry-button-must-not-share-the-hover-only-hotkey-path' }
    if ($Ui -notmatch 'RegisterTooltip\(btnCabinet, "economy_hud_entry"\)') { return 'entry-button-must-keep-its-tooltip-id' }

    # ── 2) 四条分支 ──
    if ($Kw -notmatch 'public static void TryToolbarOpen\(\)') { return 'TryToolbarOpen-missing' }
    $body = $Kw.Substring($Kw.IndexOf('public static void TryToolbarOpen()'))
    if ($body -notmatch 'if \(cfg == null \|\| !cfg\.NationPlayEnabled\)') { return 'must-tell-the-player-when-nation-play-is-off' }
    if ($body -notmatch 'GameHelpers\.NotifyLocalized\("nation_pick_disabled"\)') { return 'nation-play-off-must-notify' }
    if ($body -match 'TryHotkeyOpen\(\);') { return 'toolbar-entry-must-be-self-contained-not-a-hotkey-alias' }
    if ($body -notmatch 'if \(NationEngine\.NationKingdomId != 0\)') { return 'claimed-nation-must-open-the-cabinet' }
    if ($body -notmatch 'int year;') { return 'hover-city-branch-must-still-claim' }

    # ── 3) 兜底分支（没有它 = 死按钮）──
    if ($body -notmatch 'UI\.NationPickWindow\.Instance') { return 'no-fallback-means-dead-button' }
    if ($body -notmatch 'picker\.Show\(\);') { return 'fallback-must-actually-show-the-nation-list' }
    if ($body -notmatch 'GameHelpers\.NotifyLocalized\("toast_cabinet_pick_nation"\)') { return 'fallback-must-tell-the-player-what-happened' }

    return ''
}

$violation = Get-Violation $ui $kw
if ($violation -ne '') { Write-Host "CABINET_ENTRY_RED: $violation"; exit 1 }
Write-Host 'CABINET_ENTRY_GREEN: 内阁入口按钮四分支齐全（玩法关/已认领/悬停城市/兜底列表），任何情况下都有反应'

$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$Ui, [string]$Kw)
    $v = Get-Violation $Ui $Kw
    if ($v -eq '') {
        Write-Host "CABINET_ENTRY_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

Test-Mutation 'button-back-to-hover-only'  ($ui -replace 'TryToolbarOpen\(\)', 'TryHotkeyOpen()') $kw
Test-Mutation 'fallback-list-removed'      $ui ($kw -replace 'var picker = UI\.NationPickWindow\.Instance;', '' -replace 'picker\.Show\(\);', '' -replace 'GameHelpers\.NotifyLocalized\("toast_cabinet_pick_nation"\);', '')
Test-Mutation 'fallback-without-show'      $ui ($kw -replace 'picker\.Show\(\);', '')
Test-Mutation 'fallback-without-notify'    $ui ($kw -replace 'GameHelpers\.NotifyLocalized\("toast_cabinet_pick_nation"\);', '')
Test-Mutation 'claimed-branch-removed'     $ui ($kw -replace 'if \(NationEngine\.NationKingdomId != 0\)', 'if (false)')
Test-Mutation 'nation-play-off-silent'     $ui ($kw -replace 'GameHelpers\.NotifyLocalized\("nation_pick_disabled"\);', 'return;')
Test-Mutation 'delegates-to-hotkey-again'  $ui ($kw -replace 'public static void TryToolbarOpen\(\)', 'public static void TryToolbarOpen() { TryHotkeyOpen(); } private static void Unused()')
Test-Mutation 'tooltip-id-renamed'         ($ui -replace 'RegisterTooltip\(btnCabinet, "economy_hud_entry"\)', 'RegisterTooltip(btnCabinet, "economy_hud_entry_x")') $kw

Write-Host ("CABINET_ENTRY_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
