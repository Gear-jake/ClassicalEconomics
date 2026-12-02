param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 门禁：兼容模式（帝盒 / 外交大修 / 近代战争）—— P0 模式位 + P1-a 让位
#
# 用户口径（2026-10-22）：「他们干涉了我们相似的部分则禁用，没有则由我们替代」+
# 「只保留显示层和事件层」+「扮演能力保留」+「信贷不做」+「帝盒自己有控制力，我们只显示颜色」
# +「不要因为兼容把我们本来的功能弄坏」。
#
# 本门禁锁四件事：
#   1. 模式位默认「自动」（0；老 ui_prefs.json 缺键也是自动），读写成对，落盘；
#   2. 检测判据**只有** `mod.json`（NML 启用约定），扫 `<game>\Mods` 与 `StreamingAssets\mods` 两根，
#      不许拿 `xxx.dll` 当启用判据（Frontiers 那次栽在"装了但禁用却判成启用"），会话缓存 + 可重探 + 绝不抛；
#   3. **P1-a 让位清单**：年度阶段只许跳过"纯写钱/纯造钱"的 6 个
#      （WealthTax / Spending / Disaster / Banking / Bank / EconRework），
#      事件层与扮演层阶段（Events / Nation / Unrest / Policy / SocialCrisis / KingdomMonitor /
#      EraEvaluate / EraTick / Snapshot / Population / CycleModulator）**一个都不许出现在跳过清单里**；
#      三个钱流补丁（PatchTaxFlow / PatchFoodPayment / PatchInheritance）必须在 TryInstall 里让位；
#   4. **零越界**：`CompatMode.Active` 只允许在白名单 7 个文件里被读，其它任何 .cs 读它就红 ——
#      这条保证"兼容"没偷偷改到别处，也是"不弄坏原有功能"的机器证明。
#
# 教训：用编辑工具改过 .ps1 后**必须**跑 tools\Fix-Ps1Bom.ps1，否则 BOM 丢失 ⇒
# PowerShell 5.1 按 ANSI 读中文注释 ⇒ 紧跟其后的断言被吞进注释，变异静默 no-op。
# ─────────────────────────────────────────────────────────────────────────────

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false, $true)

function Read-T([string]$rel) {
    $p = Join-Path $Root $rel
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { return $null }
    return [System.IO.File]::ReadAllText($p, $utf8)
}

$prefs = Read-T 'Services\UiPrefs.cs'
$compat = Read-T 'Core\Compat\CompatMode.cs'
$main = Read-T 'EconomyModMain.cs'
$set = Read-T 'UI\SettingsWindow.cs'
$pipe = Read-T 'Core\AnnualPipeline.cs'
$patchTax = Read-T 'Core\Patches\PatchTaxFlow.cs'
$patchFood = Read-T 'Core\Patches\PatchFoodPayment.cs'
$patchInh = Read-T 'Core\Patches\PatchInheritance.cs'
$ctl = Read-T 'Core\Control\ControlEngine.cs'
$nd = Read-T 'Core\NationDiplomacy.cs'
$met = Read-T 'Core\Compat\CompatMetrics.cs'
$col = Read-T 'Core\DataCollector.cs'
$eng = Read-T 'Core\EconomyEngine.cs'
$cab = Read-T 'Core\Cabinet\CabinetEconomy.cs'
$hud = Read-T 'UI\EconomyHUD.Overview.cs'
$pg = Read-T 'UI\CabinetWindow.Pages.cs'
$ne = Read-T 'Core\NationEngine.cs'
$inh = Read-T 'Core\InheritanceEngine.cs'
$lab = Read-T 'Core\LaborEngine.cs'
$np = Read-T 'Core\NameplateGdp.cs'
$era = Read-T 'Core\EraEngine.cs'
$kpk = Read-T 'UI\CityPanelKit.cs'
$csp = Read-T 'UI\CitySidePanel.cs'      # 城市侧面板（市场段整块隐藏的所在地）
$ksp = Read-T 'UI\KingdomSidePanel.cs'   # 王国侧面板（12 行特产表同源，同样整块隐藏）
$uic = Read-T 'UI\UIComponents.cs'       # 帝国榜列头（A1：按入参切标签，自己不读 Active）
$cht = Read-T 'UI\EconomyHUD.Charts.cs'  # 趋势图口径标注（A4）

foreach ($pair in @(@('Services\UiPrefs.cs', $prefs), @('Core\Compat\CompatMode.cs', $compat),
                    @('EconomyModMain.cs', $main), @('UI\SettingsWindow.cs', $set),
                    @('Core\AnnualPipeline.cs', $pipe),
                    @('Core\Patches\PatchTaxFlow.cs', $patchTax),
                    @('Core\Patches\PatchFoodPayment.cs', $patchFood),
                    @('Core\Patches\PatchInheritance.cs', $patchInh))) {
    if ([string]::IsNullOrWhiteSpace($pair[1])) { Write-Host "COMPAT_RED: missing $($pair[0])"; exit 1 }
}

