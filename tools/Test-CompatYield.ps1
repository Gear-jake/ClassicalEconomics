param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 门禁：兼容让位收尾 —— G 富豪榜口径说明 + H 残留经济写入审计
#
# 独立于 tools/Test-CompatMode.ps1（那个文件由另一条线在改城市面板市场断言），
# 本门禁只管本轮新增的两件事，**互不覆盖**：
#
#  G. 富豪榜（UI/RichListWindow.cs）在兼容模式下**只加一行口径说明**，不换数据源：
#     · 文案走六语键 `richlist_compat_note`；
#     · 闸读 `Core/DataCollector.cs` 的 `RichListCompatNoteVisible`（它内部读 `CompatMode.Active`，
#       本文件已在 Test-CompatMode 的 $AllowedActiveReaders 白名单内 ⇒ UI 不必再进白名单）；
#     · 说明行必须在副标题之后、分隔线之前（"榜单顶部"）；未开兼容时一行都不加。
#
#  H. 逐处锁住本轮新加的经济写入闸（每条一个断言，见下）。判定口径：
#     帝盒有的经济系统全部让位，只保留显示层与事件层 —— 事件/叙事保留，**真金币与资源写入不许跑**。
#
#  R. 反向断言：`Core/Compat/CompatMode.cs` 之外不得出现对第三方程序集的硬引用
#     （禁 `Assembly.Load`/`Assembly.LoadFrom`，禁 `Type.GetType("Empire…")` 这类第三方类型名）。
#     注意：`PerfCounters.cs` 的 `Type.GetType("UnityEngine.Scripting.GarbageCollector, …")`
#     是 Unity 自有类型，不算第三方 —— 所以本断言只认第三方 token，不做"凡 GetType 就红"。
#
# 教训：用编辑工具改过 .ps1 后**必须**让文件保持 UTF-8 BOM（本仓库由 tools/Fix-Ps1Bom.ps1 统一修），
# 否则 PowerShell 5.1 按 ANSI 读中文注释 ⇒ 紧跟其后的断言被吞进注释、变异静默 no-op。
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

$rich = Read-T 'UI\RichListWindow.cs'
$col = Read-T 'Core\DataCollector.cs'
$patchAnnual = Read-T 'Core\Patches\PatchAnnualEconomy.cs'
$ne = Read-T 'Core\NationEngine.cs'
$lawai = Read-T 'Core\LawAi.cs'
$era = Read-T 'Core\EraEngine.cs'
$road = Read-T 'Core\Control\RoadBuilder.cs'
$cyc = Read-T 'Core\EconomyCycleModulator.cs'
$gh = Read-T 'Core\GameHelpers.cs'
$soc = Read-T 'Core\SocialCrisisEngine.cs'
$de = Read-T 'Core\DecisionEvents.Effects.cs'
$est = Read-T 'Core\Estates\EstateClassifier.cs'
$met = Read-T 'Core\Compat\CompatMetrics.cs'

foreach ($pair in @(@('UI\RichListWindow.cs', $rich), @('Core\DataCollector.cs', $col),
                    @('Core\Patches\PatchAnnualEconomy.cs', $patchAnnual), @('Core\NationEngine.cs', $ne),
                    @('Core\LawAi.cs', $lawai), @('Core\EraEngine.cs', $era),
                    @('Core\Control\RoadBuilder.cs', $road), @('Core\EconomyCycleModulator.cs', $cyc),
                    @('Core\GameHelpers.cs', $gh), @('Core\SocialCrisisEngine.cs', $soc),
                    @('Core\DecisionEvents.Effects.cs', $de), @('Core\Estates\EstateClassifier.cs', $est),
                    @('Core\Compat\CompatMetrics.cs', $met))) {
    if ([string]::IsNullOrWhiteSpace($pair[1])) { Write-Host "COMPAT_YIELD_RED: missing-file:$($pair[0])"; exit 1 }
}

