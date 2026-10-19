$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$utf8 = New-Object System.Text.UTF8Encoding($false)
$source = [System.IO.File]::ReadAllText((Join-Path $root 'UI\EconomyHUD.cs'), $utf8)
$charts = [System.IO.File]::ReadAllText((Join-Path $root 'UI\EconomyHUD.Charts.cs'), $utf8)
$pattern = 'OnWorldUnavailable\(\).*ClearWorldCaches\(\).*private static void ClearWorldCaches\(\).*_seriesPool\.Clear\(\);.*_chartSeriesEntryPool\.Clear\(\);.*_rankBuf\.Clear\(\);.*_dynIndex\.Clear\(\);.*_dynLastSeen\.Clear\(\);.*_dynSeenBuf\.Clear\(\);.*_keepIds\.Clear\(\);'

# ─────────────────────────────────────────────────────────────────────────────
# 【task-7 · 2026-10-19】HUD 在 ui_scale=3.0 下压字/错位
# 缺陷（实机截图 25-hud-left.png）：面板**恒为 380×560**，而字号/行高走 `Fs()`（× ui_scale）⇒
# 放大到 3.0 就是"文字比卡片大 2.5 倍"：统计行挤成 `0.0.000`、标题折行错位。
# 不变量：① 面板尺寸随 ui_scale（1.2 档 = 原尺寸，作回归基线）；② 高度夹到屏幕可视高；
#         ③ ui_scale 变了自愈重算（否则改完缩放面板还是旧宽度）；④ 写死宽度（图例行）也随缩放。
# ─────────────────────────────────────────────────────────────────────────────
function Get-Violation {
    param([string]$Source, [string]$Charts)
    if (-not [Regex]::IsMatch($Source, $pattern, [Text.RegularExpressions.RegexOptions]::Singleline)) {
        return 'chart-pools-retain-old-world-names-and-values'
    }
    # ① 面板尺寸随 ui_scale，因子以 1.2 为基线
    if ($Source -notmatch 'return Mathf\.Max\(1f, s / 1\.2f\);') { return 'hud-panel-scale-must-use-the-1.2-baseline' }
    if ($Source -notmatch 'float w = PanelWidth \* k;') { return 'hud-panel-width-must-follow-the-scale' }
    if ($Source -notmatch 'float h = PanelHeight \* k;') { return 'hud-panel-height-must-follow-the-scale' }
    # ② 高度夹到屏幕可视高（否则 3.0 下面板比屏幕还高 ⇒ 越界）
    if ($Source -notmatch 'float maxH = LayoutHeight\(\) - 2f \* 12f;') { return 'hud-panel-height-must-be-clamped-to-the-screen' }
    if ($Source -notmatch 'private static float LayoutHeight\(\)') { return 'hud-must-compute-the-visible-height' }
    # ③ ui_scale 变了要自愈（重算面板尺寸），否则用户改完缩放面板还是旧宽度 ⇒ 继续压字
    if ($Source -notmatch 'private void EnsurePanelScale\(\)') { return 'hud-panel-scale-self-heal-missing' }
    if ($Source -notmatch '_panelRect\.sizeDelta = Size;') { return 'hud-panel-scale-must-reapply-the-size' }
    if ($Source -notmatch '(?s)RefreshCurrentSection\(\)\s*\{\s*EnsurePanelScale\(\);') { return 'hud-refresh-must-ensure-the-panel-scale' }
    # ④ 图例行写死宽度随缩放（3.0 下文字 3 倍、行宽还是 250 ⇒ 压字）
    if ($Charts -notmatch 'rowEl\.preferredWidth = 250f \* UiK;') { return 'hud-legend-width-must-follow-the-scale' }
    return ''
}

$v = Get-Violation $source $charts
if ($v -ne '') { Write-Host "HUD_WORLD_CACHE_RED: $v"; exit 1 }
Write-Host 'HUD_WORLD_CACHE_GREEN: chart pools release old-world data + HUD 面板/图例尺寸随 ui_scale 自适应（1.2 基线 + 屏幕高夹取 + 自愈重算）'

$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$Source2, [string]$Charts2)
    $vv = Get-Violation $Source2 $Charts2
    if ($vv -eq '') { Write-Host "HUD_WORLD_CACHE_RED: mutation '$Name' did not turn RED (gate not sensitive)"; exit 1 }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $vv"
}

Test-Mutation 'pool-release-removed' ($source -replace '_seriesPool\.Clear\(\);', '') $charts
Test-Mutation 'pool-release-removed-keepids' ($source -replace '_keepIds\.Clear\(\);', '') $charts
# 【task-7】把"随缩放"改回写死 ⇒ 必须变红
Test-Mutation 'panel-size-back-to-fixed' ($source -replace 'float w = PanelWidth \* k;', 'float w = PanelWidth;') $charts
Test-Mutation 'panel-scale-baseline-broken' ($source -replace 'return Mathf\.Max\(1f, s / 1\.2f\);', 'return 1f;') $charts
Test-Mutation 'panel-height-unclamped' ($source -replace 'float maxH = LayoutHeight\(\) - 2f \* 12f;', 'float maxH = 100000f;') $charts
Test-Mutation 'panel-scale-selfheal-removed' ($source -replace 'EnsurePanelScale\(\);', '') $charts
Test-Mutation 'legend-width-back-to-fixed' $source ($charts -replace 'rowEl\.preferredWidth = 250f \* UiK;', 'rowEl.preferredWidth = 250f;')

Write-Host ("HUD_WORLD_CACHE_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
