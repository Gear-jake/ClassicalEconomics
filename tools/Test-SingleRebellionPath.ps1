param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 【单一路径契约】暴动 / 革命 / 政权更替 —— 2026-10-16 用户指令
#
# 指令：「把除了『10 年国家基尼指数过大导致暴动』的其他暴动/革命/政权更替方式全都删掉。」
#
# 本门禁把"删掉了"这件事钉成机器可查的契约：
#   1. **唯一入口**：全项目只有 UnrestEngine.TriggerUnrest 一处能引发叛乱，
#      且它必须自带原版叛乱法则门控（VanillaRebellionsEnabled）—— 原版法则关掉就不许制造暴动；
#   2. **保留的那条**：Evaluate 里必须有 cfg.Enabled 早退 + MinUnrestStartYear 宽限 +
#      `elapsed >= UnrestDelayYears`（=10 年）判定 + TriggerUnrest 调用；
#   3. **删除的那些不许复活**：Incite / TriggerCivilWar / TriggerUprising / TriggerAndMark
#      方法名在 Core/UI 里一律不许出现；
#   4. **模组不再更替政权**：UnrestEngine / PolicyEngine / KingdomPowers / UI 里不许出现
#      TryRemoveKing / TryVanillaDecision / dieAndDestroy；
#   5. 煽动权能的残留（InciteId / OnIncite / economy_incite 按钮注册）不许复活；
#   6. 被删掉的两道旧门禁不许再出现（它们的守护对象已不存在）。
#
# 含变异自证。
# ─────────────────────────────────────────────────────────────────────────────

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)

function Read-Text([string]$rel) {
    $p = Join-Path $Root $rel
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { return $null }
    return [System.IO.File]::ReadAllText($p, $utf8)
}

function Strip-Comments([string]$s) {
    $s = [regex]::Replace($s, '(?s)/\*.*?\*/', '')
    return ($s -replace '(?m)//.*$', '')
}

$unrestPath = 'Core\UnrestEngine.cs'
$unrest = Read-Text $unrestPath
if ([string]::IsNullOrWhiteSpace($unrest)) { Write-Host "SINGLE_PATH_RED: missing $unrestPath"; exit 1 }