$LangFiles = @('ch.json', 'zh_tw.json', 'en.json', 'ja.json', 'ru.json', 'de.json')
$langs = @{}
foreach ($lf in $LangFiles) { $langs[$lf] = Read-T ('Locales\' + $lf) }

# 允许读取 CompatMode.Active 的文件（相对路径）。增删必须成对改本表 + 对应断言，否则等于开后门。
$AllowedActiveReaders = @(
    'Core\Compat\CompatMode.cs',
    'EconomyModMain.cs',
    'UI\SettingsWindow.cs',
    'Core\AnnualPipeline.cs',
    'Core\Patches\PatchTaxFlow.cs',
    'Core\Patches\PatchFoodPayment.cs',
    'Core\Patches\PatchInheritance.cs',
    'Core\Control\ControlEngine.cs',
    'Core\NationDiplomacy.cs',
    'Core\Compat\CompatMetrics.cs',
    'Core\DataCollector.cs',
    'Core\EconomyEngine.cs',
    'Core\Cabinet\CabinetEconomy.cs',
    'UI\EconomyHUD.Overview.cs',
    'UI\CabinetWindow.Pages.cs',
    'Core\NationEngine.cs',
    'Core\InheritanceEngine.cs',
    'Core\LaborEngine.cs',
    'Core\NameplateGdp.cs',
    'Core\EraEngine.cs',
    'UI\CityPanelKit.cs',
    # 【P7·2026-12-02】EconomyUI.ContentVersion 把兼容开关折进 HUD 内容指纹（只用于判脏，不做任何分支）；
    # 与上面 EconomyHUD.Overview / CityPanelKit 同类：读是为了显示，不是为了改变玩法。
    'UI\EconomyUI.cs',
    'Core\Patches\PatchAnnualEconomy.cs',
    'Core\LawAi.cs',
    'Core\Control\RoadBuilder.cs',
    'Core\EconomyCycleModulator.cs',
    'Core\GameHelpers.cs',
    'Core\SocialCrisisEngine.cs',
    # 【2026-10-23 用户「兼容模式无市场」】两块侧面板各自在**市场段**加一处闸（我们那张 24 行表
    # 在兼容模式下是引擎禁用后的死数据，整块不画）。成对登记，配 6f 断言 + 两个变异。
    'UI\CitySidePanel.cs',
    'UI\KingdomSidePanel.cs',
    'Core\Patches\PatchControlMapMode.cs',
    'Core\DecisionEvents.Effects.cs',
    'Core\Estates\EstateClassifier.cs',
    'Core\LawEngine.cs',
    'Core\PolicyEngine.cs',
    # 【2026-10-23 A4】趋势图标题下的口径标注要读 Active（只加一行文案，不动曲线/历史存储）。
    'UI\EconomyHUD.Charts.cs',
    # 【Wave1 · 0-E】统一命令门的让位/reasonKey 装配需要读 Active（纯否决与文案，不动钱）。
    'Core\Nation\NationCommand.cs',
    # 【兼容架构 · 2026-11-15】端口适配层：按"谁在场"选端口，是唯一允许读 Active 的兼容装配点。
    'Core\Integration\IntegrationRegistry.cs',
    # 【2026-12-01】外部模组 adapter 层（IExternalMod 的 Present 探测，见 Core\Compat\Adapters.cs）：
    # 与 IntegrationRegistry 同类，是"谁在场"的唯一装配点、不承载业务规则 ⇒ 按文件名登记。
    'Core\Compat\Adapters.cs',
    'Core\Integration\ITreasuryPort.cs',
    # 【2026-11-16】两个自建面板要在「经济」页标注税链归属（外部接管 / 本模组），只读一行文案。
    'UI\KingdomPanelWindow.cs',
    'UI\CityPanelWindow.cs'
)

# P1-a 允许跳过的阶段 / 必须**不**跳过的阶段（后半段是事件层与扮演层，动了就是违背用户口径）
$SkipAllowed = @('WealthTax', 'Spending', 'Disaster', 'Banking', 'Bank', 'CycleModulator', 'Population', 'EconRework')
$SkipForbidden = @('Events', 'Nation', 'Unrest', 'Policy', 'SocialCrisis', 'KingdomMonitor',
                   'EraEvaluate', 'EraTick', 'Snapshot')

function Strip-Comments([string]$s) {
    if ([string]::IsNullOrEmpty($s)) { return '' }
    $t = [regex]::Replace($s, '(?s)/\*.*?\*/', '')
    $t = [regex]::Replace($t, '(?m)//.*$', '')
    return $t
}

function Find-IllegalActiveReaders([string]$SrcRoot) {
    $bad = @()
    $files = Get-ChildItem -LiteralPath $SrcRoot -Recurse -Filter *.cs -File -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -notmatch '\\(evidence|bin|obj)\\' }
    foreach ($f in $files) {
        $rel = $f.FullName.Substring($SrcRoot.Length).TrimStart('\')
        if ($AllowedActiveReaders -contains $rel) { continue }
        $txt = Strip-Comments ([System.IO.File]::ReadAllText($f.FullName, $utf8))
        if ($txt -match 'CompatMode\s*\.\s*Active') { $bad += $rel }
    }
    return $bad
}

function Get-Violation {
    param([string]$Prefs, [string]$Compat, [string]$Main, [string]$Set, [string]$Pipe,
          [string]$PTax, [string]$PFood, [string]$PInh, [string]$Ctl, [string]$Nd, [string]$Met, [string]$Col, [string]$Eng, [string]$Hud, [string]$Pg, [string]$Ne, [string]$Inh, [string]$Lab, [string]$Np, [string]$Era, [string]$Kp, [hashtable]$Langs, [string[]]$Illegal,
          [string]$Csp = $null, [string]$Ksp = $null, [string]$Uic = $null, [string]$Cht = $null)

    # ── 1) 默认自动 ──
    if ($Prefs -notmatch 'internal static int CompatMode\s*;') { return 'pref-default-must-be-zero-init' }
    if ($Prefs -match 'internal static int CompatMode\s*=\s*[1-9]') { return 'pref-default-must-be-zero-init' }
    if ($Prefs -match 'public int CompatMode \{ get; set; \}\s*=\s*[1-9]') { return 'dto-default-must-be-zero-init' }
    if ($Compat -notmatch '(?s)enum State\s*\{[^}]*Auto\s*=\s*0') { return 'state-auto-must-be-0' }

    # ── 2) 读写成对 + 落盘 ──
    if ($Prefs -notmatch 'CompatMode = dto\.CompatMode;') { return 'load-must-read-the-key' }
    if ($Prefs -notmatch 'CompatMode = CompatMode,') { return 'save-must-write-the-key' }
    if ($Compat -notmatch 'UiPrefs\.Save\(\)') { return 'set-state-must-persist' }

    # ── 3) 判据只有 mod.json，扫两个根，缓存可重探，失败静默，不碰第三方程序集 ──
    if ($Compat -notmatch 'Path\.Combine\(dir, "mod\.json"\)') { return 'probe-must-use-mod-json' }
    if ($Compat -match 'File\.Exists\([^)]*\.dll') { return 'probe-must-not-use-dll' }
    if ($Compat -match 'File\.Exists\([^)]*\.close') { return 'probe-must-not-check-close-marker' }
    if ($Compat -notmatch 'Path\.Combine\(game, "Mods"\)') { return 'probe-must-scan-game-mods-root' }
    if ($Compat -notmatch '"StreamingAssets"') { return 'probe-must-scan-streamingassets-root' }
    if ($Compat -notmatch 'Path\.Combine\([^)]*"mods"\)') { return 'probe-must-combine-mods-subdir' }
    if ($Compat -notmatch 'if \(_probed && !pForce\) return;') { return 'probe-must-cache-per-session' }
    if ($Compat -match 'Assembly\.Load|Type\.GetType') { return 'must-not-touch-third-party-assemblies' }
    if ($Compat -notmatch '(?s)catch \(Exception e\)\s*\{[^}]*_detected = false') { return 'probe-must-fail-soft' }

    # ── 4) 启动日志 + 设置窗口 + 六语 ──
    if ($Main -notmatch 'CompatMode\.LogOnce\(\)') { return 'startup-must-log-compat-state' }
    if ($Compat -notmatch '兼容模式：') { return 'log-must-state-mode-and-evidence' }
    if ($Set -notmatch '"settings_compat"') { return 'settings-window-must-expose-compat' }
    if ($Set -notmatch 'CompatMode\.Cycle\(\)') { return 'settings-window-must-cycle-the-mode' }
    foreach ($lf in @('ch.json', 'zh_tw.json', 'en.json', 'ja.json', 'ru.json', 'de.json')) {
        $body = $Langs[$lf]
        if ([string]::IsNullOrWhiteSpace($body)) { return ('locale-missing:' + $lf) }
        if ($body -notmatch '"settings_compat"\s*:\s*"[^"]*\{0\}') { return ('locale-settings-compat-bad:' + $lf) }
        if ($body -notmatch '"compat_state_auto"\s*:\s*"[^"]+"') { return ('locale-state-auto-missing:' + $lf) }
    }

    # ── 5) P1-a：年度阶段让位清单（只许 6 个，且不许含事件/扮演阶段）──
    if ($Pipe -notmatch '(?s)if \(CompatMode\.Active && SkipInCompat\(stage\)\)') { return 'pipeline-must-skip-in-compat' }
    if ($Pipe -notmatch '(?s)private static bool SkipInCompat\(AnnualStage stage\)') { return 'pipeline-must-have-skip-list' }
    $skipBody = ''
    $m = [regex]::Match($Pipe, '(?s)private static bool SkipInCompat\(AnnualStage stage\)\s*\{(.*?)\n        \}')
    if ($m.Success) { $skipBody = $m.Groups[1].Value }
    if ($skipBody -eq '') { return 'pipeline-skip-list-unreadable' }
    foreach ($st in $SkipAllowed) {
        if ($skipBody -notmatch ('case AnnualStage\.' + $st + '\s*:')) { return ('compat-skip-missing:' + $st) }
    }
    foreach ($st in $SkipForbidden) {
        if ($skipBody -match ('case AnnualStage\.' + $st + '\s*:')) { return ('compat-skip-forbidden:' + $st) }
    }

    # ── 6) P1-a：三个钱流补丁必须让位（且必须真的 return，不只是打日志）──
    foreach ($pair in @(@('PatchTaxFlow', $PTax), @('PatchFoodPayment', $PFood), @('PatchInheritance', $PInh))) {
        $name = $pair[0]; $text = $pair[1]
        if ($text -notmatch '(?s)if \(Compat\.CompatMode\.Active\)\s*\{[^}]*return;') { return ('patch-must-yield-in-compat:' + $name) }
        if ($text -notmatch '兼容模式：跳过补丁') { return ('patch-yield-must-log:' + $name) }
    }

    # ── 6b) P1-c：控制力模型让位 + 外交让位 ──
    if ($Ctl -notmatch 'if \(CompatMode\.Active\) return false;') { return 'control-must-yield-in-compat' }
    if (([regex]::Matches($Nd, 'Compat\.CompatMode\.Active')).Count -lt 5) { return ('diplomacy-must-yield-in-compat:' + ([regex]::Matches($Nd, 'Compat\.CompatMode\.Active')).Count) }

    # ── 6c) P2：读它们的数（反射适配 + 只覆盖人口，拿不到保持原值）──
    if ($Met -match 'Assembly\.Load|Type\.GetType\(') { return 'metrics-must-not-load-assemblies' }
    if ($Met -notmatch 'AppDomain\.CurrentDomain\.GetAssemblies\(\)') { return 'metrics-must-scan-loaded-assemblies' }
    if (([regex]::Matches($Met, 'catch \(Exception\) \{ return false; \}')).Count -lt 3) { return 'metrics-must-fail-soft-per-item' }
    if ($Met -notmatch 'CityPopulationSystem') { return 'metrics-must-read-ec-population-api' }
    if ($Col -notmatch 'if \(CompatMode\.Active\)') { return 'collector-must-gate-on-compat' }
    if ($Col -notmatch 'CompatMetrics\.TryKingdomPopulation') { return 'collector-must-read-ec-population' }
    if ($Col -notmatch 'ecPop > 0f\) pop = \(int\)ecPop') { return 'population-override-must-keep-original-on-miss' }
    if ($Met -notmatch 'if \(now < _nextRetryAt\) return;') { return 'metrics-must-retry-when-not-found' }
    if ($Met -notmatch 'FindTypeBySimpleName') { return 'metrics-must-fallback-to-simple-name' }
    if ($Compat -notmatch 'internal static void WriteProbe\(\)') { return 'probe-file-writer-missing' }
    if ($Set -notmatch 'CompatMode\.WriteProbe\(\)') { return 'settings-must-refresh-probe' }
    if ($Eng -notmatch 'if \(Core\.Compat\.CompatMode\.Active\)') { return 'engine-must-gate-on-compat' }
    if ($Eng -notmatch 'Core\.Compat\.CompatMetrics\.OverrideKingdoms\(KingdomStats\)') { return 'engine-must-override-kingdom-stats' }
    if ($Eng -notmatch 'GlobalGDP = gGdp;') { return 'globals-must-follow-overridden-stats' }
    if ($Cab -notmatch 'Compat\.CompatMetrics\.TryKingdomTreasury\(k, out ecTreasury\)') { return 'kingdom-panel-must-read-ec-treasury' }
    if ($Cab -notmatch 'if \(Compat\.CompatMode\.Active\)') { return 'kingdom-panel-override-must-be-gated' }
    if ($Met -notmatch 'OverrideKingdoms') { return 'metrics-must-provide-override' }
    if ($Met -notmatch 'TreasurySystem') { return 'metrics-must-read-ec-treasury' }
    if ($Met -notmatch 'income / pop') { return 'percapita-must-be-ec-income-over-ec-pop' }
    if ($Met -notmatch 'hasTreasury && treasury > 0\) income = treasury;') { return 'metrics-must-fall-back-to-ec-treasury-balance' }
    if ($Hud -notmatch 'hud_label_fiscal') { return 'hud-label-must-switch-to-fiscal-in-compat' }
    if ($Hud -notmatch 'CompatMode\.Active \?') { return 'hud-label-switch-must-be-gated' }
    foreach ($lf3 in @('ch.json', 'zh_tw.json', 'en.json', 'ja.json', 'ru.json', 'de.json')) { if ($Langs[$lf3] -notmatch '"hud_label_fiscal"\s*:\s*"[^"]+') { return ('locale-hud-label-missing:' + $lf3) } }
    # 【2026-12-01 换锚点】兼容取数统一走能力门面 Capabilities.Treasury（它内部调 CompatMetrics.TryKingdomTreasury）；
    # 契约不变：兼容模式下内阁必须读帝盒国库，不许显示我们自己的账。
    if ($Pg -notmatch 'Core\.Compat\.Capabilities\.Treasury\.TryKingdom') { return 'cabinet-panel-must-read-ec-treasury' }
    if ($Pg -notmatch 'if \(Core\.Compat\.CompatMode\.Active\)') { return 'cabinet-panel-override-must-be-gated' }
    # 【兼容架构 · 2026-11-15】国库直连上移到端口适配层：NationEngine 只许通过 Integration.Treasury 路由，
    #   真正的帝盒桥接搬进 Core\Integration\ 的适配器（由 Test-IntegrationPorts 守）。
    if ($Ne -notmatch 'Integration\.Treasury') { return 'nation-treasury-must-use-port' }
    if (([regex]::Matches($Ne, 'if \(!Compat\.CompatMode\.Active\) cities\[')).Count -lt 3) { return 'nation-direct-gold-writes-must-be-gated' }
    if ($Met -notmatch 'CurrentMoney') { return 'empire-ranking-must-read-ec-currentmoney' }
    if ($Met -notmatch 'TryKingdomEmpire') { return 'empire-reader-missing' }
    if ($Met -notmatch '_mGetEmpire = ') { return 'empire-method-must-be-resolved' }
    if ($Prefs -notmatch 'internal static int RankMode;') { return 'pref-rankmode-missing' }
    if ($Prefs -notmatch 'RankMode = dto\.RankMode;') { return 'load-must-read-rankmode' }
    if ($Prefs -notmatch 'RankMode = RankMode,') { return 'save-must-write-rankmode' }
    # 【2026-12-01 换锚点】帝国榜读数上移到能力门面 Capabilities.Empire（内部仍调 CompatMetrics.TryKingdomEmpire）；契约不变：兼容模式读帝盒 Empire。
    if ($Hud -notmatch 'Capabilities\.Empire\.TryKingdom') { return 'hud-empire-ranking-must-read-ec' }
    if ($Hud -notmatch 'overview_empires') { return 'hud-must-switch-empire-header' }
    if ($Set -notmatch 'settings_rankmode') { return 'settings-must-expose-rankmode' }
    if ($Set -notmatch 'UiPrefs\.RankMode') { return 'settings-rankmode-must-be-wired' }
    foreach ($lf4 in @('ch.json', 'zh_tw.json', 'en.json', 'ja.json', 'ru.json', 'de.json')) { if ($Langs[$lf4] -notmatch '"settings_rankmode"\s*:') { return ('locale-rankmode-missing:' + $lf4) } if ($Langs[$lf4] -notmatch '"overview_empires"\s*:') { return ('locale-empires-missing:' + $lf4) } }
    if ($PInh -notmatch 'if \(Compat\.CompatMode\.Active \|\| __instance == null \|\| pDestroy\) return;' -or
        $PInh -notmatch 'if \(!__state\.Active \|\| Compat\.CompatMode\.Active\) return;' -or
        $PInh -notmatch 'if \(Compat\.CompatMode\.Active \|\| !__instance\.isAlive\(\) \|\| pDeadUnit == null\) return;' -or
        $PInh -notmatch 'if \(__state\.Estate <= 0L \|\| Compat\.CompatMode\.Active\) return;') { return 'inheritance-must-yield-in-compat' }
    if ($Lab -notmatch 'if \(Core\.Compat\.CompatMode\.Active\) return;') { return 'labor-must-yield-in-compat' }
    if ($Met -notmatch 'TryCityIncome') { return 'city-income-reader-missing' }
    if ($Met -notmatch 'GetOrCreate') { return 'city-income-must-use-ec-getorcreate' }
    if ($Met -notmatch 'TryMarketSlot') { return 'market-reader-missing' }
    if ($Met -notmatch 'MarketSystem') { return 'market-reader-must-use-ec-marketsystem' }
    if ($Np -notmatch 'CompatMetrics\.TryCityIncome') { return 'city-gdp-must-read-ec-income' }
    if ($Era -notmatch 'CompatMode\.Active\) \{ try \{ city\.addResourcesToRandomStockpile') { return 'era-gold-payout-must-be-gated' }
    # ── 6d) 城市面板市场区换源：兼容模式下读**帝盒四商品**（TryMarketSlot），且必须被 Active 闸住 ──
    # 口径来源：帝盒 `MarketSystem.Goods = {Food, Wood, Stone, Metal}`（已核实其源码），
    # 我们那 24 种商品它没有 ⇒ 两块分开画，我们的表保留但标注「本模组口径，帝盒无对应」。
    if ($Kp -notmatch 'Capabilities\.Market\.TrySlot\(city, i') { return 'city-panel-must-read-ec-market-slot' }
    if ($Kp -notmatch 'MarketGoodCount') { return 'city-panel-ec-market-must-read-good-count' }
    if ($Kp -notmatch 'if \(!any\) return;') { return 'city-panel-ec-market-must-hide-when-unavailable' }
    if ($Kp -notmatch '(?s)if \(Core\.Compat\.CompatMode\.Active\)\s*BuildEcMarket\(city, into\);') { return 'city-panel-ec-market-block-must-be-gated' }
    foreach ($lf5 in @('ch.json', 'zh_tw.json', 'en.json', 'ja.json', 'ru.json', 'de.json')) {
        if ($Langs[$lf5] -notmatch '"market_ours_note"\s*:\s*"[^"]+') { return ('locale-market-ours-note-missing:' + $lf5) }
        if ($Langs[$lf5] -notmatch '"market_ec_head"\s*:\s*"[^"]+') { return ('locale-market-ec-head-missing:' + $lf5) }
    }
    # ── 6e) 城市面板「数值换源」：控制力 / 税基 / 财富 / 阶层改读**帝盒自带的数** ──
    # 用户口径（2026-10-23）：「这些数值换成帝盒自带的」。映射（口径均出自
    # docs/分析-帝盒EmpireCraft经济系统.md §4，已核对其源码）：
    #   控制力 ← AdministrativeControlSystem.Get(city)          （0~1）
    #   税基   ← CityPopulationData.last_income                  （它的城市年化收入）
    #   财富   ← CityExtension.GetTreasuryBalance(city)          （它的城市金库，不是原版 gold）
    #   合计   ← CityPopulationSystem.GetTotal(city)             （含虚拟人口）
    #   四行   ← CityExtraData.population.groups 的 12 阶层并桶
    #            Noble+Landlord+SlaveOwner / Army+Officer / Merchant+Citizen /
    #            Labour+Peasant+Guoren+Yeren+Slave
    # 闸门必须写成**短路** `ec && Try…(…)`：CompatMode.Active 为假时一次反射都不发起
    #   ⇒ 未开兼容的输出与改动前逐字相同（这条是可被变异打红的机器证明）。
    if ($Kp -notmatch 'bool ec = Core\.Compat\.CompatMode\.Active && city != null;') { return 'city-panel-ec-gate-must-be-CompatMode.Active' }
    if ($Kp -notmatch 'bool hasEcControl = ec && Core\.Compat\.Capabilities\.Control\.TryCity\(city, out ecControl\);') { return 'city-panel-ec-control-read-must-be-gated' }
    if ($Kp -notmatch 'bool hasEcIncome = ec && Core\.Compat\.Capabilities\.Income\.TryCity\(city, out ecIncome\);') { return 'city-panel-ec-taxbase-read-must-be-gated' }
    if ($Kp -notmatch 'bool hasEcTreasury = ec && Core\.Compat\.Capabilities\.Treasury\.TryCity\(city, out ecTreasury\);') { return 'city-panel-ec-wealth-read-must-be-gated' }
    if ($Kp -notmatch 'bool hasEcBuckets = ec && Core\.Compat\.Capabilities\.Classes\.TryBuckets\(city, out ecNoble') { return 'city-panel-ec-estates-read-must-be-gated' }
    if ($Kp -notmatch 'bool hasEcPop = ec && Core\.Compat\.Capabilities\.Population\.TryCity\(city, out ecPop\);') { return 'city-panel-ec-estates-total-read-must-be-gated' }
    if ($Kp -notmatch 'if \(hasEcControl\)') { return 'city-panel-ec-control-must-drop-the-row-when-missing' }
    if ($Kp -notmatch 'UIHelpers\.L\("compat_value_na"\)') { return 'city-panel-missing-value-must-render-the-dash' }
    if ($Kp -notmatch 'if \(hasEcBuckets\)') { return 'city-panel-ec-estates-must-fall-back-when-groups-missing' }
    if ($Met -notmatch 'internal static bool TryCityClassBuckets') { return 'metrics-city-class-buckets-reader-missing' }
    if ($Met -notmatch 'ReadObj\(pop, "groups"\)') { return 'class-buckets-must-read-ec-pop-groups' }
    if ($Met -notmatch 'ReadObj\(g, "social_class"\)') { return 'class-buckets-must-read-ec-social-class' }
    if ($Met -notmatch 'ReadObj\(g, "size"\)') { return 'class-buckets-must-read-ec-pop-group-size' }
    if ($Met -notmatch 'case "Noble": case "Landlord": case "SlaveOwner": return 0;') { return 'class-buckets-noble-must-be-noble-landlord-slaveowner' }
    if ($Met -notmatch 'case "Army": case "Officer": return 1;') { return 'class-buckets-soldier-must-be-army-officer' }
    if ($Met -notmatch 'case "Merchant": case "Citizen": return 2;') { return 'class-buckets-citizen-must-be-merchant-citizen' }
    if ($Met -notmatch 'case "Labour": case "Peasant": case "Guoren": case "Yeren": case "Slave": return 3;') { return 'class-buckets-commoner-must-be-labour-peasant-guoren-yeren-slave' }
    foreach ($lf6 in @('ch.json', 'zh_tw.json', 'en.json', 'ja.json', 'ru.json', 'de.json')) {
        if ($Langs[$lf6] -notmatch '"cabinet_city_tax_wealth_ec"\s*:\s*"[^"]*\{0\}[^"]*\{1\}') { return ('locale-city-tax-wealth-ec-missing:' + $lf6) }
        if ($Langs[$lf6] -notmatch '"compat_value_na"\s*:\s*"[^"]+') { return ('locale-compat-value-na-missing:' + $lf6) }
    }
    # ── 6f) 「兼容模式无市场」：我们那张 24 行表**整块隐藏**，兼容模式只留帝盒四商品／一行说明 ──
    # 用户原话（2026-10-23，附截图）：「兼容模式无市场」——截图里那张表（麦酒/毛皮/药材…需求 1、供给 0、
    # 满足 0%）是**我们市场引擎被让位后的死数据**，用户不要。口径：
    #   · 兼容模式：本地行情 + 「市场」标题 + 表头 + 24 行表 + 那句口径说明**一行都不出现**；
    #     只留帝盒四商品块（城级），拿不到（MarketGoodCount==0 或四行全 false）⇒ 只留**一行** muted
    #     `market_ec_unavailable`，**绝不回退**画我们那张表；
    #   · 王国侧面板拿不到城级上下文 ⇒ 不硬造帝盒数据，兼容模式只留那一行说明；
    #   · 未开兼容：与改动前逐字相同。
    # 注：「整块隐藏」在两块侧面板里各是一处 `if (!Core.Compat.CompatMode.Active) { … }`（不是 `return`，
    #     因为市场段后面还有控制力/阶层/驻军段），所以这里用**字符串位置**证明"闸门在块内所有行之前"。
    if ($Kp -match 'market_ours_note') { return 'city-panel-must-not-render-our-market-note-in-compat' }
    if ($Kp -notmatch 'UIHelpers\.L\("market_ec_unavailable"\)') { return 'city-panel-ec-market-must-fall-back-to-one-unavailable-line' }
    if ($Kp -notmatch 'if \(into\.Count == ecBefore\)') { return 'city-panel-ec-market-unavailable-row-must-be-the-only-fallback' }
    if ($Kp -notmatch '(?s)if \(Core\.Compat\.CompatMode\.Active\)\s*\{[^}]*market_ec_unavailable[^}]*return;') { return 'city-panel-our-quote-and-specialty-must-be-hidden-in-compat' }
    if ($Kp -notmatch 'if \(Core\.Compat\.CompatMode\.Active\) \{ into\.Clear\(\); return 0; \}') { return 'market-rows-must-yield-in-compat' }
    foreach ($pair2 in @(@('城市侧面板', $Csp, 'cabinet_market_note', 'city-side-panel'),
                         @('王国侧面板', $Ksp, 'cabinet_kingdom_note', 'kingdom-side-panel'))) {
        $who2 = $pair2[0]; $src2 = $pair2[1]; $noteKey = $pair2[2]; $slug = $pair2[3]
        if ([string]::IsNullOrWhiteSpace($src2)) { return ($slug + '-source-missing') }
        $iGate = $src2.IndexOf('if (!Core.Compat.CompatMode.Active)')
        $iNote = $src2.IndexOf(('"' + $noteKey + '"'))
        if ($iGate -lt 0) { return ($slug + '-market-section-must-be-gated') }
        if ($iNote -lt 0 -or $iNote -lt $iGate) { return ($slug + '-market-block-must-be-hidden-in-compat') }
        # 闸门必须在**整个市场段**之前：表格创建（TableKit.Create + MarketColumnsCache）也得在块内
        $iTable = $src2.IndexOf('CityPanelKit.MarketColumnsCache')
        if ($iTable -lt 0 -or $iTable -lt $iGate) { return ($slug + '-market-table-must-be-hidden-in-compat') }
    }
    if ($Ksp -notmatch 'UIHelpers\.L\("market_ec_unavailable"\)') { return 'kingdom-side-panel-needs-the-unavailable-line' }
    if ($Ksp -notmatch '(?s)else\s*\{\s*(?://[^\n]*\n\s*)*AddLine\(UIHelpers\.L\("market_ec_unavailable"\)') { return 'kingdom-side-panel-unavailable-line-must-be-the-other-branch' }
    if ($Met -notmatch 'if \(now < _marketRetryAt\) return;') { return 'market-resolve-must-retry-with-throttle' }
    if ($Met -notmatch '" 市场="') { return 'metrics-describe-must-report-market-state' }
    if ($Met -notmatch 'GetElementType\(\)') { return 'market-good-type-must-come-from-goods-element-type' }
    foreach ($lf7 in @('ch.json', 'zh_tw.json', 'en.json', 'ja.json', 'ru.json', 'de.json')) {
        if ($Langs[$lf7] -notmatch '"market_ec_unavailable"\s*:\s*"[^"]+') { return ('locale-market-ec-unavailable-missing:' + $lf7) }
    }
    # ── 6g) 收尾三件：帝国榜列头换标签 / 历史曲线口径标注 / 特产死值说明 ──
    # A1：帝国榜的「GDP」列装的是帝盒 Empire.CurrentMoney（财政），人均=金库÷人口，基尼在帝国层无意义
    #     ⇒ 列头必须是「帝国 / 财政 / 人均 / —」。**闸在调用点**（Overview 的 empireMode），
    #     `CreateKingdomHeader` 只按入参切标签、自己不读 CompatMode（这样默认路径逐字节不变）。
    if ($Uic -notmatch 'bool pEmpireMode = false') { return 'empire-header-must-default-to-kingdom-labels' }
    if ($Uic -notmatch 'pEmpireMode \? "col_empire" : "col_kingdom"') { return 'empire-header-name-column-must-switch' }
    if ($Uic -notmatch 'pEmpireMode \? "hud_label_fiscal" : "col_gdp"') { return 'empire-header-gdp-column-must-become-fiscal' }
    if ($Uic -notmatch 'pEmpireMode \? "compat_value_na" : "col_gini"') { return 'empire-header-gini-column-must-become-dash' }
    if ($Uic -match 'CompatMode\s*\.\s*Active') { return 'empire-header-must-not-read-compatmode-directly' }
    if ($Hud -notmatch 'CreateKingdomHeader\(_content\.transform, _gameFont, contentW, Fs\(1f\), empireMode\)') { return 'empire-header-call-site-must-pass-empire-mode' }
    # A4：兼容模式下趋势图标题下加一行 muted 口径标注。**只加文案**：
    #     不清历史（HistoryService）、不动曲线数据 —— 下面两条把它钉住。
    if ($Cht -notmatch '(?s)if \(Core\.Compat\.CompatMode\.Active\)\s*\{\s*AddLine\(UIHelpers\.L\("history_compat_note"\)') { return 'history-chart-note-must-be-gated-in-compat' }
    if ($Cht -match 'HistoryService\s*\.\s*ClearHistory\s*\(') { return 'history-chart-note-must-not-touch-history-storage' }
    # A5：特产（库存/年产/王国价）在兼容模式下是死值（帝盒无特产概念）⇒ 只留一行 muted 说明。
    if ($Kp -notmatch 'UIHelpers\.L\("specialty_compat_na"\)') { return 'city-panel-specialty-must-show-compat-note' }
    if ($Kp -notmatch '(?s)if \(Core\.Compat\.CompatMode\.Active\)\s*\{[^}]*specialty_compat_na[^}]*return;') { return 'city-panel-specialty-note-must-be-gated' }
    foreach ($lf8 in @('ch.json', 'zh_tw.json', 'en.json', 'ja.json', 'ru.json', 'de.json')) {
        if ($Langs[$lf8] -notmatch '"col_empire"\s*:\s*"[^"]+') { return ('locale-col-empire-missing:' + $lf8) }
        if ($Langs[$lf8] -notmatch '"history_compat_note"\s*:\s*"[^"]+') { return ('locale-history-compat-note-missing:' + $lf8) }
        if ($Langs[$lf8] -notmatch '"specialty_compat_na"\s*:\s*"[^"]+') { return ('locale-specialty-compat-na-missing:' + $lf8) }
    }
    # ── 7) 零越界：Active 只许白名单读 ──
    if ($Illegal -and $Illegal.Count -gt 0) { return ('active-read-outside-whitelist:' + ($Illegal -join ',')) }

    return ''
}

$illegal = Find-IllegalActiveReaders $Root
$v = Get-Violation (Strip-Comments $prefs) (Strip-Comments $compat) (Strip-Comments $main) (Strip-Comments $set) `
    (Strip-Comments $pipe) (Strip-Comments $patchTax) (Strip-Comments $patchFood) (Strip-Comments $patchInh) (Strip-Comments $ctl) (Strip-Comments $nd) (Strip-Comments $met) (Strip-Comments $col) (Strip-Comments $eng) (Strip-Comments $hud) (Strip-Comments $pg) (Strip-Comments $ne) (Strip-Comments $inh) (Strip-Comments $lab) (Strip-Comments $np) (Strip-Comments $era) (Strip-Comments $kpk) $langs $illegal (Strip-Comments $csp) (Strip-Comments $ksp) (Strip-Comments $uic) (Strip-Comments $cht)
if ($v -ne '') { Write-Host "COMPAT_RED: $v"; exit 1 }
Write-Host 'COMPAT_MODE_GREEN: 模式位默认自动 + mod.json 判据扫两根 + 会话缓存/可重探 + 不碰第三方程序集 + 启动日志自证 + 设置窗口三态 + 六语 + P1-a/P1-c 让位（8 个阶段：6 个纯写钱 + CycleModulator + Population；3 个钱流补丁；控制力模型；外交 5 个入口）+ 城市面板数值换源（控制力/税基/财富/阶层 ← 帝盒 TryCityControl/TryCityIncome/TryCityTreasury/TryCityClassBuckets，短路闸门）+ 兼容模式无市场（我们那张 24 行表在城/国两块侧面板整块隐藏，只留帝盒四商品或一行 market_ec_unavailable）+ 市场反射失败重试节流且 Describe 报 市场=OK/缺 + 帝国榜列头换标签（帝国/财政/人均/—，闸在调用点、CreateKingdomHeader 不读 Active）+ 趋势图口径标注 history_compat_note（只加文案、不清历史）+ 特产死值改一行 specialty_compat_na + Active 仅白名单可读（零越界）'

$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$Prefs2, [string]$Compat2, [string]$Main2, [string]$Set2, [string]$Pipe2,
          [string]$PTax2, [string]$PFood2, [string]$PInh2, [string]$Ctl2 = $null, [string]$Nd2 = $null, [string]$Met2 = $null, [string]$Col2 = $null, [string]$Eng2 = $null, [string]$Hud2 = $null, [string]$Pg2 = $null, [string]$Ne2 = $null, [string]$Inh2 = $null, [string]$Lab2 = $null, [string]$Np2 = $null, [string]$Era2 = $null, [string]$Kp2 = $null, [hashtable]$Langs2 = $null, [string[]]$Illegal2 = $null, [string]$Csp2 = $null, [string]$Ksp2 = $null, [string]$Uic2 = $null, [string]$Cht2 = $null)
    if ([string]::IsNullOrEmpty($Ctl2)) { $Ctl2 = $ctl }
    if ([string]::IsNullOrEmpty($Nd2)) { $Nd2 = $nd }
    if ([string]::IsNullOrEmpty($Met2)) { $Met2 = $met }
    if ([string]::IsNullOrEmpty($Col2)) { $Col2 = $col }
    if ([string]::IsNullOrEmpty($Eng2)) { $Eng2 = $eng }
    if ([string]::IsNullOrEmpty($Hud2)) { $Hud2 = $hud }
    if ([string]::IsNullOrEmpty($Pg2)) { $Pg2 = $pg }
    if ([string]::IsNullOrEmpty($Ne2)) { $Ne2 = $ne }
    if ([string]::IsNullOrEmpty($Inh2)) { $Inh2 = $inh }
    if ([string]::IsNullOrEmpty($Lab2)) { $Lab2 = $lab }
    if ([string]::IsNullOrEmpty($Np2)) { $Np2 = $np }
    if ([string]::IsNullOrEmpty($Era2)) { $Era2 = $era }
    if ([string]::IsNullOrEmpty($Kp2)) { $Kp2 = $kpk }
    if ([string]::IsNullOrEmpty($Csp2)) { $Csp2 = $csp }
    if ([string]::IsNullOrEmpty($Uic2)) { $Uic2 = $uic }
    if ([string]::IsNullOrEmpty($Cht2)) { $Cht2 = $cht }
    if ([string]::IsNullOrEmpty($Ksp2)) { $Ksp2 = $ksp }
    if ($null -eq $Langs2) { $Langs2 = $langs }
    if ($null -eq $Illegal2) { $Illegal2 = @() }
    $vv = Get-Violation (Strip-Comments $Prefs2) (Strip-Comments $Compat2) (Strip-Comments $Main2) (Strip-Comments $Set2) `
        (Strip-Comments $Pipe2) (Strip-Comments $PTax2) (Strip-Comments $PFood2) (Strip-Comments $PInh2) (Strip-Comments $Ctl2) (Strip-Comments $Nd2) (Strip-Comments $Met2) (Strip-Comments $Col2) (Strip-Comments $Eng2) (Strip-Comments $Hud2) (Strip-Comments $Pg2) (Strip-Comments $Ne2) (Strip-Comments $Inh2) (Strip-Comments $Lab2) (Strip-Comments $Np2) (Strip-Comments $Era2) (Strip-Comments $Kp2) $Langs2 $Illegal2 (Strip-Comments $Csp2) (Strip-Comments $Ksp2) (Strip-Comments $Uic2) (Strip-Comments $Cht2)
    if ($vv -eq '') {
        Write-Host "COMPAT_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $vv"
}

$langsNoAuto = @{}
foreach ($lf in $LangFiles) { $langsNoAuto[$lf] = ($langs[$lf] -replace '"compat_state_auto"\s*:[^\r\n]*', '') }
$langsNoKey = @{}
foreach ($lf in $LangFiles) { $langsNoKey[$lf] = ($langs[$lf] -replace '"settings_compat"\s*:[^\r\n]*', '') }
$langsNoNote = @{}
foreach ($lf in $LangFiles) { $langsNoNote[$lf] = ($langs[$lf] -replace '"market_ours_note"\s*:[^\r\n]*', '') }
$langsNoEcWealth = @{}
foreach ($lf in $LangFiles) { $langsNoEcWealth[$lf] = ($langs[$lf] -replace '"cabinet_city_tax_wealth_ec"\s*:[^\r\n]*', '') }
$langsNoNa = @{}
foreach ($lf in $LangFiles) { $langsNoNa[$lf] = ($langs[$lf] -replace '"compat_value_na"\s*:[^\r\n]*', '') }
$langsNoEcUnavail = @{}
foreach ($lf in $LangFiles) { $langsNoEcUnavail[$lf] = ($langs[$lf] -replace '"market_ec_unavailable"\s*:[^\r\n]*', '') }
$langsNoColEmpire = @{}
foreach ($lf in $LangFiles) { $langsNoColEmpire[$lf] = ($langs[$lf] -replace '"col_empire"\s*:[^\r\n]*', '') }
$langsNoHistoryNote = @{}
foreach ($lf in $LangFiles) { $langsNoHistoryNote[$lf] = ($langs[$lf] -replace '"history_compat_note"\s*:[^\r\n]*', '') }
$langsNoSpecNa = @{}
foreach ($lf in $LangFiles) { $langsNoSpecNa[$lf] = ($langs[$lf] -replace '"specialty_compat_na"\s*:[^\r\n]*', '') }
$empty = @()

# ── 模式位 ──
Test-Mutation -Name 'pref-default-not-zero' -Prefs2 ($prefs.Replace('internal static int CompatMode;', 'internal static int CompatMode = 1;')) -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'dto-default-not-zero' -Prefs2 ($prefs.Replace('public int CompatMode { get; set; }', 'public int CompatMode { get; set; } = 1;')) -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'state-auto-not-zero' -Prefs2 $prefs -Compat2 ($compat.Replace('Auto = 0,', 'Auto = 2,')) -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'load-does-not-read' -Prefs2 ($prefs.Replace('CompatMode = dto.CompatMode;', '')) -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'save-does-not-write' -Prefs2 ($prefs.Replace('CompatMode = CompatMode,', '')) -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty

# ── 检测 ──
Test-Mutation -Name 'probe-uses-dll' -Prefs2 $prefs -Compat2 ($compat.Replace('Path.Combine(dir, "mod.json")', 'Path.Combine(dir, "Frontiers.dll")')) -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'probe-checks-close-marker' -Prefs2 $prefs -Compat2 ($compat.Replace('Path.Combine(dir, "mod.json")', 'Path.Combine(dir, "mod.json.close")')) -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'probe-single-root' -Prefs2 $prefs -Compat2 ($compat.Replace('Path.Combine(Path.Combine(Path.Combine(game, "worldbox_Data"), "StreamingAssets"), "mods"),', '')) -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'probe-no-cache' -Prefs2 $prefs -Compat2 ($compat.Replace('if (_probed && !pForce) return;', '')) -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'probe-loads-assembly' -Prefs2 $prefs -Compat2 ($compat.Replace('string dirName = Path.GetFileName(dir) ?? "";', 'System.Reflection.Assembly.Load("EmpireCraft"); string dirName = Path.GetFileName(dir) ?? "";')) -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'set-state-no-save' -Prefs2 $prefs -Compat2 ($compat.Replace('Services.UiPrefs.Save();', '')) -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty

# ── 入口 ──
Test-Mutation -Name 'no-startup-log' -Prefs2 $prefs -Compat2 $compat -Main2 ($main.Replace('CompatMode.LogOnce()', 'CompatMode.Probe(false)')) -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'settings-row-missing' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 ($set.Replace('"settings_compat"', '"settings_compat_typo"')) -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'settings-cycle-missing' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 ($set.Replace('CompatMode.Cycle()', 'CompatMode.Probe(false)')) -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'locale-key-missing' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langsNoKey -Illegal2 $empty
Test-Mutation -Name 'locale-auto-missing' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langsNoAuto -Illegal2 $empty

# ── P1-a 让位 ──
Test-Mutation -Name 'pipeline-guard-dropped' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 ($pipe.Replace('if (CompatMode.Active && SkipInCompat(stage))', 'if (false && SkipInCompat(stage))')) -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'stage-skip-missing' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 ($pipe.Replace('                case AnnualStage.EconRework:' + [string][char]10 + '                    return true;', '                    return true;')) -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'events-added-to-skip' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 ($pipe.Replace('                case AnnualStage.WealthTax:', '                case AnnualStage.Events:' + [string][char]10 + '                case AnnualStage.WealthTax:')) -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'patch-tax-guard-dropped' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 ($patchTax.Replace('if (Compat.CompatMode.Active)', 'if (false)')) -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'patch-food-guard-dropped' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 ($patchFood.Replace('if (Compat.CompatMode.Active)', 'if (false)')) -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'patch-inherit-guard-dropped' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 ($patchInh.Replace('if (Compat.CompatMode.Active)', 'if (false)')) -Langs2 $langs -Illegal2 $empty

# ── P1-c：控制力 / 外交让位 ──
Test-Mutation -Name 'control-not-gated' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Ctl2 ($ctl.Replace('if (CompatMode.Active) return false;', '' )) -Nd2 $nd -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'diplomacy-guards-dropped' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Ctl2 $ctl -Nd2 ($nd.Replace('Compat.CompatMode.Active', 'false')) -Langs2 $langs -Illegal2 $empty

# ── P2：读它们的数 ──
Test-Mutation -Name 'metrics-loads-assembly' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Ctl2 $ctl -Nd2 $nd -Met2 ($met.Replace('AppDomain.CurrentDomain.GetAssemblies()', 'Assembly.Load("zzz").GetTypes()')) -Col2 $col -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'collector-not-gated' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Ctl2 $ctl -Nd2 $nd -Met2 $met -Col2 ($col.Replace('if (CompatMode.Active)', 'if (true)')) -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'population-zero-on-miss' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Ctl2 $ctl -Nd2 $nd -Met2 $met -Col2 ($col.Replace(' && ecPop > 0f) pop = (int)ecPop;', ') pop = 0;')) -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'metrics-cache-failure-forever' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Ctl2 $ctl -Nd2 $nd -Met2 ($met.Replace('if (now < _nextRetryAt) return;', 'if (false) return;')) -Col2 $col -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'probe-writer-dropped' -Prefs2 $prefs -Compat2 ($compat.Replace('internal static void WriteProbe()', 'internal static void WriteProbeRemoved()')) -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Ctl2 $ctl -Nd2 $nd -Met2 $met -Col2 $col -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'engine-override-ungated' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Ctl2 $ctl -Nd2 $nd -Met2 $met -Col2 $col -Eng2 ($eng.Replace('if (Core.Compat.CompatMode.Active)', 'if (true)')) -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'percapita-uses-our-gdp' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Ctl2 $ctl -Nd2 $nd -Met2 ($met.Replace('st.AvgWealth = income / pop;', 'st.AvgWealth = st.GDP / pop;')) -Col2 $col -Eng2 $eng -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'treasury-fallback-dropped' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Ctl2 $ctl -Nd2 $nd -Met2 ($met.Replace('if (income <= 0 && hasTreasury && treasury > 0) income = treasury;', 'if (false) { }')) -Col2 $col -Eng2 $eng -Langs2 $langs -Illegal2 $empty

Test-Mutation -Name 'globals-not-recomputed' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Ctl2 $ctl -Nd2 $nd -Met2 $met -Col2 $col -Eng2 ($eng.Replace('GlobalGDP = gGdp;', '')) -Langs2 $langs -Illegal2 $empty

# ── 城市面板市场区换源（帝盒四商品）──
Test-Mutation -Name 'city-panel-market-read-dropped' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty -Kp2 ($kpk.Replace('Capabilities.Market.TrySlot(city, i', 'Capabilities.Market.TrySlot(city, 0'))
Test-Mutation -Name 'city-panel-ec-market-ungated' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty -Kp2 ($kpk.Replace('if (Core.Compat.CompatMode.Active) BuildEcMarket(city, into);', 'BuildEcMarket(city, into);'))
Test-Mutation -Name 'city-panel-ec-market-zero-on-miss' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty -Kp2 ($kpk.Replace('if (!any) return;', 'if (false) return;'))
Test-Mutation -Name 'locale-market-ours-note-missing' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langsNoNote -Illegal2 $empty

# ── 城市面板数值换源（控制力 / 税基 / 财富 / 阶层 ← 帝盒）──
Test-Mutation -Name 'city-panel-ec-gate-dropped' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty -Kp2 ($kpk.Replace('bool ec = Core.Compat.CompatMode.Active && city != null;', 'bool ec = city != null;'))
Test-Mutation -Name 'city-panel-ec-control-read-dropped' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty -Kp2 ($kpk.Replace('bool hasEcControl = ec && Core.Compat.Capabilities.Control.TryCity(city, out ecControl);', 'bool hasEcControl = false;'))
Test-Mutation -Name 'city-panel-ec-taxbase-read-dropped' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty -Kp2 ($kpk.Replace('bool hasEcIncome = ec && Core.Compat.Capabilities.Income.TryCity(city, out ecIncome);', 'bool hasEcIncome = false;'))
Test-Mutation -Name 'city-panel-ec-wealth-read-dropped' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty -Kp2 ($kpk.Replace('bool hasEcTreasury = ec && Core.Compat.Capabilities.Treasury.TryCity(city, out ecTreasury);', 'bool hasEcTreasury = false;'))
Test-Mutation -Name 'city-panel-ec-estates-read-dropped' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty -Kp2 ($kpk.Replace('bool hasEcBuckets = ec && Core.Compat.Capabilities.Classes.TryBuckets(city, out ecNoble, out ecSoldier, out ecCitizen, out ecCommon);', 'bool hasEcBuckets = false;'))
Test-Mutation -Name 'city-panel-ec-estates-total-read-dropped' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty -Kp2 ($kpk.Replace('bool hasEcPop = ec && Core.Compat.Capabilities.Population.TryCity(city, out ecPop);', 'bool hasEcPop = false;'))
Test-Mutation -Name 'city-panel-ec-control-zero-on-miss' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty -Kp2 ($kpk.Replace('if (hasEcControl)', 'if (true)'))
Test-Mutation -Name 'city-panel-ec-estates-fallback-dropped' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty -Kp2 ($kpk.Replace('if (hasEcBuckets)', 'if (true)'))
Test-Mutation -Name 'city-panel-missing-value-zero-on-miss' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty -Kp2 ($kpk.Replace('UIHelpers.L("compat_value_na")', '"0"'))
Test-Mutation -Name 'class-buckets-groups-dropped' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Met2 ($met.Replace('ReadObj(pop, "groups")', 'ReadObj(pop, "groupsX")')) -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'class-buckets-noble-mapping-dropped' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Met2 ($met.Replace('case "Noble": case "Landlord": case "SlaveOwner": return 0;', 'case "Noble": return 0;')) -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'locale-city-tax-wealth-ec-missing' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langsNoEcWealth -Illegal2 $empty
Test-Mutation -Name 'locale-compat-value-na-missing' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langsNoNa -Illegal2 $empty

# ── 「兼容模式无市场」：我们那张 24 行表整块隐藏（城/国两块侧面板 + CityPanelKit 兜底闸）──
Test-Mutation -Name 'city-side-panel-market-ungated' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty -Csp2 ($csp.Replace('if (!Core.Compat.CompatMode.Active)', 'if (true)'))
Test-Mutation -Name 'kingdom-side-panel-market-ungated' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty -Ksp2 ($ksp.Replace('if (!Core.Compat.CompatMode.Active)', 'if (true)'))
Test-Mutation -Name 'kingdom-side-panel-unavailable-dropped' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty -Ksp2 ($ksp.Replace('market_ec_unavailable', 'cabinet_market_empty'))
Test-Mutation -Name 'market-rows-ungated' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty -Kp2 ($kpk.Replace('if (Core.Compat.CompatMode.Active) { into.Clear(); return 0; }', 'if (false) { into.Clear(); return 0; }'))
Test-Mutation -Name 'city-panel-our-quote-ungated' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty -Kp2 ($kpk.Replace('if (Core.Compat.CompatMode.Active)' + [string][char]10, 'if (!Core.Compat.CompatMode.Active)' + [string][char]10))
Test-Mutation -Name 'city-panel-ec-unavailable-row-dropped' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty -Kp2 ($kpk.Replace('into.Row(UIHelpers.L("market_ec_unavailable"), PanelLineTone.Muted)', 'into.Row("", PanelLineTone.Muted)'))
Test-Mutation -Name 'city-panel-ec-note-restored' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty -Kp2 ($kpk.Replace('into.Head(UIHelpers.L("market_ec_head"));', 'into.Row(UIHelpers.Lf("market_ours_note_fmt", UIHelpers.L("market_ours_note")));'))
Test-Mutation -Name 'market-resolve-no-retry-throttle' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Met2 ($met.Replace('if (now < _marketRetryAt) return;', 'if (false) return;')) -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'metrics-describe-drops-market' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Met2 ($met.Replace('" 市场="', '" 市场X="')) -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'locale-market-ec-unavailable-missing' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langsNoEcUnavail -Illegal2 $empty

# ── 收尾三件：帝国榜列头 / 历史曲线口径标注 / 特产死值说明 ──
Test-Mutation -Name 'empire-header-name-restored' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty -Uic2 ($uic.Replace('UIHelpers.L(pEmpireMode ? "col_empire" : "col_kingdom")', 'UIHelpers.L("col_kingdom")'))
Test-Mutation -Name 'empire-header-fiscal-restored' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty -Uic2 ($uic.Replace('UIHelpers.L(pEmpireMode ? "hud_label_fiscal" : "col_gdp")', 'UIHelpers.L("col_gdp")'))
Test-Mutation -Name 'empire-header-gini-restored' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty -Uic2 ($uic.Replace('UIHelpers.L(pEmpireMode ? "compat_value_na" : "col_gini")', 'UIHelpers.L("col_gini")'))
Test-Mutation -Name 'empire-header-default-not-false' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty -Uic2 ($uic.Replace('bool pEmpireMode = false', 'bool pEmpireMode = true'))
Test-Mutation -Name 'empire-header-reads-active' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty -Uic2 ($uic.Replace('var row = new GameObject("KingdomHeader"', 'if (Core.Compat.CompatMode.Active) { } var row = new GameObject("KingdomHeader"'))
Test-Mutation -Name 'empire-header-call-not-switched' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty -Hud2 ($hud.Replace('CreateKingdomHeader(_content.transform, _gameFont, contentW, Fs(1f), empireMode)', 'CreateKingdomHeader(_content.transform, _gameFont, contentW, Fs(1f))'))
Test-Mutation -Name 'history-note-ungated' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty -Cht2 ($cht.Replace('if (Core.Compat.CompatMode.Active)', 'if (false)'))
Test-Mutation -Name 'history-note-key-swapped' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty -Cht2 ($cht.Replace('UIHelpers.L("history_compat_note")', 'UIHelpers.L("chart_no_data")'))
Test-Mutation -Name 'history-note-clears-curve' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty -Cht2 ($cht.Replace('UIHelpers.L("history_compat_note"), color: UIStyles.TextMuted);', 'UIHelpers.L("history_compat_note"), color: UIStyles.TextMuted); HistoryService.ClearHistory();'))
Test-Mutation -Name 'specialty-note-dropped' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 $empty -Kp2 ($kpk.Replace('UIHelpers.L("specialty_compat_na")', 'UIHelpers.L("cabinet_city_spec_none")'))
Test-Mutation -Name 'locale-col-empire-missing' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langsNoColEmpire -Illegal2 $empty
Test-Mutation -Name 'locale-history-compat-note-missing' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langsNoHistoryNote -Illegal2 $empty
Test-Mutation -Name 'locale-specialty-compat-na-missing' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langsNoSpecNa -Illegal2 $empty

# ── 零越界 ──
Test-Mutation -Name 'active-read-in-engine' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Pipe2 $pipe -PTax2 $patchTax -PFood2 $patchFood -PInh2 $patchInh -Langs2 $langs -Illegal2 @('Core\EconomyEngine.cs')

Write-Host ("COMPAT_MODE_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
