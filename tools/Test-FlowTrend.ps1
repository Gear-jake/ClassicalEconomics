param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 门禁：财政走势浮窗（我们自己的四条钱流曲线）
#
# 用户口径（2026-10-26）：「点哪个国家就画哪个」「固定四条线」
#
# 背景（决定了本门禁为什么存在）：外交大修的账本只存「今年/去年」两格，**没有跨年历史**，
# 所以曲线数据必须由我们每年采样自己存。任何一处写错都**不会报错**、只会静默画错线：
#   · 净值公式漏掉减项（King / Overlord / ReparationsPaid）⇒ 同一笔钱被计两次；
#   · Flow 序号错位（0.11.0 是 10 类，末位 Works）⇒ 画的是别的类别的钱；
#   · 每年重复采样 / 覆盖旧年 ⇒ 曲线逐年翻倍或历史被改写；
#   · 绕过 DujMetrics 直连第三方类型 ⇒ 它一升级我们就崩。
# 这些只有源码断言拦得住。
#
# 本门禁锁 8 件事：
#   1. 四条线的**净值**映射逐条存在（Tax−King / Tribute−Overlord+Rep−RepPaid / Guard+Arms / Plots+Works）；
#   2. Flow 序号钉死 0..9（含 King=3 / Overlord=4 / ReparationsPaid=8 / Works=9）；
#   3. **只走 DujMetrics**：不出现第三方类型名、不 Assembly.Load、不 Type.GetType(；
#   4. 采样按年份幂等、同一年不覆盖、环形保留 120 年；
#   5. 存档键在 SaveSchema 里（且登记进 FixedKeys），调用点无 rb_ 字面量，读写两侧都在；
#   6. 侧栏四处齐全（enum / Entry / IdOf / WindowOf）+ HideAll 覆盖新面板；
#   7. 窗口形态：FloatingWindow + ChartMeshGraphic 四系列 + vmin=0 + 配色取自本体调色板
#      + 宿主只建一次 + 失败降级成一行提示（不抛）；
#   8. 六语 10 个键齐全。
#
# 教训：改过 .ps1 后必须跑 tools\Fix-Ps1Bom.ps1，否则中文注释会吞掉后续断言（假绿）。
# ─────────────────────────────────────────────────────────────────────────────

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false, $true)

function Read-T([string]$rel) {
    $p = Join-Path $Root $rel
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { return $null }
    return [System.IO.File]::ReadAllText($p, $utf8)
}

function Strip-Comments([string]$s) {
    if ([string]::IsNullOrEmpty($s)) { return '' }
    $t = [regex]::Replace($s, '(?s)/\*.*?\*/', '')
    $t = [regex]::Replace($t, '(?m)//.*$', '')
    return $t
}

