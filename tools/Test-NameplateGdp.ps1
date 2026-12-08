param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 【名牌 GDP】2026-10-18
#
# 用户方法论（原话）：「先读 dlc 是怎么实现的，然后在新版本原版中查找对应，
#                      最后查看现有模组思考有没有可以借鉴的地方」
#
# 参考实现（用户指定，0.22 DLC / build 558，逐行核对过）：
#   `E:\code\new\工程\政治经济文化dlc\Code\更好的显示生物信息\BetterCreatureInfo.cs`
#   的 `MapTextMoneyPatch` —— Postfix 挂在 `MapText.showTextKingdom` / `showTextCity` 上，
#   用稳定标记 `"  |  "` 截断重建（幂等），并守卫"未装载完不显示"（防读档后显示 0）。
#   （该 DLC 的 `国家铭牌金钱 / 城市铭牌金钱` 只是设置页登记名，实现就在那个文件里。）
#
# 本版本（build 719，已逐行核对 `ilspy\decomp\base`）：
#   · `MapText` → `NameplateText`；文本在私有字段 `_text_name`（NameplateText.cs:91）；
#   · `showTextKingdom` L329 / `showTextCity` L480（internal ⇒ build 引用 Publicized 程序集）；
#   · 「名牌显不显示」= `Zones.showMapNames()`（Zones.cs:64）；
#   · 当前模式 = `Zones.getForcedMapMode()` 优先，否则 `getCurrentMapBorderMode()`，
#     None 时原版当 City（`NameplateManager.getCurrentMode()` NameplateManager.cs:267-286）。
#
# 本门禁守的是**显示条件**（用户点名的难点），四条缺一不可：
#   ① 名牌不显示 ⇒ 不显示 GDP；② 国家模式 ⇒ 国家 GDP；③ 城市模式 ⇒ 城市 GDP；
#   ④ 其它模式 / 数据缺失 ⇒ 不显示。另守：GDP 取值**复用既有口径**（不新造）、
#   每帧不分配（文本没变不写）、异常不炸、补丁已登记、规则文档在册。
#
# 含变异自证：变异不变红即失败（照 Test-ArmyMapLabel.ps1 的做法）。
# ─────────────────────────────────────────────────────────────────────────────

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)

function Read-T([string]$rel) {
    $p = Join-Path $Root $rel
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { return $null }
    return [System.IO.File]::ReadAllText($p, $utf8)
}

$engine   = Read-T 'Core\NameplateGdp.cs'
$patch    = Read-T 'Core\Patches\PatchNameplateGdp.cs'
$installer = Read-T 'Core\PatchInstaller.cs'
$collect  = Read-T 'Core\DataCollector.cs'
$worker   = Read-T 'Core\TradeSimulationWorker.cs'
$cityData = Read-T 'Core\Data\CityEconomyData.cs'
$economy  = Read-T 'Core\EconomyEngine.cs'
$docs     = Read-T 'docs\patches.md'
$buildPs1 = Read-T 'build_local.ps1'
$auditPs1 = Read-T 'performance_audit.ps1'
# 2026-12-08: the kill switch now delegates to UnrestConfig.GdpNameplateEnabled, so the
# mirror field must be checked here too (it is the single source of the on/off state).
$unrestCfg = Read-T 'Models\UnrestConfig.cs'

