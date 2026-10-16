param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 【图表历史窗口契约】2026-10-17 用户要求：
#   「不是时间 300 年，是**显示的记录** 300 年」
#
# 背景：图表横轴原来只能铺约 50 年 —— 因为 `HistoryService` 的环形缓冲只留 50 条快照
#（一个快照 = 一年），图表默认也只取 50 点；内阁图表/城市面板小图更短（40）。
#
# 本门禁钉死：
#   1. **唯一真源**：`HistoryService.Capacity` 必须为 300（可显示的年数）；
#   2. **不许再写死**：所有消费方（HUD 的 GDP 图 / 基尼图、内阁图表、城市面板小图）
#      一律引用 `HistoryService.Capacity`，禁止出现 `GetRecent(40)` / `maxPoints = 50` 之类字面量；
#   3. 环形缓冲的读写/清空/落盘都按 Capacity 走（`Serialize` 按 `_count` 全量写出，
#      不许为了"省体积"悄悄截断到几十条）。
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

$hist = Read-T 'Services\HistoryService.cs'
$charts = Read-T 'UI\EconomyHUD.Charts.cs'
$cabChart = Read-T 'UI\CabinetWindow.Chart.cs'
$cityKit = Read-T 'UI\CityPanelKit.cs'
foreach ($pair in @(@('Services\HistoryService.cs', $hist), @('UI\EconomyHUD.Charts.cs', $charts),
                    @('UI\CabinetWindow.Chart.cs', $cabChart), @('UI\CityPanelKit.cs', $cityKit))) {
    if ([string]::IsNullOrWhiteSpace($pair[1])) { Write-Host "HISTORY_WINDOW_RED: missing $($pair[0])"; exit 1 }
}

function Get-Violation {
    param([string]$Hist, [string]$Charts, [string]$CabChart, [string]$CityKit)

    # ── 1) 唯一真源 = 300 年 ──
    if ($Hist -notmatch 'public const int Capacity = 300;') { return 'capacity-must-be-300-years' }
    if ($Hist -match 'private const int Capacity') { return 'capacity-must-be-public-single-source' }

    # ── 2) 消费方一律引用真源，不许写死 ──
    if ($Charts -notmatch 'AddGdpChart\(int maxPoints = HistoryService\.Capacity') { return 'gdp-chart-must-use-the-single-source' }
    if ($Charts -notmatch 'AddGiniChart\(int maxPoints = HistoryService\.Capacity\)') { return 'gini-chart-must-use-the-single-source' }
    if ($CabChart -notmatch 'HistoryService\.GetRecent\(HistoryService\.Capacity\)') { return 'cabinet-chart-must-use-the-single-source' }
    if ($CityKit -notmatch 'HistoryService\.GetRecent\(HistoryService\.Capacity\)') { return 'city-panel-chart-must-use-the-single-source' }
    foreach ($pair in @(@('charts', $Charts), @('cabinet-chart', $CabChart), @('city-panel', $CityKit))) {
        if ($pair[1] -match 'GetRecent\(40\)|GetRecent\(50\)|maxPoints = 50|maxPoints = 40') {
            return "hardcoded-window-came-back: $($pair[0])"
        }
    }

    # ── 3) 环形缓冲 + 落盘都按 Capacity ──
    if ($Hist -notmatch 'new EconomySnapshot\[Capacity\]') { return 'ring-buffer-must-use-capacity' }
    if ($Hist -notmatch '% Capacity') { return 'ring-indexing-must-wrap-by-capacity' }
    if ($Hist -notmatch '(?s)public static string Serialize\(\).*?for \(int i = 0; i < _count; i\+\+\)') {
        return 'serialize-must-write-all-entries'
    }
    return ''
}

$violation = Get-Violation $hist $charts $cabChart $cityKit
if ($violation -ne '') { Write-Host "HISTORY_WINDOW_RED: $violation"; exit 1 }
Write-Host 'HISTORY_WINDOW_GREEN: 历史缓冲 300 条（= 300 年）且是唯一真源；HUD 两张图 + 内阁图表 + 城市面板小图全部引用它，无写死窗口'

$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$Hist, [string]$Charts, [string]$CabChart, [string]$CityKit)
    $v = Get-Violation $Hist $Charts $CabChart $CityKit
    if ($v -eq '') {
        Write-Host "HISTORY_WINDOW_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

Test-Mutation 'capacity-back-to-50'      ($hist -replace 'public const int Capacity = 300;', 'private const int Capacity = 50;') $charts $cabChart $cityKit
Test-Mutation 'gdp-chart-hardcoded'      $hist ($charts -replace 'AddGdpChart\(int maxPoints = HistoryService\.Capacity', 'AddGdpChart(int maxPoints = 50') $cabChart $cityKit
Test-Mutation 'gini-chart-hardcoded'     $hist ($charts -replace 'AddGiniChart\(int maxPoints = HistoryService\.Capacity\)', 'AddGiniChart(int maxPoints = 50)') $cabChart $cityKit
Test-Mutation 'cabinet-chart-hardcoded'  $hist $charts ($cabChart -replace 'HistoryService\.GetRecent\(HistoryService\.Capacity\)', 'HistoryService.GetRecent(40)') $cityKit
Test-Mutation 'city-panel-hardcoded'     $hist $charts $cabChart ($cityKit -replace 'HistoryService\.GetRecent\(HistoryService\.Capacity\)', 'HistoryService.GetRecent(40)')
Test-Mutation 'serialize-truncated'      ($hist -replace 'for \(int i = 0; i < _count; i\+\+\)', 'for (int i = 0; i < 50; i++)') $charts $cabChart $cityKit
Test-Mutation 'ring-stops-using-capacity' ($hist -replace 'new EconomySnapshot\[Capacity\]', 'new EconomySnapshot[512]') $charts $cabChart $cityKit

Write-Host ("HISTORY_WINDOW_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
