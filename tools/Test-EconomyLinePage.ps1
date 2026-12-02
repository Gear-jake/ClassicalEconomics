param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 【R5.5 经济线页面契约】2026-10-17 ／ 【D6 2026-11-12 收窄】
#
# 内阁第 7 页「经济线」把古典合法的两个机制的真实状态摆出来，并给出一个**下令**按钮（专营令＝榷令）。
# 本门禁钉死：
#
#   1. 页面真的注册成第 5 页（W3-A：页签 7 → 5，法典页与银行页删除）（枚举 / PageCount / PageKeys / 分发四处必须同时改 —
#      漏一处就会出现"点了没反应"或"页码错位"的经典 bug）；
#   2. **展示读同一份引擎接口**（NationMonopoly / PolicyEnforcement / CabinetPressure），
#      不复算、不估算 —— 展示与生效同源；
#   3. 这一页**只允许一处写入**（NationMonopoly.Set 下令），
#      禁止任何直接动钱动货的调用（Deposit / Withdraw / addMoney / takeResource / data.set）；
#   4. 未认领国家时整页只显示一行提示（不给可点按钮）；
#   5. 语言键在 6 语言里都齐。
#
# 【D6 · 2026-11-12 用户裁定】国债（NationDebt）与皇店/王室专营（RoyalVenture）古典时代没有这个概念
#   ⇒ 第 ① 块（国债/欠息）与第 ④ 块（王室专营收购比例）+ 王国面板的「经济线摘要一行」全部移除。
#   本门禁同步删掉：debt/interest/royal 四条的引擎断言、kingdom_econ_line 那一行断言，
#   以及 7 个只属于被删块的键（cab_econ_debt_* ×3 / cab_econ_royal_* ×5 / kingdom_econ_line）——
#   这些键的**六语清理由 1-C 负责**，门禁不再要求它们存在。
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

# 【D6】被删的两块（国债 / 王室专营）对应的键不再要求存在；这些键的六语清理由 1-C 负责。
$RequiredKeys = @('cabinet_tab_economyline', 'cab_econ_no_nation',
    'cab_econ_monopoly_title', 'cab_econ_monopoly_line', 'cab_econ_monopoly_none',
    'cab_econ_monopoly_none_word', 'cab_econ_monopoly_btn', 'cab_econ_monopoly_toast', 'cab_econ_enforce_title',
    'cab_econ_enforce_line')