# 【2026-10-19 六语本地化】六个语言文件原文 + 解析后的键值（名牌标签必须来自这里）
$LocaleFiles = @('ch.json', 'zh_tw.json', 'en.json', 'ja.json', 'ru.json', 'de.json')
$localeText = @{}
$localeMap = @{}
foreach ($lf in $LocaleFiles) {
    $t = Read-T ('Locales\' + $lf)
    $localeText[$lf] = $t
    if ([string]::IsNullOrWhiteSpace($t)) { $localeMap[$lf] = $null; continue }
    try { $localeMap[$lf] = $t | ConvertFrom-Json } catch { $localeMap[$lf] = $null }
}

# 必需文件清单（成对：相对路径, 内容）；缺一即 RED（不假装通过）
$required = @(
    @('Core\NameplateGdp.cs', $engine),
    @('Core\Patches\PatchNameplateGdp.cs', $patch),
    @('Core\PatchInstaller.cs', $installer),
    @('Core\DataCollector.cs', $collect),
    @('Core\TradeSimulationWorker.cs', $worker),
    @('Core\Data\CityEconomyData.cs', $cityData),
    @('Core\EconomyEngine.cs', $economy),
    @('docs\patches.md', $docs),
    @('build_local.ps1', $buildPs1),
    @('performance_audit.ps1', $auditPs1)
)
foreach ($pair in $required) {
    if ([string]::IsNullOrWhiteSpace($pair[1])) { Write-Host "NAMEPLATE_GDP_RED: missing $($pair[0])"; exit 1 }
}

function Strip-Comments([string]$s) {
    if ($s -eq $null) { return $null }
    $s = [regex]::Replace($s, '(?s)/\*.*?\*/', '')
    return ($s -replace '(?m)//.*$', '')
}

# 只取某个方法的函数体（从 signature 起、到下一个 8 空格缩进的右花括号为止，即该类成员的收尾）；
# 取不到返回 $null。用正则而非 IndexOf：源文件是 CRLF，字面量换行匹配不上。
function Get-Body([string]$src, [string]$signature, [string]$endMarker) {
    $i = $src.IndexOf($signature)
    if ($i -lt 0) { return $null }
    $m = [regex]::Match($src.Substring($i), '(?m)^        \}')
    if (-not $m.Success) { return $null }
    return $src.Substring($i, $m.Index + $m.Length)
}

function Get-Violation {
    param([string]$Engine, [string]$Patch, [string]$Installer, [string]$Collect,
          [string]$Worker, [string]$CityData, [string]$Economy, [string]$Docs,
          [string]$BuildPs1, [string]$AuditPs1, [string]$PatchRaw, [hashtable]$Locales,
          [string]$EngineRaw)

    if ([string]::IsNullOrEmpty($PatchRaw)) { $PatchRaw = $script:PatchRawText }
    if ($null -eq $Locales) { $Locales = $script:LocaleMap }
    if ([string]::IsNullOrEmpty($EngineRaw)) { $EngineRaw = $script:EngineRawText }

    # ═══ 0) 出处：必须写明参考实现与 719 对应点（防"以后有人不知道为什么要这么写"）═══
    #     这几条查**原文**（含注释）：出处就写在注释里，去注释后再查等于没查。
    #     【2026-10-19】补丁改为挂在 setText（国家/城市两条链的公共收口），
    #     所以"覆盖国家/城市"这条断言改查原文里对两条链的记载（语义不变：
    #     补丁必须明确覆盖 showTextKingdom 与 showTextCity 这**两条**链）。
    if ($PatchRaw -notmatch 'BetterCreatureInfo') { return 'patch-must-cite-the-0.22-DLC-reference' }
    if ($PatchRaw -notmatch 'MapTextMoneyPatch') { return 'patch-must-name-the-DLC-class-imitated' }
    if ($PatchRaw -notmatch 'NameplateText') { return 'patch-must-name-the-719-target-type' }
    if ($PatchRaw -notmatch 'showTextKingdom') { return 'patch-must-target-showTextKingdom' }
    if ($PatchRaw -notmatch 'showTextCity') { return 'patch-must-target-showTextCity' }
    if ($Engine -notmatch 'Zones\.showMapNames\(\)') { return 'engine-must-ask-vanilla-whether-nameplates-show' }

    # ═══ 0b) 【2026-10-19 六语】标签必须来自 locale 键，代码里不许有 "GDP" 字面量 ═══
    if ($Engine -notmatch 'LocalizationService\.Get\("nameplate_gdp"\)') { return 'label-must-come-from-locale-key' }
    if ($Engine -notmatch 'LocalizationService\.Get\("nameplate_gdp_fmt"\)') { return 'segment-format-must-come-from-locale-key' }
    # 去注释后仍出现 "GDP" 双引号字面量 ⇒ 硬编码（中文注释里提到 GDP 不算，故先剥注释）
    if ($Engine -match '"GDP') { return 'engine-must-not-hardcode-the-gdp-label' }
    if ($Patch -match '"GDP') { return 'patch-must-not-hardcode-the-gdp-label' }
    # 每帧路径：不许在取词链上做 string.Format / Lf（那会每帧分配）
    if ($Engine -match 'string\.Format|\bLf\(') { return 'per-frame-path-must-not-format-strings' }
    # 语言变化才查表（稳态零查表）：必须存在语言引用比较的短路
    if ($Engine -notmatch 'if \(lang == _locLang\) return;') { return 'locale-lookup-must-be-cached-per-language' }

    # ═══ 0c) 六语语言包：两个键齐全 + 各语言取值正确 + 模板占位符契约 ═══
    foreach ($lf in @('ch.json', 'zh_tw.json', 'en.json', 'ja.json', 'ru.json', 'de.json')) {
        $m = $Locales[$lf]
        if ($null -eq $m) { return "locale-must-be-valid-json: $lf" }
        $props = @($m.PSObject.Properties | ForEach-Object { $_.Name })
        if ($props -notcontains 'nameplate_gdp') { return "locale-missing-label-key: $lf" }
        if ($props -notcontains 'nameplate_gdp_fmt') { return "locale-missing-format-key: $lf" }
        $label = [string]$m.nameplate_gdp
        $fmt = [string]$m.nameplate_gdp_fmt
        if ([string]::IsNullOrWhiteSpace($label)) { return "locale-empty-label: $lf" }
        if ([string]::IsNullOrWhiteSpace($fmt)) { return "locale-empty-format: $lf" }
        # 模板契约：{0} 必须在 {1} 之前（SplitTemplate 依赖它）
        $i0 = $fmt.IndexOf('{0}'); $i1 = $fmt.IndexOf('{1}')
        if ($i0 -lt 0 -or $i1 -lt 0 -or $i1 -lt $i0) { return "locale-format-must-be-prefix-0-then-1: $lf" }
        # 【语言差异】俄语 ВВП / 德语 BIP；简繁英日 GDP —— 不许照抄英文
        if ($lf -eq 'ru.json') { if ($label -notmatch 'ВВП') { return 'ru-label-must-be-VVP-not-GDP' } }
        elseif ($lf -eq 'de.json') { if ($label -notmatch 'BIP') { return 'de-label-must-be-BIP-not-GDP' } }
        else { if ($label -ne 'GDP') { return "label-must-be-GDP-for: $lf" } }
    }

    # ═══ 1) 条件① 名牌不显示 ⇒ 不显示 GDP ═══
    #     NamesVisible() 必须真的问原版，且**异常时 fail-closed（false）**
    $nv = Get-Body $Engine 'internal static bool NamesVisible()' "`n        }"
    if ($nv -eq $null) { return 'names-visible-must-exist' }
    if ($nv -notmatch 'Zones\.showMapNames\(\)') { return 'names-visible-must-call-vanilla' }
    if ($nv -notmatch '(?s)catch \(Exception\) \{ return false; \}') { return 'names-visible-must-fail-closed' }
    #     取后缀时必须**先**查名牌可见性（在取任何 GDP 之前）
    $sf = Get-Body $Engine 'internal static string SuffixFor(' "`n        }"
    if ($sf -eq $null) { return 'suffix-for-must-exist' }
    $iNames = $sf.IndexOf('NamesVisible()')
    $iK = $sf.IndexOf('KingdomGdp(')
    $iC = $sf.IndexOf('CityGdp(')
    if ($iNames -lt 0) { return 'suffix-must-check-nameplate-visibility' }
    if ($iK -lt 0 -or $iC -lt 0) { return 'suffix-must-read-both-gdp-values' }
    if ($iNames -gt $iK -or $iNames -gt $iC) { return 'visibility-must-be-checked-before-any-gdp-lookup' }
    if ($sf -notmatch '(?s)if \(!NamesVisible\(\)\) return null;') { return 'suffix-must-return-null-when-nameplates-hidden' }

    # ═══ 2) 条件② 国家模式 ⇒ 国家 GDP ═══
    if ($sf -notmatch '(?s)if \(!IsKingdomMode\(\)\) return null;') { return 'kingdom-branch-must-require-kingdom-mode' }
    if ($sf -notmatch '(?s)long gdpK = KingdomGdp\(pKingdom\);') { return 'kingdom-branch-must-read-kingdom-gdp' }
    if ($sf -notmatch '(?s)if \(gdpK <= 0L\) return null;') { return 'kingdom-branch-must-hide-non-positive' }

    # ═══ 3) 条件③ 城市模式 ⇒ 城市 GDP ═══
    if ($sf -notmatch '(?s)if \(!IsCityMode\(\)\) return null;') { return 'city-branch-must-require-city-mode' }
    if ($sf -notmatch '(?s)long gdpC = CityGdp\(pCity\);') { return 'city-branch-must-read-city-gdp' }
    if ($sf -notmatch '(?s)if \(gdpC <= 0L\) return null;') { return 'city-branch-must-hide-non-positive' }

    # ═══ 4) 条件④ 模式判定必须是 719 原版那一套（None ⇒ City），且 fail-closed ═══
    # 【2026-10-19】CurrentMode 拆成"按帧缓存的壳 + ComputeCurrentMode 实体"，
    # 判据全在实体里 ⇒ 断言锚点跟着换到实体（语义不变：问原版、None 当 City、异常 fail-closed）。
    if ($Engine -notmatch 'internal static MetaType CurrentMode\(\)') { return 'current-mode-must-exist' }
    if ($Engine -notmatch '(?s)if \(frame == _modeFrame\) return _modeCache;') { return 'current-mode-must-be-frame-cached' }
    $cm = Get-Body $Engine 'private static MetaType ComputeCurrentMode()' "`n        }"
    if ($cm -eq $null) { return 'compute-current-mode-must-exist' }
    if ($cm -notmatch 'if \(!NamesVisible\(\)\) return MetaType\.None;') { return 'current-mode-must-return-none-when-hidden' }
    if ($cm -notmatch 'Zones\.hasPowerForceMapMode\(\)') { return 'current-mode-must-honor-forced-mode' }
      # 【2026-10-20 换锚点·不删断言】新 NML 的 publicized 不再公开 Zones.getForcedMapMode（error CS0117）⇒ 直调编不过 ✗。
      # 契约不变：当前模式必须先取"神力强制模式"，取不到回退 public 的 getCurrentMapBorderMode（名牌每帧，绝不抛）。
      if ($Engine -notmatch 'GetMethod\("getForcedMapMode"' ) { return 'current-mode-must-use-forced-mode' }
    if ($cm -notmatch 'Zones\.getCurrentMapBorderMode\(\)') { return 'current-mode-must-use-border-mode' }
    if ($cm -notmatch 'if \(mode\.isNone\(\)\) mode = MetaType\.City;') { return 'current-mode-must-treat-none-as-city-like-vanilla' }
    if ($cm -notmatch '(?s)catch \(Exception\) \{ return MetaType\.None; \}') { return 'current-mode-must-fail-closed' }
    if ($Engine -notmatch '(?s)return CurrentMode\(\) == MetaType\.Kingdom;') { return 'kingdom-mode-check-missing' }
    if ($Engine -notmatch '(?s)return CurrentMode\(\) == MetaType\.City;') { return 'city-mode-check-missing' }

    # ═══ 4b) 分支选择按"铭牌承载的对象类型"（联盟模式复用王国底板时不会误加）═══
    $sfs = Get-Body $Engine 'internal static string SuffixForSubject(' "`n        }"
    if ($sfs -eq $null) { return 'suffix-for-subject-must-exist' }
    if ($sfs -notmatch '(?s)var k = pSubject as Kingdom;') { return 'subject-branch-must-detect-kingdom' }
    if ($sfs -notmatch '(?s)var c = pSubject as City;') { return 'subject-branch-must-detect-city' }
    if ($sfs -notmatch '(?s)return SuffixFor\(k, null, true\);') { return 'subject-branch-must-route-kingdom-into-suffix-for' }
    if ($sfs -notmatch '(?s)return SuffixFor\(null, c, false\);') { return 'subject-branch-must-route-city-into-suffix-for' }
    # 非国家/非城市 ⇒ 必须原样返回 null（锚在**代码**上：判据拿到的是去注释文本）
    if ($sfs -notmatch '(?s)return SuffixFor\(null, c, false\);\s*return null;') { return 'subject-branch-must-reject-other-meta-types' }

    # ═══ 5) 取值口径：复用既有数据，不新造 ═══
    if ($Engine -notmatch '(?s)EconomyEngine\.KingdomStats\.TryGetValue\(pKingdom\.data\.id') { return 'kingdom-gdp-must-reuse-KingdomStats' }
    if ($Engine -notmatch '(?s)Data\.CityEconomy\.Of\(pCity\)\.CityGdp') { return 'city-gdp-must-reuse-CityEconomy' }
    if ($CityData -notmatch 'internal long CityGdp;') { return 'city-economy-data-must-carry-CityGdp' }
    #     城市 GDP 必须与王国 GDP 同一和式（同一遍遍历 / 同一个 Wealth 字段按 CityId 聚合）
    if ($Worker -notmatch 'public long CityId;') { return 'actor-record-must-carry-city-id' }
    if ($Worker -notmatch 'public readonly Dictionary<long, long> Cities') { return 'cycle-result-must-carry-per-city-sums' }
    if ($Worker -notmatch '(?s)cityAcc\[r\.CityId\] = prevCity \+ \(long\)w;') { return 'city-sum-must-use-the-same-wealth-term' }
    if ($Collect -notmatch '(?s)cid = acity\.data\.id;') { return 'collector-must-read-city-id' }
    if ($Collect -notmatch 'AddActor\(wealth, kid, cid, jobCode\);') { return 'collector-must-pass-city-id-to-worker' }
    if ($Economy -notmatch '(?s)NameplateGdp\.PublishCityGdp\(res\.Cities, res\.CollectionComplete') { return 'city-gdp-must-be-published-with-completeness' }
    #     残缺采集不许发布（实时刷新预算截断时宁可不显示）
    if ($Collect -notmatch '(?s)_lastCollectComplete = false;') { return 'collector-must-mark-truncated-collection' }
    if ($Engine -notmatch '(?s)internal static void Publish\(Dictionary<long, long> pCities, bool pComplete') { return 'ledger-publish-must-take-completeness' }
    if ($Engine -notmatch '(?s)if \(!pComplete\) return;') { return 'ledger-must-refuse-incomplete-collections' }

    # ═══ 6) 补丁：**setText 前缀**（在原版算宽度之前拼接）+ 只改入参 + 异常不炸 + 已登记 ═══
    # 【2026-10-19 宽度修复】原实现是 showTextKingdom/showTextCity 的 Postfix（追加到最终 Text.text），
    # 实机证明底板不会跟着变宽（ContentSizeFitter 在追加之前就算好了宽度）。
    # 现在改为 setName 的 Prefix —— 断言随之换锚点，**但契约不变**：
    #   "文本/宽度必须在同一次原版写文本里一起成立，不许事后补写渲染字段"。
    if ($Patch -notmatch 'AccessTools\.Method\(typeof\(NameplateText\), "setText"\)') { return 'must-resolve-setText' }
    if ($Patch -notmatch '(?s)h\.Patch\(setText, prefix:') { return 'must-prefix-setText-not-postfix-the-writers' }
    if ($Patch -notmatch '(?s)private static void SetTextPrefix\(NameplateText __instance, ref string pNewText\)') { return 'prefix-signature-must-be-native-and-ref-string' }
    if ($Patch -notmatch '(?s)if \(__instance\.is_mini\) return;') { return 'patch-must-skip-banner-only-mode' }
    if ($Patch -notmatch '(?s)if \(string\.IsNullOrEmpty\(pNewText\)\) return;') { return 'patch-must-skip-empty-text' }
    if ($Patch -notmatch '(?s)string suffix = NameplateGdp\.SuffixForSubject\(__instance\.nano_object\);') { return 'prefix-must-ask-the-engine-for-the-suffix' }
    if ($Patch -notmatch '(?s)if \(suffix == null\) return;') { return 'null-suffix-must-leave-the-text-untouched' }
    if ($Patch -notmatch '(?s)pNewText = pNewText \+ suffix;') { return 'patch-must-append-the-suffix-to-vanillas-input' }
    if ($Engine -notmatch $script:NeverThrowPattern) { return 'suffix-for-must-never-throw' }
    if ($Patch -notmatch '(?s)private static void WarnOnce\(Exception e\)') { return 'patch-must-warn-once-not-per-frame' }
    if ($Patch -notmatch '(?s)if \(_installed\) return;') { return 'install-must-be-idempotent' }
    if ($Installer -notmatch 'Patches\.PatchNameplateGdp\.TryInstall\(\)') { return 'patch-not-registered-in-installer' }

    # ═══ 6b) 【任务2 核心契约】底板宽度必须跟着 GDP 一起成立 ═══
    # 判据（二选一，本实现走第一条）：
    #   ① 追加发生在**原版算宽度之前**（即前缀改 setText 的入参）—— 原版随后
    #      `_text_width = preferredWidth + pAdditionalWidth` / `_text_rect.sizeDelta` 全按完整文本算，
    #      `.text` 真的变了 ⇒ Unity `SetLayoutDirty()` ⇒ `ContentSizeFitter` 用含 GDP 的首选宽重算底板；
    #   ② 或追加后**显式**触发布局重算（MarkLayoutForRebuild / ForceRebuildLayoutImmediate）。
    # 本实现不允许任何"直接写渲染字段"的路径 —— 那正是宽度漏算的根源。
    if ($Patch -match '\.text\s*=') { return 'patch-must-not-write-the-rendered-text-field' }
    if ($Patch -match 'LayoutRebuilder|ForceRebuildLayoutImmediate|MarkLayoutForRebuild') { return 'patch-must-not-need-a-manual-layout-rebuild' }
    if ($Patch -match 'sizeDelta|preferredWidth|RectTransform') { return 'patch-must-not-touch-rect-sizes' }
    if ($Engine -match 'MarkerIndex') { return 'no-marker-surgery-must-remain' }
    # 出处与实测根因必须在补丁里写清楚（防"以后有人把它改回 Postfix"）
    if ($PatchRaw -notmatch 'ContentSizeFitter') { return 'patch-must-record-the-measured-root-cause' }
    if ($PatchRaw -notmatch 'bgDelta') { return 'patch-must-record-the-measured-evidence' }
    if ($PatchRaw -notmatch 'prefText') { return 'patch-must-record-the-measured-preference-width' }
    if ($PatchRaw -notmatch '_old_text') { return 'patch-must-explain-why-idempotency-is-free' }

    # ═══ 7) 会话开关 + 规则文档在册 ═══
    # 2026-12-08: the switch is no longer a `const/field = true`; it is a read/write property
    # that delegates to UnrestConfig.GdpNameplateEnabled (NML advanced settings write that field).
    # A name-only match would let the old bug back in (settings page off, nameplate still drawn),
    # so every link of the chain is asserted: a closable entry exists, getter reads the field,
    # setter writes it back, the field is really declared and defaults to on, and SuffixFor
    # still short-circuits on it.
    if ($Engine -notmatch 'public static bool Enabled\s*\{') { return 'kill-switch-missing' }
    if ($Engine -notmatch 'if \(c != null\) return c\.GdpNameplateEnabled;') { return 'kill-switch-must-read-the-nml-field' }
    if ($Engine -notmatch 'if \(c != null\) c\.GdpNameplateEnabled = value;') { return 'kill-switch-setter-must-write-the-nml-field' }
    if ($script:UnrestRaw -notmatch 'public bool GdpNameplateEnabled = true;') { return 'kill-switch-field-must-exist-and-default-on' }
    if ($Engine -notmatch '(?s)if \(!Enabled\) return null;') { return 'suffix-must-honor-the-kill-switch' }
    if ($Docs -notmatch 'PatchNameplateGdp') { return 'docs-must-document-the-patch' }
    if ($Docs -notmatch 'com\.classicaleconomics\.nameplategdp') { return 'docs-must-record-the-harmony-id' }
    if ($Docs -notmatch 'Zones\.showMapNames\(\)') { return 'docs-must-record-the-visibility-condition' }

    # ═══ 8) 每帧零分配：数字格式化不许走 ToString("N0") 这类每次分配的重载 ═══
    if ($Engine -notmatch '(?s)internal static string Format\(long pValue\)') { return 'formatter-must-exist' }
    if ($Engine -match 'ToString\("N0"') { return 'formatter-must-not-allocate-via-N0' }

    # ═══ 9) 环境：本地编译必须与游戏内 NML 同源（Publicized），且可回退告警 ═══
    if ($BuildPs1 -notmatch 'Assembly-CSharp-Publicized\.dll') { return 'build-must-reference-the-publicized-assembly' }
    if ($BuildPs1 -notmatch 'PUBLICIZED_FALLBACK') { return 'build-must-report-when-publicized-is-missing' }
    if ($BuildPs1 -notmatch 'PUBLICIZED_OK') { return 'build-must-report-publicized-ok' }

    # ═══ 10) 性能审计必须认得本功能（既有清单不许被动过）═══
    if ($AuditPs1 -notmatch 'NameplateText') { return 'perf-audit-must-cover-the-nameplate-path' }

    return ''
}

$script:EngineRaw = $engine
$script:EngineRawText = $engine
$script:LocaleMap = $localeMap
$script:PatchRaw = $patch
$script:PatchRawText = $patch
# SuffixFor 末尾那个"绝不抛出"的 catch 的识别式：行锚 + **只许空格/制表符**收尾。
# 不能用 \s*：「\s」含换行，会把后面所有行一起吃进匹配（曾因此让变异测不出红）。
$script:NeverThrowPattern = '(?m)^([ \t]*)catch \(Exception\) \{ return null; \}([ \t]*)$'
$script:InstallerRaw = $installer
$script:CollectRaw = $collect
$script:WorkerRaw = $worker
$script:CityDataRaw = $cityData
$script:EconomyRaw = $economy
$script:DocsRaw = $docs
$script:BuildRaw = $buildPs1
$script:AuditRaw = $auditPs1
$script:UnrestRaw = $unrestCfg

$v = Get-Violation (Strip-Comments $engine) (Strip-Comments $patch) (Strip-Comments $installer) `
                   (Strip-Comments $collect) (Strip-Comments $worker) (Strip-Comments $cityData) `
                   (Strip-Comments $economy) (Strip-Comments $docs) (Strip-Comments $buildPs1) (Strip-Comments $auditPs1) $patch $localeMap $engine
if ($v -ne '') { Write-Host "NAMEPLATE_GDP_RED: $v"; exit 1 }
Write-Host 'NAMEPLATE_GDP_GREEN: 四条显示条件齐备（名牌不显示⇒不显示；国家模式⇒国家 GDP；城市模式⇒城市 GDP；其它模式/无数据⇒不显示）+ 取值复用既有口径（KingdomStats / CityEconomy，同一 money+loot 和式）+ setText 前缀（宽度自适应，零渲染字段写入）+ 标签与整段格式全部来自六语 locale 键（代码无 "GDP" 字面量、按语言缓存零每帧查询）+ 异常不炸 + 已登记 + 规则文档在册 + 本地编译同源 Publicized'

# ── 变异自证：每一条都必须变红 ──
# 设计：Get-Violation 只吃**一个**源码哈希表（键 = 字段名），变异 = 复制一份哈希表再替换被变异的那一项。
# 这样"传错参数"这类自伤不可能发生（早先按位置传 11 个参数时踩过 ParameterAlreadyBound）。
$script:MutationCount = 0

function New-Sources {
    param([string]$E, [string]$P, [string]$I, [string]$C, [string]$W, [string]$D,
          [string]$Y, [string]$Doc, [string]$B, [string]$A, [hashtable]$Loc, [string]$ER)
    $h = @{
        Engine = $script:EngineRaw; Patch = $script:PatchRaw; Installer = $script:InstallerRaw
        Collect = $script:CollectRaw; Worker = $script:WorkerRaw; D = $script:CityDataRaw
        Economy = $script:EconomyRaw; Docs = $script:DocsRaw; Build = $script:BuildRaw; Audit = $script:AuditRaw
        Loc = $script:LocaleMap; ER = $script:EngineRawText
    }
    if ($PSBoundParameters.ContainsKey('E')) { $h.Engine = $E }
    if ($PSBoundParameters.ContainsKey('P')) { $h.Patch = $P }
    if ($PSBoundParameters.ContainsKey('I')) { $h.Installer = $I }
    if ($PSBoundParameters.ContainsKey('C')) { $h.Collect = $C }
    if ($PSBoundParameters.ContainsKey('W')) { $h.Worker = $W }
    if ($PSBoundParameters.ContainsKey('D')) { $h.D = $D }
    if ($PSBoundParameters.ContainsKey('Y')) { $h.Economy = $Y }
    if ($PSBoundParameters.ContainsKey('Doc')) { $h.Docs = $Doc }
    if ($PSBoundParameters.ContainsKey('B')) { $h.Build = $B }
    if ($PSBoundParameters.ContainsKey('A')) { $h.Audit = $A }
    if ($PSBoundParameters.ContainsKey('Loc')) { $h.Loc = $Loc }
    if ($PSBoundParameters.ContainsKey('ER')) { $h.ER = $ER }
    return $h
}

function Test-Mutation {
    param([string]$Name, [hashtable]$Sources)
    $p2 = $Sources.Patch
    if ($null -eq $p2) { $p2 = $script:PatchRaw }
    $vv = Get-Violation (Strip-Comments $Sources.Engine) (Strip-Comments $p2) (Strip-Comments $Sources.Installer) `
                        (Strip-Comments $Sources.Collect) (Strip-Comments $Sources.Worker) (Strip-Comments $Sources.D) `
                        (Strip-Comments $Sources.Economy) (Strip-Comments $Sources.Docs) (Strip-Comments $Sources.Build) `
                        (Strip-Comments $Sources.Audit) $p2 $Sources.Loc $Sources.ER
    if ($vv -eq '') {
        Write-Host "NAMEPLATE_GDP_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $vv"
}

# ① 名牌不显示时漏出 GDP（把可见性判据弄假）
Test-Mutation 'visibility-ignored' (New-Sources -E ($engine -replace 'if \(!NamesVisible\(\)\) return null;', ''))
#     NamesVisible 的 catch 必须独占一行（用行锚点，避免匹配到 SuffixFor 末尾那个 catch）
Test-Mutation 'visibility-fails-open' (New-Sources -E ($engine -replace '(?m)^(\s*)catch \(Exception\) \{ return false; \}', '$1catch (Exception) { return true; }'))
#     可见性判定被挪到取值**之后**（顺序反了 ⇒ 模式判定与取值都会在名牌关闭时先跑）
Test-Mutation 'gdp-read-before-visibility' (New-Sources -E ($engine `
    -replace 'if \(!NamesVisible\(\)\) return null;                // 条件①：名牌不显示 ⇒ 不显示 GDP\r?\n', '' `
    -replace '(?m)^(\s*)catch \(Exception\) \{ return null; \}(\s*)$', "if (!NamesVisible()) return null;`r`n                `$1catch (Exception) { return null; }`$2" ))
# ② 国家模式不再要求"国家模式"（城市模式也会冒出国家 GDP）
Test-Mutation 'kingdom-mode-gate-dropped' (New-Sources -E ($engine -replace 'if \(!IsKingdomMode\(\)\) return null;', ''))
# ③ 城市模式不再要求"城市模式"
Test-Mutation 'city-mode-gate-dropped' (New-Sources -E ($engine -replace 'if \(!IsCityMode\(\)\) return null;', ''))
# ④ 模式判定漂移：None 不再当 City（原版名牌会出现而 GDP 不出现，行为与原版不一致）
Test-Mutation 'none-not-treated-as-city' (New-Sources -E ($engine -replace 'if \(mode\.isNone\(\)\) mode = MetaType\.City;', ''))
Test-Mutation 'current-mode-fails-open' (New-Sources -E ($engine -replace '(?m)^(\s*)catch \(Exception\) \{ return MetaType\.None; \}', '$1catch (Exception) { return MetaType.Kingdom; }'))
# 模式缓存被拆掉（每帧路径上几百块名牌各查一遍 → 性能契约）
Test-Mutation 'mode-cache-removed' (New-Sources -E ($engine -replace 'if \(frame == _modeFrame\) return _modeCache;', ''))
# 分支选择退化：城市不再被识别 / 其它元类型被当成国家
Test-Mutation 'subject-branch-drops-city' (New-Sources -E ($engine -replace 'var c = pSubject as City;', 'City c = null;'))
Test-Mutation 'subject-branch-treats-others-as-kingdom' (New-Sources -E ($engine -replace 'return null;    // 文化/宗教', 'return SuffixFor(pSubject as Kingdom, null, true); // 文化/宗教'))# ⑤ 显示 0（误导性数字回来了）
Test-Mutation 'kingdom-shows-zero' (New-Sources -E ($engine -replace 'if \(gdpK <= 0L\) return null;', ''))
Test-Mutation 'city-shows-zero' (New-Sources -E ($engine -replace 'if \(gdpC <= 0L\) return null;', ''))
# ⑥ 取值口径被换掉（新造口径 / 取错数据源）
Test-Mutation 'kingdom-gdp-wrong-source' (New-Sources -E ($engine -replace 'EconomyEngine\.KingdomStats\.TryGetValue\(pKingdom\.data\.id', 'EconomyEngine.KingdomStats.TryGetValue(0L'))
Test-Mutation 'city-gdp-wrong-source' (New-Sources -E ($engine -replace 'Data\.CityEconomy\.Of\(pCity\)\.CityGdp', '0L'))
Test-Mutation 'city-sum-wrong-term' (New-Sources -W ($worker -replace 'cityAcc\[r\.CityId\] = prevCity \+ \(long\)w;', 'cityAcc[r.CityId] = prevCity + 1L;'))
Test-Mutation 'collector-drops-city-id' (New-Sources -C ($collect -replace 'AddActor\(wealth, kid, cid, jobCode\);', 'AddActor(wealth, kid, jobCode);'))
# ⑦ 残缺采集也发布（实时刷新时显示假数字）
Test-Mutation 'incomplete-collection-published' (New-Sources -E ($engine -replace 'if \(!pComplete\) return;', ''))
Test-Mutation 'collector-never-marks-truncation' (New-Sources -C ($collect -replace '_lastCollectComplete = false;', ''))
# ⑧ 补丁侧（setText 前缀）：不追加 / 不放过 null / 写成 Postfix / 丢 ref / 未登记 / 异常外泄 / 开关失效
Test-Mutation 'setText-postfix-instead-of-prefix' (New-Sources -P ($patch -replace 'h\.Patch\(setText, prefix:', 'h.Patch(setText, postfix:'))
Test-Mutation 'prefix-loses-ref-string' (New-Sources -P ($patch -replace 'private static void SetTextPrefix\(NameplateText __instance, ref string pNewText\)', 'private static void SetTextPrefix(NameplateText __instance, string pNewText)'))
Test-Mutation 'prefix-does-not-append' (New-Sources -P ($patch -replace 'pNewText = pNewText \+ suffix;', ''))
Test-Mutation 'prefix-appends-even-when-null' (New-Sources -P ($patch -replace 'if \(suffix == null\) return;', ''))
Test-Mutation 'prefix-ignores-empty-text' (New-Sources -P ($patch -replace 'if \(string\.IsNullOrEmpty\(pNewText\)\) return;', ''))
Test-Mutation 'patch-ignores-banner-only-mode' (New-Sources -P ($patch -replace 'if \(__instance\.is_mini\) return;', ''))
Test-Mutation 'prefix-asks-wrong-source' (New-Sources -P ($patch -replace 'NameplateGdp\.SuffixForSubject\(__instance\.nano_object\)', '""'))
Test-Mutation 'patch-not-registered' (New-Sources -I ($installer -replace 'Patches\.PatchNameplateGdp\.TryInstall\(\)', ''))
Test-Mutation 'patch-suffix-throws' (New-Sources -E ($engine -replace $script:NeverThrowPattern, '${1}catch (Exception) { throw; }'))
Test-Mutation 'kill-switch-ignored' (New-Sources -E ($engine -replace 'if \(!Enabled\) return null;', ''))
# 2026-12-08: the switch must stay tied to the NML field; freezing it on (or a dead setter)
# is exactly the regression the delegation was introduced to prevent.
Test-Mutation 'kill-switch-ignores-nml-field' (New-Sources -E ($engine -replace 'if \(c != null\) return c\.GdpNameplateEnabled;', 'if (c != null) return true;'))
Test-Mutation 'kill-switch-setter-is-noop' (New-Sources -E ($engine -replace 'if \(c != null\) c\.GdpNameplateEnabled = value;', 'if (c != null) { }'))

# ⑧b 【任务2 宽度契约】变异：任何"回去写渲染字段 / 手工重排 / 手改尺寸"的做法都必须变红
Test-Mutation 'patch-writes-rendered-text'      (New-Sources -P ($patch -replace 'pNewText = pNewText \+ suffix;', 'pNewText = pNewText + suffix; var t = __instance.GetComponentInChildren<UnityEngine.UI.Text>(); t.text = pNewText;'))
Test-Mutation 'patch-force-rebuilds-layout'     (New-Sources -P ($patch -replace 'pNewText = pNewText \+ suffix;', 'pNewText = pNewText + suffix; UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(__instance.transform as RectTransform);'))
Test-Mutation 'patch-touches-rect-size'         (New-Sources -P ($patch -replace 'pNewText = pNewText \+ suffix;', 'pNewText = pNewText + suffix; var r = __instance.transform as RectTransform; r.sizeDelta = new UnityEngine.Vector2(r.sizeDelta.x + 50f, r.sizeDelta.y);'))
Test-Mutation 'marker-surgery-comes-back'       (New-Sources -E ($engine + "`n        internal static int MarkerIndex(string p) { return -1; }"))
Test-Mutation 'root-cause-undocumented'         (New-Sources -P ($patch -replace 'ContentSizeFitter', 'CSF'))

# ⑧c 【六语本地化】变异：硬编码标签 / 照抄英文到俄德 / 模板缺占位符 / 语言包缺键 / 去掉查表缓存
$locNoCache = @{}
foreach ($k2 in $localeMap.Keys) { $locNoCache[$k2] = $localeMap[$k2] }
Test-Mutation 'label-hardcoded' (New-Sources -E ($engine -replace 'Services\.LocalizationService\.Get\("nameplate_gdp"\)', '"GDP"'))
Test-Mutation 'format-hardcoded' (New-Sources -E ($engine -replace 'Services\.LocalizationService\.Get\("nameplate_gdp_fmt"\)', '" | {0} {1}"'))
Test-Mutation 'locale-lookup-not-cached' (New-Sources -E ($engine -replace 'if \(lang == _locLang\) return;', ''))
Test-Mutation 'per-frame-string-format' (New-Sources -E ($engine -replace '_locPrefix \+ _locLabel \+ _locMid \+ Format\(pValue\) \+ _locTail', 'string.Format(Services.LocalizationService.Get("nameplate_gdp_fmt"), _locLabel, Format(pValue))'))
# 俄语/德语照抄英文（"GDP"）
$locRuCopy = @{}
foreach ($k2 in $localeMap.Keys) { $locRuCopy[$k2] = $localeMap[$k2] }
$locRuCopy['ru.json'] = ($localeMap['ru.json'] | ConvertTo-Json -Depth 3 | ConvertFrom-Json)
$locRuCopy['ru.json'].nameplate_gdp = 'GDP'
Test-Mutation 'ru-label-copied-from-en' (New-Sources -Loc $locRuCopy)
$locDeCopy = @{}
foreach ($k2 in $localeMap.Keys) { $locDeCopy[$k2] = $localeMap[$k2] }
$locDeCopy['de.json'] = ($localeMap['de.json'] | ConvertTo-Json -Depth 3 | ConvertFrom-Json)
$locDeCopy['de.json'].nameplate_gdp = 'GDP'
Test-Mutation 'de-label-copied-from-en' (New-Sources -Loc $locDeCopy)
# 模板缺 {1}（代码切分会失败 → 维度契约被破坏）
$locFmtBroken = @{}
foreach ($k2 in $localeMap.Keys) { $locFmtBroken[$k2] = $localeMap[$k2] }
$locFmtBroken['ja.json'] = ($localeMap['ja.json'] | ConvertTo-Json -Depth 3 | ConvertFrom-Json)
$locFmtBroken['ja.json'].nameplate_gdp_fmt = ' | {0}'
Test-Mutation 'locale-format-loses-value-slot' (New-Sources -Loc $locFmtBroken)
# 某个语言包缺 format 键
$locMissing = @{}
foreach ($k2 in $localeMap.Keys) { $locMissing[$k2] = $localeMap[$k2] }
$locMissing['zh_tw.json'] = ($localeMap['zh_tw.json'] | ConvertTo-Json -Depth 3 | ConvertFrom-Json)
$locMissing['zh_tw.json'].PSObject.Properties.Remove('nameplate_gdp_fmt')
Test-Mutation 'locale-missing-format-key' (New-Sources -Loc $locMissing)

# ⑨ 每帧分配回归（N0 格式化）
Test-Mutation 'formatter-allocates' (New-Sources -E ($engine -replace 'return pValue\.ToString\(System\.Globalization\.CultureInfo\.InvariantCulture\);', 'return pValue.ToString("N0");'))
# ⑩ 文档 / 环境
Test-Mutation 'docs-drop-the-patch' (New-Sources -Doc ($docs -replace 'PatchNameplateGdp', 'X'))
Test-Mutation 'build-loses-publicized' (New-Sources -B ($buildPs1 -replace 'Assembly-CSharp-Publicized\.dll', 'Assembly-CSharp.dll'))
Test-Mutation 'audit-loses-nameplate-coverage' (New-Sources -A ($auditPs1 -replace 'NameplateText', 'X'))

Write-Host ("NAMEPLATE_GDP_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
