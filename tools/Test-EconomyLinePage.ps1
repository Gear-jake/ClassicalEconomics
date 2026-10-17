param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 【R5.5 经济线页面契约】2026-10-17
#
# 内阁第 7 页「经济线」把 R5.1–R5.4 四个机制的真实状态摆出来，并给出两个**下令**按钮
# （专营令 / 皇店收购比例）。本门禁钉死：
#
#   1. 页面真的注册成第 7 页（枚举 / PageCount / PageKeys / 分发四处必须同时改 —
#      漏一处就会出现"点了没反应"或"页码错位"的经典 bug）；
#   2. **展示读同一份引擎接口**（NationDebt / NationMonopoly / PolicyEnforcement / RoyalVenture），
#      不复算、不估算 —— 展示与生效同源；
#   3. 这一页**只允许两处写入**（NationMonopoly.Set / RoyalVentureShare 档位），
#      禁止任何直接动钱动货的调用（Deposit / Withdraw / addMoney / takeResource / data.set）；
#   4. 王国面板有一行经济线摘要（只读）；
#   5. 16 个新键在 6 语言里都齐。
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

$win  = Read-T 'UI\CabinetWindow.cs'
$page = Read-T 'UI\CabinetWindow.EconomyLinePage.cs'
$king = Read-T 'Core\KingdomWindowIntegration.cs'
foreach ($pair in @(@('UI\CabinetWindow.cs', $win), @('UI\CabinetWindow.EconomyLinePage.cs', $page),
                    @('Core\KingdomWindowIntegration.cs', $king))) {
    if ([string]::IsNullOrWhiteSpace($pair[1])) { Write-Host "ECONLINE_RED: missing $($pair[0])"; exit 1 }
}
$locales = @{}
foreach ($lg in @('ch', 'en', 'zh_tw', 'ru', 'de', 'ja')) {
    $locales[$lg] = Read-T "Locales\$lg.json"
    if ([string]::IsNullOrWhiteSpace($locales[$lg])) { Write-Host "ECONLINE_RED: missing locale $lg"; exit 1 }
}

function Strip-Comments([string]$s) {
    $s = [regex]::Replace($s, '(?s)/\*.*?\*/', '')
    return ($s -replace '(?m)//.*$', '')
}

$RequiredKeys = @('cabinet_tab_economyline', 'cab_econ_no_nation', 'cab_econ_debt_title', 'cab_econ_debt_line',
    'cab_econ_debt_arrears', 'cab_econ_monopoly_title', 'cab_econ_monopoly_line', 'cab_econ_monopoly_none',
    'cab_econ_monopoly_none_word', 'cab_econ_monopoly_btn', 'cab_econ_monopoly_toast', 'cab_econ_enforce_title',
    'cab_econ_enforce_line', 'cab_econ_royal_title', 'cab_econ_royal_line', 'cab_econ_royal_none',
    'cab_econ_royal_btn', 'cab_econ_royal_toast', 'cab_econ_royal_hint', 'kingdom_econ_line')

