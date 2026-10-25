param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 门禁：事件流窗口的**报纸版式**（用户 2026-10-26 拍板「一版」）
#
# 为什么需要它：这是纯视觉改造，**坏掉时不会报错**——只会静默退化成"一列灰字"或者
# "每条都配错画"（族别映射错一位，玩家看到的就是"婚宴配战场插画"这类荒谬组合）。
# 只有源码断言 + 变异能拦住。
#
# 本门禁锁 9 件事：
#   1. 刊头（居中大标题键）+ 双横线；副标题键；头条区；简讯区；
#   2. **六族映射齐全**：military / disaster / court / diplomacy / civil / finance
#      各自的插图、图标、小标签三张表都在；
#   3. 插图路径必须是游戏自带插画 `ui/illustrations/art_*`（不许自造路径、不许拷第三方素材）；
#   4. 取不到图必须 fail-soft（`== null` 就跳过，不 throw、不留白框）；
#   5. 纸底 `UIArt.Get("paper_9slice")`（与 EventChoiceWindow 同一素材同一条路径）；
#   6. 颜色纪律：墨色只有 Ink / FadedInk / PaperLight 三个常量，本文件不许出现第 4 个
#      `new Color(...)` 字面量（变异：加一个硬编码黑 ⇒ 红）；
#   7. 既有功能一条都不许丢：四个筛选 chip、按年折叠、事件色带、空状态文案、
#      RefreshAllTexts、侧栏映射、OnWorldUnavailable；
#   8. 六语 10 个键齐全；
#   9. 不改第三方素材、不新增程序集加载（本窗口只用游戏自带 Resources + 我们自己的 png）。
#
# 教训：改过 .ps1 之后必须跑 tools\Fix-Ps1Bom.ps1，否则中文注释会吞掉后面的断言（假绿）。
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