$coreFiles = @{}
foreach ($f in (Get-ChildItem (Join-Path $Root 'Core') -Recurse -File -Filter '*.cs')) {
    $rel = $f.FullName.Substring((Join-Path $Root 'Core').Length).TrimStart('\', '/')
    $coreFiles['Core\' + $rel] = [System.IO.File]::ReadAllText($f.FullName, $utf8)
}
$uiText = ''
foreach ($f in (Get-ChildItem (Join-Path $Root 'UI') -Recurse -File -Filter '*.cs')) {
    $uiText += [System.IO.File]::ReadAllText($f.FullName, $utf8) + "`n"
}
$kp = Read-Text 'Core\KingdomPowers.cs'
$pol = Read-Text 'Core\PolicyEngine.cs'

function Get-Violation {
    param([string]$Unrest, [hashtable]$Core, [string]$Ui, [string]$Kp, [string]$Pol)

    $u = Strip-Comments $Unrest

    # ── 1) 唯一入口 + 自带门控 ──
    $calls = ([regex]::Matches($u, 'TriggerUnrest\(')).Count
    if ($calls -ne 2) { return "trigger-unrest-must-have-exactly-one-call-site-plus-its-definition (found $calls)" }
    if ($u -notmatch 'private static int TriggerUnrest\(Kingdom kingdom, KingdomStats stats\)') { return 'trigger-unrest-definition-missing' }
    if ($u -notmatch 'bool allowRebellion = VanillaRebellionsEnabled\(\);') { return 'trigger-unrest-must-respect-the-vanilla-rebellion-law' }

    # ── 2) 保留的那条路径完整 ──
    if ($u -notmatch 'if \(!cfg\.Enabled\) return;') { return 'evaluate-must-keep-the-unrest-master-switch' }
    if ($u -notmatch 'currentYear < cfg\.MinUnrestStartYear') { return 'evaluate-must-keep-the-grace-period' }
    if ($u -notmatch 'elapsed >= UnrestDelayYears') { return 'evaluate-must-keep-the-gini-delay-rule' }
    if ($u -notmatch 'int affected = TriggerUnrest\(kingdom, stats\);') { return 'evaluate-must-call-the-single-entry-point' }
    if ($u -notmatch 'public const int UnrestDelayYears = 10;') { return 'gini-delay-must-stay-10-years' }

    # ── 3) 删除的方法名不许复活 ──
    foreach ($banned in @('Incite(', 'TriggerCivilWar(', 'TriggerUprising(', 'TriggerAndMark(')) {
        if ($u -match [regex]::Escape($banned)) { return "deleted-entry-point-came-back: $banned" }
    }

    # ── 4) 模组不再更替政权（Phase 1 范围：UnrestEngine / PolicyEngine / KingdomPowers / UI）──
    foreach ($pair in @(@('UnrestEngine', $u), @('PolicyEngine', (Strip-Comments $Pol)), @('KingdomPowers', (Strip-Comments $Kp)), @('UI', (Strip-Comments $Ui)))) {
        foreach ($banned in @('TryRemoveKing(', 'TryVanillaDecision(', 'dieAndDestroy(')) {
            if ($pair[1] -match [regex]::Escape($banned)) { return "module-must-no-longer-change-regimes: $($pair[0]) uses $banned" }
        }
    }

    # ── 5) 煽动权能：【2026-10-18 用户新决策】恢复，但只许「加动荡、不直接叛乱」──
    #   用户原话：「恢复成只加动荡、不直接叛乱」。契约从"不许复活"改为"只许加动荡"：
    #   · 权能与按钮必须存在；
    #   · 实现只许 addTrait(UnrestTraitId)（原版 rebellion 特质 = 动荡标记 + 原版叛乱风险），
    #     **不许**触碰任何叛乱入口（TriggerUnrest / startRebellion / 内战 / 街头起义 / 弑君）。
    if ($Kp -notmatch 'economy_incite') { return 'incite-power-id-must-be-economy_incite' }
    if ((Strip-Comments $Ui) -notmatch 'KingdomPowers\.AgitateId') { return 'incite-button-must-use-the-agitate-power' }
    if ($Kp -notmatch '\bAgitateId\b') { return 'incite-power-must-be-registered' }
    $ag = [regex]::Match($u, '(?s)public static int AgitateUnrest\(Kingdom kingdom\)\s*\{(.*?)\n        \}')
    if (-not $ag.Success) { return 'agitate-method-must-exist' }
    $agBody = $ag.Groups[1].Value
    if ($agBody -notmatch 'addTrait\(UnrestTraitId') { return 'agitate-must-add-the-unrest-trait' }
    foreach ($banned in @('TriggerUnrest', 'startRebellion', 'TriggerCivilWar', 'TriggerUprising', 'dieAndDestroy', 'TryRemoveKing')) {
        if ($agBody -match $banned) { return "agitate-must-not-trigger-rebellion: $banned" }
    }

    # ── 6) 【Phase 2】全库扫描：革命 / 杀富济贫 / 政权更替助手一律不许复活 ──
    $all = ($Core.Values -join "`n") + "`n" + $Ui
    $all = Strip-Comments $all
    foreach ($banned in @('TryRemoveKing(', 'TryVanillaDecision(', 'KillRichGiveToPoor', 'RevolutionCheck(',
                         'RedistributeWealth', 'KillRatioOfKingdom(', 'dieAndDestroy(')) {
        if ($all -match [regex]::Escape($banned)) { return "regime-change-or-purge-helper-came-back: $banned" }
    }
    # 战争掠夺必须仍在（SocialCrisisEngine 只删了革命那一半）
    $soc = $Core['Core\SocialCrisisEngine.cs']
    if ([string]::IsNullOrWhiteSpace($soc)) { return 'missing-file: Core\SocialCrisisEngine.cs' }
    if ($soc -notmatch 'private static void WarPlunderCheck\(UnrestConfig cfg\)') { return 'war-plunder-must-remain' }
    if ($soc -match 'private static void Revolution\(') { return 'revolution-came-back' }

    # ── 7) 两道旧革命门禁不许复活（守护对象已删除）──
    foreach ($gone in @('Test-RevolutionReceiverConservation.ps1', 'Test-RevolutionTransferConservation.ps1')) {
        if (Test-Path -LiteralPath (Join-Path $Root "tools\$gone")) { return "obsolete-revolution-gate-came-back: $gone" }
    }

    return ''
}

$violation = Get-Violation $unrest $coreFiles $uiText $kp $pol
if ($violation -ne '') { Write-Host "SINGLE_PATH_RED: $violation"; exit 1 }

# ── 6) 被删的旧门禁不许复活 ──
foreach ($gone in @('Test-RegimeChangeGate.ps1', 'Test-RegimeChangeSwitch.ps1')) {
    if (Test-Path -LiteralPath (Join-Path $Root "tools\$gone")) {
        Write-Host "SINGLE_PATH_RED: obsolete-gate-came-back: $gone"
        exit 1
    }
}
Write-Host 'SINGLE_PATH_GREEN: 暴动只剩一条入口（基尼满 10 年）+ 原版法则门控；Incite/内战/街头起义/政策改朝/煽动权能均已删除'

$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$Unrest, [string]$Ui, [string]$Kp, [string]$Pol, [hashtable]$CoreOverride = $null)
    $core = if ($null -ne $CoreOverride) { $CoreOverride } else { $coreFiles }
    $v = Get-Violation $Unrest $core $Ui $Kp $Pol
    if ($v -eq '') {
        Write-Host "SINGLE_PATH_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

Test-Mutation 'incite-came-back'          ($unrest -replace 'public static void Reset\(\)', 'public static int Incite(Kingdom k) { return 0; } public static void Reset()') $uiText $kp $pol
Test-Mutation 'civil-war-came-back'       ($unrest -replace 'public static void Reset\(\)', 'public static int TriggerCivilWar(Kingdom k) { return 0; } public static void Reset()') $uiText $kp $pol
Test-Mutation 'uprising-came-back'        ($unrest -replace 'public static void Reset\(\)', 'private static int TriggerUprising(Kingdom k, KingdomStats s) { return 0; } public static void Reset()') $uiText $kp $pol
Test-Mutation 'second-entry-point'        ($unrest -replace 'int affected = TriggerUnrest\(kingdom, stats\);', 'int affected = TriggerUnrest(kingdom, stats); int again = TriggerUnrest(kingdom, stats);') $uiText $kp $pol
Test-Mutation 'entry-point-ungated'       ($unrest -replace 'bool allowRebellion = VanillaRebellionsEnabled\(\);', '') $uiText $kp $pol
Test-Mutation 'grace-period-removed'      ($unrest -replace 'currentYear < cfg\.MinUnrestStartYear', 'false') $uiText $kp $pol
Test-Mutation 'master-switch-removed'     ($unrest -replace 'if \(!cfg\.Enabled\) return;', '') $uiText $kp $pol
Test-Mutation 'delay-rule-removed'        ($unrest -replace 'elapsed >= UnrestDelayYears', 'true') $uiText $kp $pol
Test-Mutation 'delay-shortened'           ($unrest -replace 'public const int UnrestDelayYears = 10;', 'public const int UnrestDelayYears = 1;') $uiText $kp $pol
Test-Mutation 'policy-removes-king-again' ($unrest) $uiText $kp ($pol -replace 'toast_policy_fail_benign', 'GameHelpers.TryRemoveKing(kingdom); GameHelpers.NotifyLocalized("toast_policy_fail_benign"')
Test-Mutation 'unrest-kills-king-again'   ($unrest -replace 'public static void Reset\(\)', 'public static void ResetX(Kingdom k) { GameHelpers.TryRemoveKing(k); } public static void Reset()') $uiText $kp $pol
Test-Mutation 'agitate-triggers-rebellion' ($unrest -replace 'kingdom\.addTrait\(UnrestTraitId, true\);', 'kingdom.addTrait(UnrestTraitId, true); TriggerUnrest(kingdom, null);') $uiText $kp $pol
Test-Mutation 'agitate-only-adds-nothing'  ($unrest -replace 'kingdom\.addTrait\(UnrestTraitId, true\);', 'return 1;') $uiText $kp $pol
Test-Mutation 'agitate-power-missing'      ($unrest) $uiText ($kp -replace 'AgitateId', 'AgitateIdent') $pol
Test-Mutation 'purge-helper-came-back'    ($unrest) ($uiText + ' long x = SocialCrisisEngine.RedistributeWealth(k);') $kp $pol
$coreNoPlunder = @{}
foreach ($k in $coreFiles.Keys) { $coreNoPlunder[$k] = $coreFiles[$k] }
$coreNoPlunder['Core\SocialCrisisEngine.cs'] = ($coreFiles['Core\SocialCrisisEngine.cs'] -replace 'private static void WarPlunderCheck\(UnrestConfig cfg\)', 'private static void WarPlunderCheckX(UnrestConfig cfg)')
Test-Mutation 'war-plunder-removed'       $unrest $uiText $kp $pol $coreNoPlunder
$coreRevolution = @{}
foreach ($k in $coreFiles.Keys) { $coreRevolution[$k] = $coreFiles[$k] }
$coreRevolution['Core\SocialCrisisEngine.cs'] = ($coreFiles['Core\SocialCrisisEngine.cs'] -replace 'public static void Reset\(\)', 'private static void Revolution(Kingdom k, UnrestConfig c) { } public static void Reset()')
Test-Mutation 'revolution-came-back'      $unrest $uiText $kp $pol $coreRevolution

Write-Host ("SINGLE_PATH_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