$LangFiles = @('ch.json', 'zh_tw.json', 'en.json', 'ja.json', 'ru.json', 'de.json')
$langs = @{}
foreach ($lf in $LangFiles) { $langs[$lf] = Read-T ('Locales\' + $lf) }

# 反向断言：扫描全仓 .cs（排除 evidence/bin/obj/tools），只放过 CompatMode.cs 自己
function Find-ThirdPartyAssemblyRefs([string]$SrcRoot) {
    $bad = @()
    $files = Get-ChildItem -LiteralPath $SrcRoot -Recurse -Filter *.cs -File -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -notmatch '\\(evidence|bin|obj|tools)\\' }
    foreach ($f in $files) {
        $rel = $f.FullName.Substring($SrcRoot.Length).TrimStart('\')
        if ($rel -eq 'Core\Compat\CompatMode.cs') { continue }
        $txt = Strip-Comments ([System.IO.File]::ReadAllText($f.FullName, $utf8))
        if ($txt -match 'Assembly\s*\.\s*Load') { $bad += ($rel + ': Assembly.Load') }
        if ($txt -match 'Type\s*\.\s*GetType\(\s*"(?:[^"]*)(?:Empire|empire|EMPIRE|帝盒|DiplomacyOverhaul|EarlyModernWar|EarlyMordenWar)') { $bad += ($rel + ': Type.GetType(third-party)') }
    }
    return $bad
}

function Get-Violation {
    param([string]$Rich, [string]$Col, [string]$PatchAnnual, [string]$Ne, [string]$Lawai,
          [string]$Era, [string]$Road, [string]$Cyc, [string]$Gh, [string]$Soc,
          [hashtable]$Langs, [string[]]$Illegal,
          [string]$De = $null, [string]$Est = $null, [string]$Met = $null)

    # ── G 富豪榜口径说明 ──
    if ($Rich -notmatch 'if \(DataCollector\.RichListCompatNoteVisible\)') { return 'richlist-note-must-be-gated-by-compat-flag' }
    if ($Rich -notmatch 'UIHelpers\.L\("richlist_compat_note"\)') { return 'richlist-note-must-use-locale-key' }
    if ($Rich -match 'CompatMode\s*\.\s*Active') { return 'richlist-must-consume-flag-not-read-active-directly' }
    if ($Rich -notmatch 'var entries = DataCollector\.TopRich;') { return 'richlist-must-keep-our-datasource (帝盒无等价个人财富榜，不许换源)' }
    if ($Rich -notmatch '(?s)AddLine\(UIHelpers\.Lf\("rich_subtitle".*?if \(DataCollector\.RichListCompatNoteVisible\).*?richlist_compat_note.*?AddDivider\(DividerColor\);') { return 'richlist-note-must-sit-at-top (副标题之后、分隔线之前)' }
    if ($Col -notmatch 'internal static bool RichListCompatNoteVisible \{ get \{ return CompatMode\.Active; \} \}') { return 'richlist-flag-must-read-compat-active' }
    foreach ($lf in $LangFiles) {
        $body = $Langs[$lf]
        if ([string]::IsNullOrWhiteSpace($body)) { return ('locale-missing:' + $lf) }
        if (([regex]::Matches($body, '"richlist_compat_note"\s*:\s*"[^"]+"')).Count -ne 1) { return ('locale-richlist-compat-note-bad:' + $lf) }
    }

    # ── H 逐处新加闸（每条一个断言；片段取自实际代码，改坏即红）──
    if ($PatchAnnual -notmatch 'if \(Core\.Compat\.CompatMode\.Active\) return;\s+Treasury\.AnnualEconomy\.OnYear\(\);') { return 'gate-missing: PatchAnnualEconomy.Postfix（原版年界链会让 R1/R2/R5 全套真金白银照跑）' }
    if ($Ne -notmatch 'if \(!Compat\.CompatMode\.Active\) c\.takeResource\("gold"') { return 'gate-missing: NationEngine.RunAnnual 城库扣金（金库税负）' }
    # 【Wave1 · 1-A】W1 已并入 W2：金库入账必须走唯一入口 AddTreasury（compat 闸在它内部），
    # 原先的 `if (!CompatMode.Active) _treasury += income;` 已不存在。
    if ($Ne -notmatch 'AddTreasury\(income\);') { return 'gate-missing: NationEngine.RunAnnual 金库入账必须走唯一入口 AddTreasury' }
    if ($Ne -notmatch '(?s)public static void AddTreasury\(long amount\).*?if \(Compat\.CompatMode\.Active\)') { return 'gate-missing: AddTreasury 必须自带 compat 闸（防凭空造钱）' }
    if ($Ne -notmatch 'long skim = Compat\.CompatMode\.Active \? 0L : RulerEngine\.TreasurySkim') { return 'gate-missing: NationEngine.RunAnnual 国王内帑抽成' }
    if ($Ne -notmatch 'if \(Compat\.CompatMode\.Active\) return 0L;\s+if \(target <= 0') { return 'gate-missing: NationEngine.CollectFromResidents（向国民真扣金币）' }
    if ($Ne -notmatch 'if \(Compat\.CompatMode\.Active\) return;\s+if \(amount <= 0') { return 'gate-missing: NationEngine.DistributeToPoor（给国民发真金币）' }
    if ($Lawai -notmatch 'if \(Compat\.CompatMode\.Active\) return true;\s+long got = 0;') { return 'gate-missing: LawAi.CollectAIFunds（AI 变法费：城库 takeResource + 居民扣款）' }
    if ($Era -notmatch 'if \(!Core\.Compat\.CompatMode\.Active\) \{ try \{ a\.addMoney') { return 'gate-missing: EraEngine 复兴期救济金发放' }
    if ($Road -notmatch 'if \(!Core\.Compat\.CompatMode\.Active\)\s*\{\s*if \(type == 1\) city\.addResourcesToRandomStockpile\("wood", 1\);\s*else if \(type == 7\) city\.addResourcesToRandomStockpile\("stone", 1\);') { return 'gate-missing: RoadBuilder.FellTile 伐木/采矿入城库 wood/stone' }
    if ($Cyc -notmatch 'if \(Core\.Compat\.CompatMode\.Active\) return;\s+try \{ ApplyPhasePolicies') { return 'gate-missing: EconomyCycleModulator.SetPhaseManual（侧栏手动切阶段会注币/蒸发）' }
    if ($Gh -notmatch 'if \(Core\.Compat\.CompatMode\.Active\) return 0L;\s+if \(kingdom == null \|\| kingdom\.units == null') { return 'gate-missing: GameHelpers.RedistributeWithinKingdom（覆盖 Policy/Unrest 三处调用）' }
    if ($Soc -notmatch 'NationEngine\.OnKingdomPlundered\(loserId\);\s*(?://[^\n]*\n\s*)*if \(Core\.Compat\.CompatMode\.Active\) return;') { return 'gate-missing: SocialCrisisEngine.Plunder（战损蒸发 + 劫富济贫）' }

    # ── I 三类让位（2026-10-23：事件金钱效果 / 阶层引擎 / 原版税率特质）──
    # I-a 抉择事件的金钱效果：四段「真金白银」的入口必须各自被 compatMoneyOff（CompatMode.Active 的会话值）闸住。
    #     闸的是**逐段入口** —— 事件照抽、照弹窗、玩家照决断，只跳过动钱那几段。
    if ($De -notmatch 'bool compatMoneyOff = Compat\.CompatMode\.Active;') { return 'gate-missing: DecisionEvents.Effects 需要 compatMoneyOff（CompatMode.Active 会话值）' }
    if ($De -notmatch 'if \(!compatMoneyOff && o\.treasuryGdpRatio != 0f && playerInvolved\)') { return 'gate-missing: 抉择事件·金库变动（AddTreasury 入账 / TrySpend 支出）' }
    # I-a2【2026-10-24 A2】居民征税 / 济贫发放：兼容模式**不再整段跳过**，而是改走帝盒账本（民间真钱现金）。
    #      两条分支都必须存在：兼容分支只调 CompatMetrics 的帝盒桥；else 分支一行未改（我们的老口径）。
    #      「拿不到就跳过」= 兼容分支里**不许**出现任何我们自己的扣钱调用（先断言这条，再断言桥本身在）。
    if ($De -match 'if \(compatMoneyOff\) \{ long ec(?:Tax|Given)[^\r\n]*NationEngine\.') { return 'compat-bridge-must-not-fall-back-to-our-money（帝盒账本拿不到就必须跳过，不许改扣我们的钱）' }
    if ($De -notmatch 'if \(compatMoneyOff\) \{ long ecTax = 0L; if \(Compat\.CompatMetrics\.TryCollectResidentTax\(k, o\.residentsTaxRatio, out ecTax\)\) goldMoved \+= ecTax; \}') { return 'gate-missing: 抉择事件·居民征税的帝盒桥（TryCollectResidentTax）' }
    if ($De -notmatch 'if \(compatMoneyOff\) \{ long ecGiven = 0L; if \(fund > 0L\) Compat\.CompatMetrics\.TryRelieveResidents\(k, fund, out ecGiven\); \}') { return 'gate-missing: 抉择事件·济贫发放的帝盒桥（TryRelieveResidents）' }
    if ($De -notmatch '(?s)else\s*\{\s*long target = \(long\)\(\(stats\?\.ActorCount \?\? 0\) \* \(stats\?\.AvgWealth \?\? 0f\) \* o\.residentsTaxRatio\);\s*long collected = NationEngine\.CollectFromResidents\(k, target\);\s*NationEngine\.AddTreasury\(collected\);') { return 'decision-resident-tax-our-path-must-stay-in-else（未开兼容的老口径不许被兼容桥顶掉）' }
    if ($De -notmatch '(?s)else if \(fund > 0 && NationEngine\.TrySpend\(fund\)\)\s*NationEngine\.DistributeToPoor\(k, fund, stats\);') { return 'decision-poor-relief-our-path-must-stay-in-else（未开兼容的老口径不许被兼容桥顶掉）' }
    if ($De -notmatch 'if \(Compat\.CompatMode\.Active\) return;\s+if \(k == null \|\| k\.units == null \|\| ratio == 0f\) return;') { return 'gate-missing: 抉择事件·个体财富（逐人 AddPositiveMoney / addMoney）' }
    #    反向保护：闸是逐段的，不许把「叙事 + 冷却 + 非钱效果」一起砍掉（事件层必须保留）
    if ($De -notmatch '(?s)_readyYear\[d\.id\] = year \+ System\.Math\.Max\(0, d\.cooldownYears\);.*?EventStreamService\.Record\(TypeDecision') { return 'decision-narrative-must-survive（事件仍要进冷却 + 仍要记史书事件流）' }
    # I-b 阶层引擎停跑：入口第一行直接返回（不删代码、不动数据结构，其它读取点仍读得到上次的值）
    if ($Est -notmatch 'internal static bool ClassifyAll\(\)\s*\{\s*if \(Compat\.CompatMode\.Active\) return false;') { return 'gate-missing: EstateClassifier.ClassifyAll（兼容模式应直接返回，不再算我们那 4 阶层）' }
    if ($Est -notmatch 'if \(!cfg\.EconReworkEnabled \|\| !cfg\.EstatesEnabled\) return false;') { return 'estate-classifier-mirror-guard-lost（原有 estates_enabled 门控不许被兼容闸顶掉）' }
    # I-c 原版税率特质：兼容模式下不再由我们写 tax_rate_local_low/high（政策本身仍可切换）
    if ($Ne -notmatch 'private static bool TaxTraitsWritable\(\)\s*\{\s*return !Compat\.CompatMode\.Active;') { return 'gate-missing: NationEngine.TaxTraitsWritable（兼容模式不写原版税率特质）' }
    $taxGuard = ([regex]::Matches($Ne, 'if \(!TaxTraitsWritable\(\)\) return;')).Count
    if ($taxGuard -ne 2) { return ('gate-missing: NationEngine 政策税率特质写入点（Apply/Remove 各须 1 处，实测 ' + $taxGuard + ' 处）') }
    # I-d【2026-10-24 A2】帝盒「民间账本」读写口（CompatMetrics）：只反射、只用**真钱现金**、转移失败必退款。
    #      ⚠️ 帝盒源码注释写死 `private_savings` 是「含存货估值、非现金、不凭空兑成钱」⇒ 征税的税基**必须**是
    #      `TaxableCash`，绝不能拿 `Savings()` 的估值去搬钱（见下方 savings-valuation 变异）。
    if ($Met -notmatch 'internal static bool TryCityResidentCash\(City pCity, out long pValue\)') { return 'compat-metrics-missing: 民间真钱读取口 TryCityResidentCash' }
    if ($Met -notmatch 'internal static bool TryCollectResidentTax\(Kingdom pKingdom, float pRatio, out long pCollected\)') { return 'compat-metrics-missing: 向国民征税桥 TryCollectResidentTax' }
    if ($Met -notmatch 'internal static bool TryRelieveResidents\(Kingdom pKingdom, long pAmount, out long pGiven\)') { return 'compat-metrics-missing: 济贫发放桥 TryRelieveResidents' }
    if ($Met -notmatch 'EmpireCraft\.Scripts\.GeneralSystems\.EnterpriseSystem') { return 'compat-metrics-must-resolve-EnterpriseSystem（民间现金的真钱账本）' }
    if ($Met -notmatch 'long taxable = Convert\.ToInt64\(_mEcTaxableCash\.Invoke') { return 'compat-tax-base-must-be-TaxableCash（税基必须是帝盒的可征税现金，不是估值）' }
    if ($Met -notmatch 'GetMethod\("CollectResidentTax"') { return 'compat-tax-must-use-帝盒税收管道 CollectResidentTax' }
    if ($Met -notmatch '_mAddMoney\.Invoke\(null, new object\[\] \{ pKingdom, \(int\)System\.Math\.Min\(left, int\.MaxValue\) \}\)') { return 'compat-relief-must-refund-unpaid-balance（发不出去的份额必须退回国库，不许凭空消失）' }
    if (([regex]::Matches($Met, '_mEcSavings\.Invoke')).Count -ne 1) { return 'compat-must-not-move-savings-valuation-as-cash（private_savings 是估值，只许只读一处）' }

    # ── R 反向断言：CompatMode.cs 之外不许有第三方程序集硬引用 ──
    if ($Illegal -and $Illegal.Count -gt 0) { return ('third-party-assembly-hard-ref:' + ($Illegal -join '; ')) }

    return ''
}

$illegal = Find-ThirdPartyAssemblyRefs $Root
$v = Get-Violation (Strip-Comments $rich) (Strip-Comments $col) (Strip-Comments $patchAnnual) (Strip-Comments $ne) (Strip-Comments $lawai) (Strip-Comments $era) (Strip-Comments $road) (Strip-Comments $cyc) (Strip-Comments $gh) (Strip-Comments $soc) $langs $illegal (Strip-Comments $de) (Strip-Comments $est) (Strip-Comments $met)
if ($v -ne '') { Write-Host "COMPAT_YIELD_RED: $v"; exit 1 }
Write-Host 'COMPAT_YIELD_GREEN: 富豪榜兼容说明（六语键 richlist_compat_note + Active 闸 + 榜单顶部 + 不换数据源 + UI 不直接读 Active） + H 残留经济写入逐处加闸（12 处：原版年界链 / 城库扣金 / 金库入账 / 国王内帑 / 居民税 / 扶贫发放 / AI 变法费 / 时代救济金 / 伐木入城库 / 手动切阶段注币 / 王国内劫富济贫 / 战争掠夺） + I 三类让位加闸（抉择事件四段金钱效果逐段跳过但叙事/冷却保留 / 阶层引擎 ClassifyAll 入口直接返回 / 原版税率特质 tax_rate_local_* 两处写入停掉、政策仍可切换） + I-a2 事件「居民征税/济贫发放」改走帝盒民间账本（TaxableCash→CollectResidentTax、帝盒国库→民间真钱现金、拿不到就跳过且不许回退我们的钱、不许拿 private_savings 估值当现金） + CompatMode.cs 之外无第三方程序集硬引用'

$script:MutationCount = 0
$nl = if ($rich -match ([string][char]13 + [char]10)) { [string][char]13 + [char]10 } else { [string][char]10 }

function Test-Mutation {
    param([string]$Name, [string]$Rich2 = $null, [string]$Col2 = $null, [string]$PatchAnnual2 = $null, [string]$Ne2 = $null, [string]$Lawai2 = $null, [string]$Era2 = $null, [string]$Road2 = $null, [string]$Cyc2 = $null, [string]$Gh2 = $null, [string]$Soc2 = $null, [hashtable]$Langs2 = $null, [string[]]$Illegal2 = $null, [string]$De2 = $null, [string]$Est2 = $null, [string]$Met2 = $null)
    if ([string]::IsNullOrEmpty($Rich2)) { $Rich2 = $rich }
    if ([string]::IsNullOrEmpty($Col2)) { $Col2 = $col }
    if ([string]::IsNullOrEmpty($PatchAnnual2)) { $PatchAnnual2 = $patchAnnual }
    if ([string]::IsNullOrEmpty($Ne2)) { $Ne2 = $ne }
    if ([string]::IsNullOrEmpty($Lawai2)) { $Lawai2 = $lawai }
    if ([string]::IsNullOrEmpty($Era2)) { $Era2 = $era }
    if ([string]::IsNullOrEmpty($Road2)) { $Road2 = $road }
    if ([string]::IsNullOrEmpty($Cyc2)) { $Cyc2 = $cyc }
    if ([string]::IsNullOrEmpty($Gh2)) { $Gh2 = $gh }
    if ([string]::IsNullOrEmpty($Soc2)) { $Soc2 = $soc }
    if ([string]::IsNullOrEmpty($De2)) { $De2 = $de }
    if ([string]::IsNullOrEmpty($Est2)) { $Est2 = $est }
    if ([string]::IsNullOrEmpty($Met2)) { $Met2 = $met }
    if ($null -eq $Langs2) { $Langs2 = $langs }
    if ($null -eq $Illegal2) { $Illegal2 = $illegal }
    $vv = Get-Violation (Strip-Comments $Rich2) (Strip-Comments $Col2) (Strip-Comments $PatchAnnual2) (Strip-Comments $Ne2) (Strip-Comments $Lawai2) (Strip-Comments $Era2) (Strip-Comments $Road2) (Strip-Comments $Cyc2) (Strip-Comments $Gh2) (Strip-Comments $Soc2) $Langs2 $Illegal2 (Strip-Comments $De2) (Strip-Comments $Est2) (Strip-Comments $Met2)
    if ($vv -eq '') {
        Write-Host "COMPAT_YIELD_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $vv"
}

# ── G 富豪榜 ──
$noteLine = '            if (DataCollector.RichListCompatNoteVisible)' + $nl + '                AddLine(UIHelpers.L("richlist_compat_note"), new Color(0.82f, 0.76f, 0.55f), 11f);'
$richNoNote = $rich.Replace($noteLine, '')
if ($richNoNote -eq $rich) { Write-Host 'COMPAT_YIELD_RED: mutation setup failed (richlist note line not found)'; exit 1 }
$richMovedDown = $richNoNote.Replace('AddDivider(DividerColor);', 'AddDivider(DividerColor);' + $nl + $noteLine)

$langsNoNote = @{}
foreach ($lf in $LangFiles) { $langsNoNote[$lf] = ($langs[$lf] -replace '"richlist_compat_note"\s*:[^\r\n]*', '') }

Test-Mutation -Name 'richlist-note-dropped' -Rich2 $richNoNote
Test-Mutation -Name 'richlist-note-not-at-top' -Rich2 $richMovedDown
Test-Mutation -Name 'richlist-note-key-typo' -Rich2 ($rich.Replace('UIHelpers.L("richlist_compat_note")', 'UIHelpers.L("richlist_compat_note_typo")'))
Test-Mutation -Name 'richlist-note-ungated' -Rich2 ($rich.Replace('if (DataCollector.RichListCompatNoteVisible)', 'if (true)'))
Test-Mutation -Name 'richlist-reads-active-directly' -Rich2 ($rich.Replace('AddDivider(DividerColor);', 'if (Core.Compat.CompatMode.Active) { }' + $nl + '            AddDivider(DividerColor);'))
Test-Mutation -Name 'richlist-datasource-swapped' -Rich2 ($rich.Replace('var entries = DataCollector.TopRich;', 'var entries = EconomyEngine.TopWealth;'))
Test-Mutation -Name 'richlist-flag-ungated' -Col2 ($col.Replace('internal static bool RichListCompatNoteVisible { get { return CompatMode.Active; } }', 'internal static bool RichListCompatNoteVisible { get { return true; } }'))
Test-Mutation -Name 'locale-richlist-note-missing' -Langs2 $langsNoNote

# ── H 逐处闸（一条断言一个变异）──
Test-Mutation -Name 'gate-patch-annual-dropped' -PatchAnnual2 ($patchAnnual.Replace('if (Core.Compat.CompatMode.Active) return;', 'if (false) return;'))
Test-Mutation -Name 'gate-nation-city-gold-dropped' -Ne2 ($ne.Replace('if (!Compat.CompatMode.Active) c.takeResource("gold"', 'if (true) c.takeResource("gold"'))
Test-Mutation -Name 'gate-nation-treasury-income-dropped' -Ne2 ($ne.Replace('AddTreasury(income);', 'LegacyTreasuryWrite(income);'))
Test-Mutation -Name 'gate-nation-ruler-skim-dropped' -Ne2 ($ne.Replace('long skim = Compat.CompatMode.Active ? 0L : RulerEngine.TreasurySkim', 'long skim = RulerEngine.TreasurySkim'))
Test-Mutation -Name 'gate-nation-resident-tax-dropped' -Ne2 ($ne.Replace('if (Compat.CompatMode.Active) return 0L;', 'if (false) return 0L;'))
Test-Mutation -Name 'gate-nation-poor-relief-dropped' -Ne2 ($ne.Replace('if (Compat.CompatMode.Active) return;', 'if (false) return;'))
Test-Mutation -Name 'gate-lawai-reform-fee-dropped' -Lawai2 ($lawai.Replace('if (Compat.CompatMode.Active) return true;', 'if (false) return true;'))
Test-Mutation -Name 'gate-era-relief-dropped' -Era2 ($era.Replace('if (!Core.Compat.CompatMode.Active) { try { a.addMoney', 'if (true) { try { a.addMoney'))
Test-Mutation -Name 'gate-roadbuilder-stockpile-dropped' -Road2 ($road.Replace('if (!Core.Compat.CompatMode.Active)', 'if (true)'))
Test-Mutation -Name 'gate-cyclemod-phase-manual-dropped' -Cyc2 ($cyc.Replace('if (Core.Compat.CompatMode.Active) return;', 'if (false) return;'))
Test-Mutation -Name 'gate-gamehelpers-redistribution-dropped' -Gh2 ($gh.Replace('if (Core.Compat.CompatMode.Active) return 0L;', 'if (false) return 0L;'))
Test-Mutation -Name 'gate-socialcrisis-plunder-dropped' -Soc2 ($soc.Replace('if (Core.Compat.CompatMode.Active) return;', 'if (false) return;'))

# ── I 三类让位（一条断言一个变异）──
Test-Mutation -Name 'gate-decision-treasury-effect-dropped' -De2 ($de.Replace('if (!compatMoneyOff && o.treasuryGdpRatio != 0f && playerInvolved)', 'if (o.treasuryGdpRatio != 0f && playerInvolved)'))
Test-Mutation -Name 'gate-decision-resident-tax-bridge-dropped' -De2 ($de.Replace('if (compatMoneyOff) { long ecTax = 0L;', 'if (false) { long ecTax = 0L;'))
Test-Mutation -Name 'gate-decision-poor-relief-bridge-dropped' -De2 ($de.Replace('if (compatMoneyOff) { long ecGiven = 0L;', 'if (false) { long ecGiven = 0L;'))
Test-Mutation -Name 'gate-decision-resident-tax-falls-back-to-our-money' -De2 ($de.Replace('if (compatMoneyOff) { long ecTax = 0L;', 'if (compatMoneyOff) { long ecTax = 0L; ecTax += NationEngine.CollectFromResidents(k, 1L);'))
Test-Mutation -Name 'gate-decision-our-resident-tax-path-ungated' -De2 ($de.Replace('else' + $nl + '                {' + $nl + '                    long target = (long)((stats?.ActorCount ?? 0) * (stats?.AvgWealth ?? 0f) * o.residentsTaxRatio);', '{' + $nl + '                    long target = (long)((stats?.ActorCount ?? 0) * (stats?.AvgWealth ?? 0f) * o.residentsTaxRatio);'))
Test-Mutation -Name 'gate-decision-our-relief-path-ungated' -De2 ($de.Replace('else if (fund > 0 && NationEngine.TrySpend(fund))', 'if (fund > 0 && NationEngine.TrySpend(fund))'))
Test-Mutation -Name 'gate-decision-citizen-wealth-dropped' -De2 ($de.Replace('if (Compat.CompatMode.Active) return;', 'if (false) return;'))
Test-Mutation -Name 'decision-narrative-dropped' -De2 ($de.Replace('_readyYear[d.id] = year + System.Math.Max(0, d.cooldownYears);', ''))
Test-Mutation -Name 'gate-estate-classifier-dropped' -Est2 ($est.Replace('if (Compat.CompatMode.Active) return false;', 'if (false) return false;'))
Test-Mutation -Name 'gate-policy-tax-trait-writer-dropped' -Ne2 ($ne.Replace('return !Compat.CompatMode.Active;', 'return true;'))
Test-Mutation -Name 'gate-policy-tax-trait-callsite-dropped' -Ne2 ($ne.Replace('if (!TaxTraitsWritable()) return;', 'if (false) return;'))
# I-d 帝盒民间账本（A2）
Test-Mutation -Name 'compat-metrics-cash-reader-dropped' -Met2 ($met.Replace('internal static bool TryCityResidentCash(City pCity, out long pValue)', 'internal static bool TryCityResidentCashX(City pCity, out long pValue)'))
Test-Mutation -Name 'compat-tax-base-switched-to-savings-valuation' -Met2 ($met.Replace('long taxable = Convert.ToInt64(_mEcTaxableCash.Invoke', 'long taxable = Convert.ToInt64(_mEcSavings.Invoke'))
Test-Mutation -Name 'compat-relief-refund-dropped' -Met2 ($met.Replace('_mAddMoney.Invoke(null, new object[] { pKingdom, (int)System.Math.Min(left, int.MaxValue) });', ''))
Test-Mutation -Name 'compat-resident-cash-bypasses-帝盒-tax-pipeline' -Met2 ($met.Replace('GetMethod("CollectResidentTax"', 'GetMethod("CollectResidentTaxX"'))

# ── R 反向断言：CompatMode.cs 之外不许有第三方程序集硬引用 ──
Test-Mutation -Name 'third-party-assembly-load' -Illegal2 @('UI\RichListWindow.cs: Assembly.Load')
Test-Mutation -Name 'third-party-type-gettype' -Illegal2 @('Core\LawAi.cs: Type.GetType(third-party)')

Write-Host ("COMPAT_YIELD_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