$win  = Read-T 'UI\EventWindow.cs'
$news = Read-T 'UI\EventNewspaper.cs'
$side = Read-T 'UI\SideBar.cs'
$choice = Read-T 'UI\EventChoiceWindow.cs'
$dec = Read-T 'Core\DecisionEvents.cs'
$cb   = Read-T 'Services\ConfigCallbacks.cs'
$langs = @{}
foreach ($lf in @('ch.json', 'zh_tw.json', 'en.json', 'ja.json', 'ru.json', 'de.json')) { $langs[$lf] = Read-T ('Locales\' + $lf) }

foreach ($pair in @(@('UI\EventWindow.cs', $win), @('UI\EventNewspaper.cs', $news),
                    @('UI\SideBar.cs', $side), @('Services\ConfigCallbacks.cs', $cb))) {
    if ([string]::IsNullOrWhiteSpace($pair[1])) { Write-Host "EVENT_PAPER_RED: missing $($pair[0])"; exit 1 }
}

# 六语必须都有的 10 个键
$RequiredKeys = @(
    'event_paper_masthead', 'event_paper_subtitle', 'event_paper_headline', 'event_paper_section',
    'event_paper_cat_military', 'event_paper_cat_disaster', 'event_paper_cat_court',
    'event_paper_cat_diplomacy', 'event_paper_cat_civil', 'event_paper_cat_finance'
)

# 六族 → 期望的插图/图标（**游戏自带**资源；路径已核对：ListWindowLibrary 的 art_path 表 + resources.assets）
$ExpectedArt = @{
    military  = 'ui/illustrations/art_armies'
    disaster  = 'ui/illustrations/art_wars'
    court     = 'ui/illustrations/art_kingdoms'
    diplomacy = 'ui/illustrations/art_alliances'
    civil     = 'ui/illustrations/art_cities'
    finance   = 'ui/illustrations/art_cities'
}
$ExpectedIcon = @{
    military  = 'ui/Icons/iconWar'
    disaster  = 'ui/Icons/iconFireSkull'
    court     = 'ui/Icons/iconCrown'
    diplomacy = 'ui/Icons/iconKingdom'
    civil     = 'ui/Icons/iconVillages'
    finance   = 'ui/Icons/iconMoney'
}

function Get-Violation {
    param([string]$Win, [string]$News, [string]$Side, [string]$Cb, [hashtable]$Langs, [string]$Choice, [string]$Dec)

    $wx = Strip-Comments $Win
    $nx = Strip-Comments $News

    # ── 1) 刊头 + 双横线 + 副标题 ──
    if ($nx -notmatch 'UIHelpers\.L\("event_paper_masthead"\)') { return 'masthead-key-missing' }
    if ($nx -notmatch 'AddMasthead\(') { return 'masthead-builder-missing' }
    if ($nx -notmatch 'txt\.alignment = TextAnchor\.MiddleCenter') { return 'masthead-must-be-centred' }
    if ($nx -notmatch 'AddRule\(2f, Ink\);') { return 'masthead-thick-rule-missing' }
    if ($nx -notmatch 'AddRule\(1f, FadedInk\);') { return 'masthead-thin-rule-missing' }
    if ($nx -notmatch 'UIHelpers\.Lf\("event_paper_subtitle"') { return 'subtitle-key-missing' }

    # ── 2) 头条区（插图 + 大标题 + 正文）+ 简讯区 ──
    if ($nx -notmatch 'private void AddHeadline\(') { return 'headline-section-missing' }
    if ($nx -notmatch 'UIHelpers\.L\("event_paper_headline"\)') { return 'headline-placeholder-key-missing' }
    if ($nx -notmatch 'ArtWidth = 150f') { return 'headline-art-width-must-be-150' }
    if ($nx -notmatch 'ArtHeight = 60f') { return 'headline-art-height-must-be-60' }
    if ($nx -notmatch 'UIHelpers\.L\("event_paper_section"\)') { return 'brief-section-key-missing' }
    if ($nx -notmatch 'IconSize = 24f') { return 'brief-icon-must-be-24' }

    # ── 3) 六族映射齐全 ──
    foreach ($fam in @('military', 'disaster', 'court', 'diplomacy', 'civil', 'finance')) {
        if ($nx -notmatch ('return "' + $fam + '";')) { return ("family-typing-missing:" + $fam) }
        if ($nx -notmatch ('case "' + $fam + '":')) { return ("family-table-missing:" + $fam) }
    }
    foreach ($pair in $ExpectedArt.GetEnumerator()) {
        if ($nx -notmatch [regex]::Escape('"' + $pair.Value + '"')) { return ("family-art-missing:" + $pair.Key) }
    }
    foreach ($pair in $ExpectedIcon.GetEnumerator()) {
        if ($nx -notmatch [regex]::Escape('"' + $pair.Value + '"')) { return ("family-icon-missing:" + $pair.Key) }
    }

    # ── 4) 插图只用游戏自带插画；图标只用 ui/Icons ──
    $artLits = [regex]::Matches($nx, '"(ui/[^"]*)"') | ForEach-Object { $_.Groups[1].Value }
    foreach ($a in $artLits) {
        if ($a -like 'ui/illustrations/*') {
            if ($a -notlike 'ui/illustrations/art_*') { return ("art-path-must-be-a-vanilla-illustration:" + $a) }
        } elseif ($a -like 'ui/*') {
            if ($a -notlike 'ui/Icons/*') { return ("sprite-path-must-be-vanilla-resource:" + $a) }
        }
    }
    if ($nx -match 'Assets/|\.png"') { return 'must-not-copy-third-party-assets' }

    # ── 5) fail-soft：取不到图只画字 ──
    if ($nx -notmatch 'if \(s == null\) return null;') { return 'missing-sprite-must-degrade-to-text' }
    if ($nx -match 'throw ') { return 'newspaper-must-not-throw' }

    # ── 6) 纸底 + 墨色纪律 ──
    if ($wx -notmatch 'CustomPanelSprite => UIArt\.Get\("paper_9slice"\)') { return 'paper-panel-sprite-missing' }
    if ($wx -notmatch 'protected override bool UseVanillaSkin => false;') { return 'paper-panel-must-drop-the-vanilla-skin' }
    if ($nx -notmatch 'private static readonly Color Ink = new Color\(0\.188f, 0\.176f, 0\.157f\);') { return 'ink-colour-must-be-302D28' }
    if ($nx -notmatch 'private static readonly Color FadedInk = new Color\(0\.357f, 0\.329f, 0\.282f\);') { return 'faded-ink-must-be-5B5448' }
    if ($nx -notmatch 'private static readonly Color PaperLight = new Color\(0\.910f, 0\.835f, 0\.678f\);') { return 'paper-light-must-be-E8D5AD' }
    $colorLits = ([regex]::Matches($nx, 'new Color\(')).Count
    if ($colorLits -ne 3) { return ("newspaper-may-only-declare-3-colour-literals (found $colorLits)") }

    # ── 7) 既有功能未丢 ──
    if ($nx -notmatch 'for \(int f = 0; f < FilterKeys\.Length; f\+\+\)') { return 'filter-chips-dropped' }
    if ($wx -notmatch '"events_filter_all", "events_filter_decision", "events_filter_politics", "events_filter_economy"') { return 'four-filter-keys-dropped' }
    if ($nx -notmatch 'UIHelpers\.Lf\("events_fold_year"') { return 'year-folding-dropped' }
    if ($wx -notmatch 'private readonly HashSet<int> _expandedYears') { return 'expand-state-dropped' }
    if ($nx -notmatch 'DefaultExpandedYears = 3') { return 'default-expanded-years-dropped' }
    if ($nx -notmatch 'strip\.GetComponent<Image>\(\)\.color = EventColor\(e\.TypeKey\);') { return 'event-colour-strip-dropped' }
    if ($nx -notmatch 'sle\.preferredWidth = 2;') { return 'colour-strip-width-dropped' }
    if ($nx -notmatch 'UIHelpers\.L\("events_none"\)') { return 'empty-state-text-dropped' }
    if ($wx -notmatch 'public override void RefreshAllTexts\(\)') { return 'refresh-all-texts-dropped' }
    if ($wx -notmatch 'public override void OnWorldUnavailable\(\)') { return 'world-exit-release-dropped' }
    if ($wx -notmatch '_expandedYears\.Clear\(\);') { return 'world-exit-must-clear-expanded-years' }

    # ── 8) 侧栏映射 + 切语言刷新接线 ──
    if ($Side -notmatch 'if \(pWindow is EventWindow\) return SideBarPanel\.Events;') { return 'sidebar-close-mapping-dropped' }
    if ($Side -notmatch 'case SideBarPanel\.Events: return EventWindow\.Instance;') { return 'sidebar-window-mapping-dropped' }
    if ($Cb -notmatch 'EventWindow\.Instance\?\.RefreshAllTexts\(\)') { return 'language-change-refresh-dropped' }

    # ── 9) 六语键齐全 ──
    foreach ($lf in $Langs.Keys) {
        $body = $Langs[$lf]
        if ([string]::IsNullOrWhiteSpace($body)) { return ("locale-missing:" + $lf) }
        foreach ($k in $RequiredKeys) {
            if ($body -notmatch ('"' + [regex]::Escape($k) + '"\s*:')) { return ("locale-event-paper-missing:$lf/$k") }
        }
    }

    # 【2026-10-26 用户要求「在抉择事件里加图」】族别插图要与事件流同源，拿不到就不画
    if ($News -notmatch 'internal static Sprite ArtSpriteForFamily\(string pFamily\)') { return 'art-entry-must-be-exposed-for-the-choice-window' }
    if ($News -notmatch 'return TrySprite\(ArtOf\(pFamily\)\);') { return 'art-entry-must-reuse-the-single-family-table' }
    if ($Choice -notmatch 'AddArtStrip\(def\.family, s\);') { return 'choice-window-must-add-the-art-strip' }
    if ($Choice -notmatch 'EventWindow\.ArtSpriteForFamily\(pFamily\)') { return 'choice-art-must-come-from-the-shared-table' }
    if ($Choice -notmatch 'if \(sp == null\) return;') { return 'choice-art-must-degrade-when-missing' }
    # 【2026-10-26 实机修】中文文案用 {kingdom_b}，只替换 {king}/{kingdom} 会让玩家看到占位符原文
    if ($Dec -notmatch '\{kingdom_b\}') { return 'placeholder-kingdom-b-must-be-substituted' }
    if ($Dec -notmatch 'OtherKingdomName\(') { return 'placeholder-kingdom-b-needs-a-deterministic-picker' }
    return ''
}

$v = Get-Violation $win $news $side $cb $langs $choice $dec
if ($v -ne '') { Write-Host "EVENT_PAPER_RED: $v"; exit 1 }

Write-Host 'EVENT_PAPER_GREEN: 刊头（居中 + 双横线）+ 副标题 + 头条（插图 150×60 + 大标题 + 淡墨正文）+ 简讯（24px 族图标）+ 六族映射齐全（military/disaster/court/diplomacy/civil/finance × 插图/图标/小标签）+ 只用游戏自带 ui/illustrations/art_* 与 ui/Icons/* + 取不到图 fail-soft（不 throw）+ 纸底 paper_9slice + 墨色只有 Ink/FadedInk/PaperLight 三个常量 + 既有功能全留（四 chips / 按年折叠 / 事件色带 / 空状态 / RefreshAllTexts / 侧栏映射 / 世界退出释放）+ 六语 10 键'

# ───────────────────────────── 变异自证 ─────────────────────────────
$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$Win2, [string]$News2, [string]$Side2, [string]$Cb2, [hashtable]$Langs2 = $null, [string]$Choice2 = $null, [string]$Dec2 = $null)
    if ([string]::IsNullOrEmpty($Win2)) { $Win2 = $win }
    if ([string]::IsNullOrEmpty($News2)) { $News2 = $news }
    if ([string]::IsNullOrEmpty($Side2)) { $Side2 = $side }
    if ([string]::IsNullOrEmpty($Cb2)) { $Cb2 = $cb }
    if ($null -eq $Langs2) { $Langs2 = $langs }
    if ([string]::IsNullOrEmpty($Choice2)) { $Choice2 = $choice }
    if ([string]::IsNullOrEmpty($Dec2)) { $Dec2 = $dec }
    $vv = Get-Violation $Win2 $News2 $Side2 $Cb2 $Langs2 $Choice2 $Dec2
    if ($vv -eq '') {
        Write-Host "EVENT_PAPER_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $vv"
}

$nl = [string][char]10
$langsNoKey = @{}
foreach ($lf in $langs.Keys) { $langsNoKey[$lf] = ($langs[$lf] -replace '"event_paper_section"\s*:[^\r\n]*', '') }

# 刊头 / 标题区 / 简讯区
Test-Mutation -Name 'masthead-key-dropped' -News2 ($news.Replace('UIHelpers.L("event_paper_masthead")', 'UIHelpers.L("event_paper_title")'))
Test-Mutation -Name 'masthead-not-centred' -News2 ($news.Replace('txt.alignment = TextAnchor.MiddleCenter;', 'txt.alignment = TextAnchor.UpperLeft;'))
Test-Mutation -Name 'double-rule-dropped' -News2 ($news.Replace('AddRule(2f, Ink);', 'AddRule(0f, Ink);'))
Test-Mutation -Name 'subtitle-key-dropped' -News2 ($news.Replace('UIHelpers.Lf("event_paper_subtitle"', 'UIHelpers.Lf("event_paper_sub"'))
Test-Mutation -Name 'headline-section-dropped' -News2 ($news.Replace('private void AddHeadline(', 'private void AddHeadlineGone('))
Test-Mutation -Name 'headline-placeholder-dropped' -News2 ($news.Replace('UIHelpers.L("event_paper_headline")', 'UIHelpers.L("events_none")'))
Test-Mutation -Name 'art-size-changed' -News2 ($news.Replace('ArtWidth = 150f', 'ArtWidth = 120f'))
Test-Mutation -Name 'brief-icon-size-changed' -News2 ($news.Replace('IconSize = 24f', 'IconSize = 12f'))
Test-Mutation -Name 'brief-section-dropped' -News2 ($news.Replace('UIHelpers.L("event_paper_section")', 'UIHelpers.L("events_year_hdr")'))

# 六族映射
Test-Mutation -Name 'family-typing-lost' -News2 ($news.Replace('return "finance";', 'return "fiscal";'))
Test-Mutation -Name 'family-table-lost' -News2 ($news.Replace('case "disaster":', 'case "disasters":'))
Test-Mutation -Name 'art-path-self-invented' -News2 ($news.Replace('ArtMilitary  = "ui/illustrations/art_armies"', 'ArtMilitary  = "ui/sprites/armies"'))
Test-Mutation -Name 'icon-path-self-invented' -News2 ($news.Replace('IcoFinance   = "ui/Icons/iconMoney"', 'IcoFinance   = "ui/Icons/iconCoins"'))
Test-Mutation -Name 'art-path-faked-as-png' -News2 ($news.Replace('ArtCivil     = "ui/illustrations/art_cities"', 'ArtCivil     = "Assets/art_cities.png"'))

# fail-soft / 纸底 / 墨色
Test-Mutation -Name 'missing-sprite-not-degraded' -News2 ($news.Replace('if (s == null) return null;', 'if (s == null) { }'))
Test-Mutation -Name 'newspaper-throws' -News2 ($news + $nl + '        private static void Bad() { throw new System.Exception("x"); }')
Test-Mutation -Name 'paper-panel-sprite-dropped' -Win2 ($win.Replace('CustomPanelSprite => UIArt.Get("paper_9slice")', 'CustomPanelSprite => null'))
Test-Mutation -Name 'vanilla-skin-restored' -Win2 ($win.Replace('protected override bool UseVanillaSkin => false;', 'protected override bool UseVanillaSkin => true;'))
Test-Mutation -Name 'ink-colour-hardcoded' -News2 ($news + $nl + '        private static readonly Color Bad = new Color(0f, 0f, 0f);')
Test-Mutation -Name 'ink-value-drifted' -News2 ($news.Replace('Color Ink = new Color(0.188f, 0.176f, 0.157f);', 'Color Ink = new Color(0.1f, 0.1f, 0.1f);'))

# 既有功能
Test-Mutation -Name 'filter-chips-dropped' -News2 ($news.Replace('for (int f = 0; f < FilterKeys.Length; f++)', 'for (int f = 1; f < 1; f++)'))
Test-Mutation -Name 'four-filter-keys-dropped' -Win2 ($win.Replace('"events_filter_all", "events_filter_decision", "events_filter_politics", "events_filter_economy"', '"events_filter_all"'))
Test-Mutation -Name 'year-folding-dropped' -News2 ($news.Replace('UIHelpers.Lf("events_fold_year"', 'UIHelpers.Lf("events_year_hdr"'))
Test-Mutation -Name 'default-expanded-years-dropped' -News2 ($news.Replace('DefaultExpandedYears = 3', 'DefaultExpandedYears = 99'))
Test-Mutation -Name 'colour-strip-dropped' -News2 ($news.Replace('strip.GetComponent<Image>().color = EventColor(e.TypeKey);', 'strip.GetComponent<Image>().color = Ink;'))
Test-Mutation -Name 'empty-state-dropped' -News2 ($news.Replace('UIHelpers.L("events_none")', 'UIHelpers.L("event_paper_section")'))
Test-Mutation -Name 'refresh-all-texts-dropped' -Win2 ($win.Replace('public override void RefreshAllTexts()', 'public void RefreshAllTextsGone()'))
Test-Mutation -Name 'world-exit-release-dropped' -Win2 ($win.Replace('_expandedYears.Clear();', ''))
Test-Mutation -Name 'sidebar-mapping-dropped' -Side2 ($side.Replace('if (pWindow is EventWindow) return SideBarPanel.Events;', ''))
Test-Mutation -Name 'language-refresh-dropped' -Cb2 ($cb.Replace('EventWindow.Instance?.RefreshAllTexts()', ''))
Test-Mutation -Name 'locale-key-dropped' -Langs2 $langsNoKey

Test-Mutation -Name 'art-entry-dropped' -News2 ($news.Replace('internal static Sprite ArtSpriteForFamily(string pFamily)', 'internal static Sprite ArtSpriteForFamilyX(string pFamily)'))
Test-Mutation -Name 'choice-art-dropped' -Choice2 ($choice.Replace('AddArtStrip(def.family, s);', 
''
))
Test-Mutation -Name 'choice-art-bypasses-the-table' -Choice2 ($choice.Replace('EventWindow.ArtSpriteForFamily(pFamily)', 'null'))
Test-Mutation -Name 'choice-art-not-fail-soft' -Choice2 ($choice.Replace('if (sp == null) return;', 
''
))
Test-Mutation -Name 'placeholder-kingdom-b-dropped' -Dec2 ($dec.Replace('{kingdom_b}', 
''
))
Test-Mutation -Name 'placeholder-picker-dropped' -Dec2 ($dec.Replace('OtherKingdomName(', 'OtherKingdomNameX('))
Write-Host ("EVENT_PAPER_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
