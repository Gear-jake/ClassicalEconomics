param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 【内阁入口契约】2026-10-16
#
# 背景：工具栏那个「通往内阁」按钮先在 747a351 被修活（原来与快捷键共用只认"鼠标悬停城市"的实现，
# 点按钮时鼠标在按钮上 ⇒ 静默无反应 = 死按钮），随后用户拍板 **直接删掉**（"没啥用"）。
#
# 本门禁把"删干净了 + 剩下的入口没被碰坏"钉死：
#   1. 那个按钮与其专用入口不许复活（ClassicalEconomicsHudEntry / TryToolbarOpen / economy_hud_entry 键）；
#   2. 内阁的**保留入口**必须完整：
#      ① 大地图快捷键 → TryHotkeyOpen（认领 + 开内阁）；
#      ② 「选择扮演国家」列表 → 点行/点「打开内阁」时开内阁；
#      ③ 内阁窗口本身仍在 EconomyUI.Initialize 里创建。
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
$np = Read-T 'UI\NationPickWindow.cs'
$main = Read-T 'EconomyModMain.cs'
if ($null -eq $main) { $main = Read-T 'Core\EconomyModMain.cs' }
foreach ($pair in @(@('UI\EconomyUI.cs', $ui), @('Core\KingdomWindowIntegration.cs', $kw), @('UI\NationPickWindow.cs', $np), @('EconomyModMain.cs', $main))) {
    if ([string]::IsNullOrWhiteSpace($pair[1])) { Write-Host "CABINET_ENTRY_RED: missing $($pair[0])"; exit 1 }
}

$localeSets = @{}
foreach ($loc in @('ch.json', 'en.json', 'zh_tw.json', 'ru.json', 'de.json', 'ja.json')) {
    $j = Get-Content -LiteralPath (Join-Path $Root "Locales\$loc") -Raw -Encoding UTF8 | ConvertFrom-Json
    $localeSets[$loc] = @($j.PSObject.Properties.Name)
}

$deadKeys = @('economy_hud_entry', 'economy_hud_entry_description', 'toast_cabinet_pick_nation')

function Get-Violation {
    param([string]$Ui, [string]$Kw, [string]$Np, [string]$Main, [hashtable]$Locales)

    # ── 1) 删除必须彻底 ──
    if ($Ui -match 'ClassicalEconomicsHudEntry') { return 'deleted-entry-button-came-back' }
    if ($Ui -match 'economy_hud_entry') { return 'deleted-entry-button-tooltip-came-back' }
    if ($Kw -match 'TryToolbarOpen') { return 'deleted-entry-point-came-back' }
    foreach ($loc in ($Locales.Keys | Sort-Object)) {
        foreach ($k in $deadKeys) {
            if ($Locales[$loc] -contains $k) { return "dead-locale-key-left-behind: $loc/$k" }
        }
    }

    # ── 2) 保留入口完整 ──
    if ($Main -notmatch 'KingdomWindowIntegration\.TryHotkeyOpen\(\)') { return 'hotkey-entry-lost' }
    if ($Kw -notmatch 'public static void TryHotkeyOpen\(\)') { return 'TryHotkeyOpen-missing' }
    if ($Kw -notmatch 'public static void TryHotkeyOpen\(\)[\s\S]{0,1400}?NationEngine\.Claim\(') { return 'hotkey-must-still-claim-the-hovered-nation' }
    # 【2026-12-01 换锚点】旧内阁（CabinetWindow）已停用，入口改为「国家信息栏」CabinetV6Window.OpenForRoleplay()。
    # 契约不变（快捷键 / 选国家行都必须真的打开内阁），只是被测符号换了；路径仍要求唯一（只认这一个入口）。
    if ($Kw -notmatch 'public static void TryHotkeyOpen\(\)[\s\S]{0,1600}?UI\.CabinetV6Window\.OpenForRoleplay\(\)') { return 'hotkey-must-still-open-the-cabinet' }
    if ($Np -notmatch 'CabinetV6Window\.OpenForRoleplay\(\)') { return 'nation-picker-must-still-open-the-cabinet' }
    if ($Ui -notmatch 'CabinetWindow\.Create\(\)') { return 'cabinet-window-must-still-be-created' }
    # 【W6.2 · 2026-10-18】选国家入口从 tab 搬到侧栏（用户：tab 只留权能和模组设置）。
    # 契约不变：必须存在选国家入口，且它打开的是 NationPick 面板。
    $side = [System.IO.File]::ReadAllText((Join-Path $Root 'UI\SideBar.cs'), [System.Text.Encoding]::UTF8)
    if ($side -notmatch 'Id = "nation"') { return 'nation-picker-button-must-stay' }
    if ($side -notmatch 'Panel = SideBarPanel\.NationPick') { return 'nation-entry-must-open-the-picker' }

    return ''
}

$violation = Get-Violation $ui $kw $np $main $localeSets
if ($violation -ne '') { Write-Host "CABINET_ENTRY_RED: $violation"; exit 1 }
Write-Host 'CABINET_ENTRY_GREEN: 重复的「通往内阁」按钮已删净；快捷键 / 国家列表 / 内阁创建三条保留入口完整'

$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$Ui, [string]$Kw, [string]$Np, [string]$Main, [hashtable]$Locales = $null)
    if ($null -eq $Locales) { $Locales = $localeSets }
    $v = Get-Violation $Ui $Kw $Np $Main $Locales
    if ($v -eq '') {
        Write-Host "CABINET_ENTRY_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

Test-Mutation 'button-came-back'          ($ui -replace 'var btnSettings', 'PowerButtonCreator.CreateSimpleButton("ClassicalEconomicsHudEntry", null, null, _tab.transform); var btnSettings') $kw $np $main
Test-Mutation 'tooltip-key-came-back'     ($ui -replace 'var btnSettings', 'var ClassicalEconomicsHudEntry = 1; var btnSettings') $kw $np $main
Test-Mutation 'entry-point-came-back'     $ui ($kw -replace 'public static void TryHotkeyOpen\(\)', 'public static void TryHotkeyOpen() { } public static void TryToolbarOpen()') $np $main
Test-Mutation 'hotkey-wiring-removed'     $ui $kw $np ($main -replace 'KingdomWindowIntegration\.TryHotkeyOpen\(\)', '')
Test-Mutation 'hotkey-stops-claiming'     $ui ($kw -replace 'if \(NationEngine\.Claim\(kingdom, year, out _\)\)', 'if (false)') $np $main
Test-Mutation 'picker-stops-opening'      $ui $kw ($np -replace 'CabinetV6Window\.OpenForRoleplay\(\)', '') $main
Test-Mutation 'cabinet-window-not-created' ($ui -replace 'CabinetWindow\.Create\(\);', '') $kw $np $main
Test-Mutation 'picker-button-removed'     $ui $kw ($np -replace 'CabinetV6Window\.OpenForRoleplay\(\)', '') $main

# 变异：语言里残留死键
$deadLocales = @{}
foreach ($k in $localeSets.Keys) { $deadLocales[$k] = @($localeSets[$k]) }
$deadLocales['ch.json'] = @($deadLocales['ch.json'] + 'economy_hud_entry')
Test-Mutation 'dead-locale-key'           $ui $kw $np $main $deadLocales

Write-Host ("CABINET_ENTRY_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