function Get-Violation {
    param([string]$Win, [string]$Page, [string]$King, [hashtable]$Loc)

    # ── 1) 第 7 页注册四处齐全 ──
    if ($Win -notmatch 'enum CabinetPage \{[^}]*Bank, EconomyLine \}') { return 'page-enum-missing' }
    if ($Win -notmatch 'private const int PageCount = 7;') { return 'page-count-must-be-7' }
    if ($Win -notmatch '"cabinet_tab_bank", "cabinet_tab_economyline" \};') { return 'page-key-missing' }
    if ($Win -notmatch 'case CabinetPage\.EconomyLine: BuildEconomyLinePage\(\); break;') { return 'page-dispatch-missing' }

    # ── 2) 四个区块都读真实引擎 ──
    if ($Page -notmatch 'NationDebt\.DebtOf\(kingdom\)') { return 'debt-section-must-read-the-engine' }
    if ($Page -notmatch 'CabinetEconomy\.InterestDue\(debt\)') { return 'interest-must-use-the-shared-formula' }
    if ($Page -notmatch 'KingdomTreasury\.Get\(kingdom\)') { return 'treasury-readout-missing' }
    if ($Page -notmatch 'NationMonopoly\.Of\(kingdom\)') { return 'monopoly-section-must-read-the-engine' }
    if ($Page -notmatch 'NationMonopoly\.Set\(kingdom, next\)') { return 'monopoly-order-button-must-call-the-engine' }
    if ($Page -notmatch 'PolicyEnforcement\.OfId\(kid\)') { return 'enforcement-section-must-read-the-engine' }
    if ($Page -notmatch 'PolicyEnforcement\.AverageControl\(kingdom\)') { return 'control-readout-missing' }
    if ($Page -notmatch 'CabinetPressure\.Get\(kingdom\)') { return 'pressure-readout-missing' }
    if ($Page -notmatch 'RoyalVenture\.StockOf\(kingdom\)') { return 'royal-section-must-read-the-engine' }
    if ($Page -notmatch 'RoyalVenture\.GoodOf\(kingdom\)') { return 'royal-good-readout-missing' }
    if ($Page -notmatch 'cfg\.RoyalVentureShare = RoyalShareSteps\[') { return 'royal-share-order-must-write-the-config' }

    # ── 3) 只许两处写入；禁止直接动钱动货 ──
    foreach ($banned in @('CityTreasury.Deposit(', 'CityTreasury.Withdraw(', 'KingdomTreasury.Deposit(',
                          'KingdomTreasury.Withdraw(', 'addMoney(', 'takeResource(', 'data.set(')) {
        if ($Page -match [regex]::Escape($banned)) { return "page-must-not-touch-money-or-goods: $banned" }
    }
    # 未认领国家时必须提前返回（不给可点按钮）
    if ($Page -notmatch '(?s)if \(kingdom == null\)\s*\{[^}]*cab_econ_no_nation[^}]*return;\s*\}') { return 'must-bail-out-without-a-nation' }

    # ── 4) 王国面板一行 ──
    if ($King -notmatch 'kingdom_econ_line') { return 'kingdom-panel-econ-line-missing' }
    if ($King -notmatch 'NationDebt\.DebtOf\(econKingdom\)') { return 'kingdom-panel-must-read-the-debt-engine' }

    # ── 5) 6 语言齐 ──
    foreach ($lg in @('ch', 'en', 'zh_tw', 'ru', 'de', 'ja')) {
        foreach ($k in $RequiredKeys) {
            if ($Loc[$lg] -notmatch ('(?m)^\s*"' + [regex]::Escape($k) + '"\s*:')) { return "missing-locale-key: $k ($lg)" }
        }
    }
    return ''
}

$v = Get-Violation (Strip-Comments $win) (Strip-Comments $page) (Strip-Comments $king) $locales
if ($v -ne '') { Write-Host "ECONLINE_RED: $v"; exit 1 }
Write-Host 'ECONLINE_GREEN: 第 7 页注册四处齐全 + 四区块读真实引擎（国债/专营令/执行度/皇店）+ 两个下令按钮 + 页面禁止动钱动货 + 王国面板摘要行 + 6 语言 20 键齐备'

$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$Win, [string]$Page, [string]$King, [hashtable]$Loc)
    $vv = Get-Violation (Strip-Comments $Win) (Strip-Comments $Page) (Strip-Comments $King) $Loc
    if ($vv -eq '') {
        Write-Host "ECONLINE_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $vv"
}

Test-Mutation 'page-count-reverted'      ($win -replace 'private const int PageCount = 7;', 'private const int PageCount = 6;') $page $king $locales
Test-Mutation 'page-key-dropped'         ($win -replace '"cabinet_tab_bank", "cabinet_tab_economyline" \};', '"cabinet_tab_bank" };') $page $king $locales
Test-Mutation 'dispatch-dropped'         ($win -replace 'case CabinetPage\.EconomyLine: BuildEconomyLinePage\(\); break;', '') $page $king $locales
Test-Mutation 'debt-not-from-engine'     $win ($page -replace 'NationDebt\.DebtOf\(kingdom\)', '0L') $king $locales
Test-Mutation 'monopoly-order-unwired'   $win ($page -replace 'NationMonopoly\.Set\(kingdom, next\);', '') $king $locales
Test-Mutation 'enforcement-not-read'     $win ($page -replace 'PolicyEnforcement\.OfId\(kid\)', '1f') $king $locales
Test-Mutation 'royal-share-unwired'      $win ($page -replace 'cfg\.RoyalVentureShare = RoyalShareSteps\[', 'var unused = RoyalShareSteps[') $king $locales
Test-Mutation 'page-moves-money'         $win ($page -replace 'AddDivider\(DividerColor\);', 'AddDivider(DividerColor); KingdomTreasury.Deposit(kingdom, 1L, default, "x");') $king $locales
Test-Mutation 'no-nation-bailout-gone'   $win ($page -replace 'if \(kingdom == null\)', 'if (false)') $king $locales
Test-Mutation 'kingdom-line-dropped'     $win $page ($king -replace 'kingdom_econ_line', 'x_econ_line') $locales
$locBad = @{}
foreach ($k in $locales.Keys) { $locBad[$k] = $locales[$k] }
$locBad['ru'] = ($locBad['ru'] -replace '(?m)^\s*"cab_econ_royal_btn"\s*:.*\r?\n', '')
Test-Mutation 'locale-key-dropped'       $win $page $king $locBad

Write-Host ("ECONLINE_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