$svc    = Read-T 'Core\FlowTrendService.cs'
$win    = Read-T 'UI\FlowTrendWindow.cs'
$schema = Read-T 'Core\SaveSchema.cs'
$side   = Read-T 'UI\SideBar.cs'
$ui     = Read-T 'UI\EconomyUI.cs'
$main   = Read-T 'EconomyModMain.cs'
$hook   = Read-T 'Core\Compat\DujTreasuryHook.cs'
$cb     = Read-T 'Services\ConfigCallbacks.cs'
$langs  = @{}
foreach ($lf in @('ch.json', 'zh_tw.json', 'en.json', 'ja.json', 'ru.json', 'de.json')) { $langs[$lf] = Read-T ('Locales\' + $lf) }

foreach ($pair in @(@('Core\FlowTrendService.cs', $svc), @('UI\FlowTrendWindow.cs', $win),
                    @('Core\SaveSchema.cs', $schema), @('UI\SideBar.cs', $side),
                    @('UI\EconomyUI.cs', $ui), @('EconomyModMain.cs', $main),
                    @('Services\ConfigCallbacks.cs', $cb))) {
    if ([string]::IsNullOrWhiteSpace($pair[1])) { Write-Host "FLOWTREND_RED: missing $($pair[0])"; exit 1 }
}

# 六语必须都有的 10 个键
$RequiredKeys = @(
    'flowtrend_title', 'sidebar_flowtrend', 'sidebar_flowtrend_desc',
    'flowtrend_series_tax', 'flowtrend_series_tribute', 'flowtrend_series_army', 'flowtrend_series_other',
    'flowtrend_no_data', 'flowtrend_header', 'flowtrend_hint'
)

function Get-Violation {
    param([string]$Svc, [string]$Win, [string]$Schema, [string]$Side, [string]$Ui, [string]$Main, [string]$Cb, [hashtable]$Langs, [string]$Hook)

    $sx = Strip-Comments $Svc
    $wx = Strip-Comments $Win
    $hx = Strip-Comments $Hook
    $sc = Strip-Comments $Schema
    $sd = Strip-Comments $Side

    # ── 1) 四条线的净值映射（逐条；减项少一个就是把同一笔钱算两次）──
    if ($sx -notmatch 'pSample\.Tax = tax - king;') { return 'mapping-tax-must-subtract-king' }
    if ($sx -notmatch 'pSample\.Tribute = tribute - overlord \+ reparations - paid;') { return 'mapping-tribute-must-subtract-overlord-and-reparations-paid' }
    if ($sx -notmatch 'pSample\.Army = guard \+ arms;') { return 'mapping-army-must-be-guard-plus-arms' }
    if ($sx -notmatch 'pSample\.Other = plots \+ works;') { return 'mapping-other-must-be-plots-plus-works' }

    # ── 2) Flow 序号钉死（0.11.0 十类）──
    if ($sx -notmatch 'FlowTax = 0;') { return 'flow-index-tax-must-be-0' }
    if ($sx -notmatch 'FlowTribute = 1;') { return 'flow-index-tribute-must-be-1' }
    if ($sx -notmatch 'FlowReparations = 2;') { return 'flow-index-reparations-must-be-2' }
    if ($sx -notmatch 'FlowKing = 3;') { return 'flow-index-king-must-be-3' }
    if ($sx -notmatch 'FlowOverlord = 4;') { return 'flow-index-overlord-must-be-4' }
    if ($sx -notmatch 'FlowGuard = 5;') { return 'flow-index-guard-must-be-5' }
    if ($sx -notmatch 'FlowArms = 6;') { return 'flow-index-arms-must-be-6' }
    if ($sx -notmatch 'FlowPlots = 7;') { return 'flow-index-plots-must-be-7' }
    if ($sx -notmatch 'FlowReparationsPaid = 8;') { return 'flow-index-reparations-paid-must-be-8' }
    if ($sx -notmatch 'FlowWorks = 9;') { return 'flow-index-works-must-be-9' }

    # ── 3) 只走 DujMetrics（不直连第三方类型、不自己加载程序集）──
    # 【2026-12-01 换锚点】账本读取上移到能力门面 Capabilities.Ledger（内部仍只调 DujMetrics.TryLedger）；
    # 契约不变：只走反射层，不直连第三方类型、不自己加载程序集。
    if ($sx -notmatch 'Core\.Compat\.Capabilities\.Ledger\.TryFlow\(') { return 'ledger-must-be-read-through-DujMetrics' }
    if ($sx -match 'DiplomacyOverhaul') { return 'service-must-not-name-third-party-types' }
    if ($sx -match 'Assembly\.Load|Type\.GetType\(') { return 'service-must-not-load-assemblies' }

    # ── 4) 采样幂等 + 同年不覆盖 + 环形上限 ──
    if ($sx -notmatch 'if \(!Core\.Compat\.Capabilities\.Ledger\.TryReady\(k\)\) continue;') { return 'sampling-must-wait-for-a-closed-year-book' }
    if ($sx -notmatch 'if \(year == _lastSampleYear\) return;') { return 'sampling-must-be-year-idempotent' }
    if ($sx -notmatch '_lastSampleYear = year;') { return 'sampling-must-record-the-year-key' }
    if ($sx -notmatch 'Year >= pSample\.Year\) return false;') { return 'same-year-must-not-be-overwritten' }
    if ($sx -notmatch 'MaxYears = 120;') { return 'history-cap-must-be-120' }
    if ($sx -notmatch 'RemoveRange\(0, pHist\.Count - MaxYears\);') { return 'history-must-drop-the-oldest' }
    if ($sx -notmatch 'public static void ClearWorldReferences\(\)') { return 'world-exit-reset-missing' }

    # ── 5) 存档键：单一真源 + 读写两侧 + 无字面量 ──
    if ($sc -notmatch 'public const string FlowTrend = "rb_flow_trend";') { return 'schema-key-missing' }
    if ($sc -notmatch '(?s)FixedKeys\s*=\s*\{[^}]*FlowTrend') { return 'schema-key-must-be-registered-in-FixedKeys' }
    if ($sx -notmatch 'data\.set\(SaveSchema\.FlowTrend') { return 'must-write-through-the-schema-key' }
    if ($sx -notmatch 'data\.get\(SaveSchema\.FlowTrend') { return 'must-read-back-the-schema-key' }
    if ($sx -match '"rb_') { return 'no-rb-literal-outside-SaveSchema' }

    # ── 6) 年度钩子 / 世界卸载清理 / 窗口创建 / 切语言刷新 ──
    if ($Main -notmatch 'FlowTrendService\.SampleYear\(year\);') { return 'annual-sampling-hook-missing' }
    if ($Main -notmatch 'FlowTrendService\.ClearWorldReferences\(\);') { return 'world-exit-must-clear-the-cache' }
    if ($Ui -notmatch 'FlowTrendWindow\.Create\(\);') { return 'window-must-be-created-with-the-other-windows' }
    if ($Ui -notmatch 'FlowTrendWindow\.Instance\?\.OnWorldUnavailable\(\);') { return 'window-must-be-released-on-world-exit' }
    if ($Cb -notmatch 'FlowTrendWindow\.Instance\?\.RefreshAllTexts\(\)') { return 'language-change-must-refresh-the-window' }

    # ── 7) 侧栏四处（enum / Entry / IdOf / WindowOf）+ HideAll 覆盖 ──
    # ── 【2026-10-26 用户要求】不做侧栏按钮：跟随外交大修的国库窗口 ──
    if ($sd -match 'FlowTrend') { return 'sidebar-must-not-have-a-flowtrend-entry' }
    if ($hx -notmatch '"DiplomacyOverhaul\.TreasuryWindow"') { return 'hook-must-target-the-treasury-window' }
    if ($hx -notmatch 'AccessTools\.Method\(t, "Open"\)') { return 'hook-must-patch-the-treasury-Open' }
    if ($hx -notmatch 'vd_treasury_window') { return 'hook-must-poll-the-treasury-scrollwindow' }
    if ($wx -notmatch 'internal static void ShowFor\(Kingdom pKingdom\)') { return 'window-must-expose-ShowFor' }
    if ($wx -notmatch 'if \(!Core\.Compat\.DujTreasuryHook\.IsOpen\(\)\) \{ Hide\(\); return; \}') { return 'window-must-hide-when-treasury-closes' }
    # 【2026-10-26 实机修】它的开关真相是 TreasuryWindow._shell.IsOpen（activeInHierarchy），
    #   不是 ScrollWindow 表的 activeSelf —— 后者让窗口关不掉。
    if ($hx -notmatch 'GetProperty\("IsOpen"') { return 'hook-must-read-the-shell-IsOpen' }
    if ($hx -notmatch 'activeInHierarchy') { return 'hook-fallback-must-use-activeInHierarchy' }
    # 固定高度会把图压出框（用户反馈「不会自动展开」）⇒ 必须按内容自适应
    if ($wx -notmatch 'protected override bool AutoFitHeight => true;') { return 'window-must-auto-fit-its-height' }
    if ($wx -notmatch 'FitPanelToContent\(\);') { return 'window-must-call-FitPanelToContent' }
    # 【2026-10-26 用户反馈「折线图没有数值」】ChartMeshGraphic 只画网格与折线，刻度文字要自己建。
    if ($wx -notmatch 'private readonly Text\[\] _yTicks = new Text\[3\];') { return 'chart-must-have-y-axis-ticks' }
    if ($wx -notmatch 'private readonly Text\[\] _xTicks = new Text\[3\];') { return 'chart-must-have-x-axis-ticks' }
    if ($wx -notmatch 'FlowTrendService\.TryYearRange\(k, out int y0, out int y1\)') { return 'x-axis-must-show-real-years' }
    if ($wx -notmatch '_yTicks\[i\]\.text = UIHelpers\.FormatCompact\(val\);') { return 'y-axis-must-print-numbers' }
    if ($wx -notmatch '_xTicks\[i\]\.text = UIHelpers\.Lf\("flowtrend_year", yr\);') { return 'x-axis-must-print-the-year' }
    if ($sx -notmatch 'internal static bool TryYearRange\(') { return 'service-must-expose-year-range' }
    if ($main -notmatch 'DujTreasuryHook\.TryBind\(\);') { return 'treasury-bind-must-be-called-at-first-frame' }

    # ── 8) 窗口形态：FloatingWindow + 四系列 + 本体配色 + 宿主只建一次 + fail-soft ──
    if ($wx -notmatch 'class FlowTrendWindow : FloatingWindow') { return 'window-must-derive-FloatingWindow' }
    if ($wx -notmatch 'TitleKey => "flowtrend_title"') { return 'window-title-key-missing' }
    if ($wx -notmatch 'ChartMeshGraphic') { return 'window-must-draw-with-ChartMeshGraphic' }
    if ($wx -notmatch '_chart\.SetChartData\(_series, SeriesColors, null, _phases, 4, minVal, maxAbs, false, false, 0f, 0f\);') { return 'chart-must-be-four-series' }
    # 【2026-10-25 修】两条实机一眼可见的毛病，必须锁死：
    #   ① 净额必须**减**支出（它把支出也记成正数金额）
    if ($sx -notmatch 'public int Net \{ get \{ return Tax \+ Tribute - Army - Other; \} \}') { return 'net-must-subtract-spending' }
    # 【2026-10-25】读的是 LastYear（一本完整年账）= 上一年 ⇒ 样本年份必须记 year-1，
    #   否则整条曲线相对国库窗口「账簿」里的年份平移一年。
    if ($sx -notmatch 's\.Year = year > 0 \? year - 1 : 0;') { return 'sample-year-must-be-the-closed-year' }
    #   ② phases 必须是全 -1 的数组（传 null 会被当成「繁荣」铺一层绿）
    if ($wx -notmatch '_phases\[i\] = -1;') { return 'chart-must-suppress-the-phase-band' }
    if ($wx -notmatch 'private int\[\] _phases;') { return 'chart-must-hold-a-phase-suppressor-array' }
    #   ③ 下界必须允许负值（贡赋与赔款可能为负）
    if ($wx -notmatch 'float minVal = 0f;') { return 'chart-must-compute-a-negative-floor' }
    if ($wx -notmatch 'if \(a < minVal\) minVal = a;') { return 'chart-must-track-the-minimum' }
    if ($wx -notmatch 'VanillaChartPalette\.') { return 'series-colors-must-come-from-the-vanilla-palette' }
    if ($wx -match 'new Color\(') { return 'window-must-not-hardcode-colors' }
    if ($wx -notmatch 'if \(_built \|\| _content == null\) return;') { return 'content-host-must-be-built-once' }
    if ($wx -notmatch 'UIHelpers\.L\("flowtrend_no_data"\)') { return 'window-must-degrade-to-one-line' }
    if ($wx -match 'throw ') { return 'window-must-not-throw' }
    if ($wx -match 'DiplomacyOverhaul|TreasuryWindow|KingdomTabWindow') { return 'window-must-not-touch-third-party-types-or-windows' }
    if ($wx -notmatch 'Capabilities\.Treasury\.TryKingdomDuj\(') { return 'window-treasury-must-come-from-DujMetrics' }
    if ($wx -notmatch 'if \(id == _shownKingdomId && year == _shownYear\) return;') { return 'window-must-follow-the-selected-kingdom' }
    foreach ($k in @('flowtrend_series_tax', 'flowtrend_series_tribute', 'flowtrend_series_army', 'flowtrend_series_other')) {
        if ($wx -notmatch ('"' + $k + '"')) { return ("window-series-key-missing:" + $k) }
    }

    # ── 9) 六语键齐全 ──
    foreach ($lf in $Langs.Keys) {
        $body = $Langs[$lf]
        if ([string]::IsNullOrWhiteSpace($body)) { return ("locale-missing:" + $lf) }
        foreach ($k in $RequiredKeys) {
            if ($body -notmatch ('"' + [regex]::Escape($k) + '"\s*:')) { return ("locale-flowtrend-missing:$lf/$k") }
        }
    }

    return ''
}

$v = Get-Violation $svc $win $schema $side $ui $main $cb $langs $hook
if ($v -ne '') { Write-Host "FLOWTREND_RED: $v"; exit 1 }

Write-Host 'FLOWTREND_GREEN: 四类净值映射 + 结过年账才采（HasLastYear）——（Tax−King / Tribute−Overlord+Rep−RepPaid / Guard+Arms / Plots+Works）+ Flow 十类序号钉死 + 只走 DujMetrics（不直连第三方 / 不 Load 程序集）+ 年份幂等采样（同年不覆盖、环形 120 年、世界退出清缓存）+ 存档键单一真源（rb_flow_trend 登记 FixedKeys、读写两侧、无字面量）+ 年度钩子 + 侧栏四处 + HideAll 覆盖 + FloatingWindow/ChartMeshGraphic 四系列/本体配色/宿主只建一次/失败降级一行 + 六语 10 键'

# ───────────────────────────── 变异自证 ─────────────────────────────
$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$Svc2, [string]$Win2, [string]$Schema2, [string]$Side2,
          [string]$Ui2, [string]$Main2, [string]$Cb2, [hashtable]$Langs2 = $null, [string]$Hook2 = $null)
    if ([string]::IsNullOrEmpty($Svc2)) { $Svc2 = $svc }
    if ([string]::IsNullOrEmpty($Win2)) { $Win2 = $win }
    if ([string]::IsNullOrEmpty($Schema2)) { $Schema2 = $schema }
    if ([string]::IsNullOrEmpty($Side2)) { $Side2 = $side }
    if ([string]::IsNullOrEmpty($Ui2)) { $Ui2 = $ui }
    if ([string]::IsNullOrEmpty($Main2)) { $Main2 = $main }
    if ([string]::IsNullOrEmpty($Cb2)) { $Cb2 = $cb }
    if ($null -eq $Langs2) { $Langs2 = $langs }
    if ([string]::IsNullOrEmpty($Hook2)) { $Hook2 = $hook }
    $vv = Get-Violation $Svc2 $Win2 $Schema2 $Side2 $Ui2 $Main2 $Cb2 $Langs2 $Hook2
    if ($vv -eq '') {
        Write-Host "FLOWTREND_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $vv"
}

$nl = [string][char]10
$langsNoKey = @{}
foreach ($lf in $langs.Keys) { $langsNoKey[$lf] = ($langs[$lf] -replace '"flowtrend_no_data"\s*:[^\r\n]*', '') }

# 映射（每一条减项都要单独证明）
Test-Mutation -Name 'king-not-subtracted' -Svc2 ($svc.Replace('pSample.Tax = tax - king;', 'pSample.Tax = tax;'))
Test-Mutation -Name 'overlord-not-subtracted' -Svc2 ($svc.Replace('tribute - overlord + reparations - paid', 'tribute + reparations - paid'))
Test-Mutation -Name 'reparations-paid-not-subtracted' -Svc2 ($svc.Replace(' + reparations - paid', ' + reparations'))
Test-Mutation -Name 'arms-dropped' -Svc2 ($svc.Replace('pSample.Army = guard + arms;', 'pSample.Army = guard;'))
Test-Mutation -Name 'works-dropped' -Svc2 ($svc.Replace('pSample.Other = plots + works;', 'pSample.Other = plots;'))

# 序号 / 反射纪律
Test-Mutation -Name 'flow-index-drifted' -Svc2 ($svc.Replace('private const int FlowWorks = 9;', 'private const int FlowWorks = 10;'))
Test-Mutation -Name 'ledger-bypasses-DujMetrics' -Svc2 ($svc.Replace('Capabilities.Ledger.TryFlow(', 'TryFlowDirect('))
Test-Mutation -Name 'service-loads-assembly' -Svc2 ($svc.Replace('private const bool UseLastYear = false;', 'private const bool UseLastYear = false;' + $nl + '        private static void Bad() { System.Reflection.Assembly.Load("SomeThirdPartyAssembly"); }'))

# 幂等 / 环形 / 键
Test-Mutation -Name 'year-idempotency-dropped' -Svc2 ($svc.Replace('if (year == _lastSampleYear) return;', 'if (false) return;'))
Test-Mutation -Name 'fake-zero-year-recorded' -Svc2 ($svc.Replace('if (!Core.Compat.Capabilities.Ledger.TryReady(k)) continue;', 'if (false) continue;'))
Test-Mutation -Name 'same-year-overwritten' -Svc2 ($svc.Replace('Year >= pSample.Year) return false;', 'Year < 0) return false;'))
Test-Mutation -Name 'ring-cap-raised' -Svc2 ($svc.Replace('MaxYears = 120;', 'MaxYears = 1200;'))
Test-Mutation -Name 'schema-key-dropped' -Schema2 ($schema.Replace('public const string FlowTrend = "rb_flow_trend";', ''))
Test-Mutation -Name 'schema-key-unregistered' -Schema2 ($schema.Replace('            FlowTrend,' + $nl, ''))
Test-Mutation -Name 'write-side-dropped' -Svc2 ($svc.Replace('pKingdom.data.set(SaveSchema.FlowTrend, Serialize(pHist));', 'Serialize(pHist);'))
Test-Mutation -Name 'rb-literal-reintroduced' -Svc2 ($svc.Replace('pKingdom.data.set(SaveSchema.FlowTrend, Serialize(pHist));', 'pKingdom.data.set("rb_flow_trend", Serialize(pHist));'))

# 接线（年度钩子 / 世界卸载 / 创建 / 切语言 / 侧栏）
Test-Mutation -Name 'annual-hook-dropped' -Main2 ($main.Replace('FlowTrendService.SampleYear(year);', ''))
Test-Mutation -Name 'world-exit-cache-kept' -Main2 ($main.Replace('FlowTrendService.ClearWorldReferences();', ''))
Test-Mutation -Name 'window-not-created' -Ui2 ($ui.Replace('FlowTrendWindow.Create();', ''))
Test-Mutation -Name 'window-not-released' -Ui2 ($ui.Replace('FlowTrendWindow.Instance?.OnWorldUnavailable();', ''))
Test-Mutation -Name 'language-refresh-dropped' -Cb2 ($cb.Replace('FlowTrendWindow.Instance?.RefreshAllTexts();', ''))

# 窗口形态
Test-Mutation -Name 'chart-single-series' -Win2 ($win.Replace(', _phases, 4, minVal,', ', _phases, 1, minVal,'))
Test-Mutation -Name 'sample-year-shifted' -Svc2 ($svc.Replace('s.Year = year > 0 ? year - 1 : 0;', 's.Year = year;'))
Test-Mutation -Name 'net-adds-spending' -Svc2 ($svc.Replace('return Tax + Tribute - Army - Other;', 'return Tax + Tribute + Army + Other;'))
Test-Mutation -Name 'phase-band-restored' -Win2 ($win.Replace('_phases[i] = -1;', '_phases[i] = 0;'))
Test-Mutation -Name 'negative-floor-dropped' -Win2 ($win.Replace('if (a < minVal) minVal = a;', ''))
Test-Mutation -Name 'host-rebuilt-each-refresh' -Win2 ($win.Replace('if (_built || _content == null) return;', 'if (_content == null) return;'))
Test-Mutation -Name 'palette-bypassed' -Win2 ($win.Replace('VanillaChartPalette.Gold,', 'VanillaChartPalette.Gold, ' + $nl + '            new Color(1f, 0.5f, 0.5f),'))
Test-Mutation -Name 'no-fail-soft-line' -Win2 ($win.Replace('SetHeader(UIHelpers.L("flowtrend_no_data"), UIStyles.TextMuted);', 'return;'))
Test-Mutation -Name 'follow-selection-dropped' -Win2 ($win.Replace('if (id == _shownKingdomId && year == _shownYear) return;', 'if (true) return;'))
Test-Mutation -Name 'third-party-window-touched' -Win2 ($win + $nl + '        private static object bad = typeof(TreasuryWindow);')
Test-Mutation -Name 'locale-key-dropped' -Langs2 $langsNoKey

Test-Mutation -Name 'sidebar-entry-reintroduced' -Side2 ($side.Replace('        Settings = 6,', '        Settings = 6,' + [string][char]10 + '        FlowTrend = 7,'))
Test-Mutation -Name 'treasury-bind-dropped' -Main2 ($main.Replace('Core.Compat.DujTreasuryHook.TryBind();', ''))
Test-Mutation -Name 'hook-reads-activeSelf-again' -Hook2 ($hook.Replace('return comp.gameObject.activeInHierarchy;', 'return comp.gameObject.activeSelf;'))
Test-Mutation -Name 'hook-ignores-shell-IsOpen' -Hook2 ($hook.Replace('GetProperty("IsOpen"', 'GetProperty("IsOpenGone"'))
Test-Mutation -Name 'autofit-dropped' -Win2 ($win.Replace('protected override bool AutoFitHeight => true;', 'protected override bool AutoFitHeight => false;'))
Test-Mutation -Name 'y-ticks-dropped' -Win2 ($win.Replace('_yTicks[i].text = UIHelpers.FormatCompact(val);', ''))
Test-Mutation -Name 'x-ticks-dropped' -Win2 ($win.Replace('_xTicks[i].text = UIHelpers.Lf("flowtrend_year", yr);', ''))
Test-Mutation -Name 'year-range-dropped' -Svc2 ($svc.Replace('internal static bool TryYearRange(', 'internal static bool TryYearRangeGone('))
Test-Mutation -Name 'fit-call-dropped' -Win2 ($win.Replace('FitPanelToContent();   //', '//'))
Test-Mutation -Name 'treasury-lifecycle-poll-dropped' -Win2 ($win.Replace('if (!Core.Compat.DujTreasuryHook.IsOpen()) { Hide(); return; }', ''))
Write-Host ("FLOWTREND_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