function Get-Violation {
    param([string]$Win, [string]$Page, [string]$King, [hashtable]$Loc)

    # ── 1) 第 7 页注册四处齐全 ──
    # 【Wave6 · 2026-11-15】允许在 EconomyLine 之后**追加**页面（新增 CabinetPage.Tech）：
    # 契约内核不变 —— Diplomacy 仍是 default 分支之前的最后一个显式枚举、EconomyLine 仍存在。
    if ($Win -notmatch 'enum CabinetPage \{[^}]*Diplomacy, EconomyLine(, [A-Za-z]+)* \}') { return 'page-enum-missing' }
    # 【Wave6 · 2026-11-15】页签 5 → 6（新增「时代」页）：断言改为当前真值，变异改为 6 → 7。
    if ($Win -notmatch 'private const int PageCount = 5;') { return 'page-count-must-be-5' }
    # 【Wave6】允许在 economyline 之后追加页签键（新增 cabinet_tab_tech）；前缀顺序契约不变。
    if ($Win -notmatch '"cabinet_tab_diplomacy", "cabinet_tab_economyline"(, "[a-z_]+")* \};') { return 'page-key-missing' }
    if ($Win -notmatch 'case CabinetPage\.EconomyLine: BuildEconomyLinePage\(\); break;') { return 'page-dispatch-missing' }

    # ── 2) 两个区块都读真实引擎（D6：国债 / 王室专营两块已删） ──
    if ($Page -notmatch 'NationMonopoly\.Of\(kingdom\)') { return 'monopoly-section-must-read-the-engine' }
    if ($Page -notmatch 'NationMonopoly\.Set\(kingdom, next\)') { return 'monopoly-order-button-must-call-the-engine' }
    if ($Page -notmatch 'PolicyEnforcement\.OfId\(kid\)') { return 'enforcement-section-must-read-the-engine' }
    if ($Page -notmatch 'PolicyEnforcement\.AverageControl\(kingdom\)') { return 'control-readout-missing' }
    if ($Page -notmatch 'CabinetPressure\.Get\(kingdom\)') { return 'pressure-readout-missing' }
    # 负断言：被移除的两个引擎不许以任何形式复活
    if ($Page -match 'NationDebt|RoyalVenture|cab_econ_debt_|cab_econ_royal_') { return 'removed-debt-and-royal-sections-must-stay-deleted' }

    # ── 3) 只许一处写入；禁止直接动钱动货 ──
    foreach ($banned in @('CityTreasury.Deposit(', 'CityTreasury.Withdraw(', 'KingdomTreasury.Deposit(',
                          'KingdomTreasury.Withdraw(', 'addMoney(', 'takeResource(', 'data.set(')) {
        if ($Page -match [regex]::Escape($banned)) { return "page-must-not-touch-money-or-goods: $banned" }
    }
    # 未认领国家时必须提前返回（不给可点按钮）
    if ($Page -notmatch '(?s)if \(kingdom == null\)\s*\{[^}]*cab_econ_no_nation[^}]*return;\s*\}') { return 'must-bail-out-without-a-nation' }

    # ── 4) 王国面板不再有经济线摘要行（D6 随国债/皇店一起删）──
    if ($King -match 'NationDebt\.|RoyalVenture\.|kingdom_econ_line') { return 'kingdom-panel-econ-line-must-stay-deleted' }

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
Write-Host 'ECONLINE_GREEN: 第 7 页注册四处齐全 + 两区块读真实引擎（专营令/执行度）+ 一个下令按钮 + 页面禁止动钱动货 + 6 语言 10 键齐备（D6：国债/皇店已删除）'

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

Test-Mutation 'page-count-reverted'      ($win -replace 'private const int PageCount = 5;', 'private const int PageCount = 6;') $page $king $locales
Test-Mutation 'page-key-dropped'         ($win -replace '"cabinet_tab_economyline"', '"cabinet_tab_removed"') $page $king $locales
Test-Mutation 'dispatch-dropped'         ($win -replace 'case CabinetPage\.EconomyLine: BuildEconomyLinePage\(\); break;', '') $page $king $locales
Test-Mutation 'debt-section-resurrected' $win ($page -replace 'long kid = NationEngine\.NationKingdomId;', 'long kid = NationEngine.NationKingdomId; long __d = NationDebt.DebtOf(null);') $king $locales
Test-Mutation 'royal-section-resurrected' $win ($page -replace 'long kid = NationEngine\.NationKingdomId;', 'long kid = NationEngine.NationKingdomId; long __r = RoyalVenture.StockOf(null);') $king $locales
Test-Mutation 'monopoly-order-unwired'   $win ($page -replace 'NationMonopoly\.Set\(kingdom, next\);', '') $king $locales
Test-Mutation 'enforcement-not-read'     $win ($page -replace 'PolicyEnforcement\.OfId\(kid\)', '1f') $king $locales
Test-Mutation 'page-moves-money'         $win ($page -replace 'AddDivider\(DividerColor\);', 'AddDivider(DividerColor); KingdomTreasury.Deposit(kingdom, 1L, default, "x");') $king $locales
Test-Mutation 'no-nation-bailout-gone'   $win ($page -replace 'if \(kingdom == null\)', 'if (false)') $king $locales
Test-Mutation 'kingdom-line-resurrected' $win $page ($king -replace 'kingdom_law_enforcement', 'kingdom_econ_line') $locales
$locBad = @{}
foreach ($k in $locales.Keys) { $locBad[$k] = $locales[$k] }
$locBad['ru'] = ($locBad['ru'] -replace '(?m)^\s*"cab_econ_monopoly_btn"\s*:.*\r?\n', '')
Test-Mutation 'locale-key-dropped'       $win $page $king $locBad

Write-Host ("ECONLINE_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
