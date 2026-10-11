param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

$ErrorActionPreference = 'Stop'

# ─────────────────────────────────────────────────────────────────────────────
# R1 遗产门禁（结构 + 分工）：
#
# 保护的不变量：
#   1. 挂点是 `Actor.die`（private），prefix + postfix 成对；
#   2. **自然死亡清单完整**（与原版 `die()` 里置空 attackedBy 的 switch 逐项一致）：
#      Plague / Infection / Tumor / Divine / AshFever / Metamorphosis / Starvation /
#      Age / None / Poison / Gravity / Drowning —— 漏一项就有一种死法的钱凭空消失；
#   3. 排除被杀：自然死亡清单本身就是"被杀"的排除条件 —— `die()` 里把 `attackedBy` 置空的
#      那个 switch 与本清单**逐项相同**，所以"类型在清单里"等价于"attackedBy == null"；
#      又因为 `Actor.attackedBy` / `Actor.data` 是游戏装配集的 **internal** 成员（跨装配集读不到、
#      写了会编译失败），补丁必须走公开 API：`money` / `loot` 只读属性 + `giveAllLootAndMoney()` 清算；
#   4. **prefix 必须捕获 city / isKing**：`die()` 内部会 `setCity(null)` 与 `removeKing()`，
#      只写 postfix 会让 30% 的金库份额静默丢失；
#   5. 比例来自配置（`inherit_family_rate`），分配用补数形式；无家人 → 全部入金库；
#   6. **与旧引擎分工**：经济重构开启时旧 `InheritanceEngine` 的自然死亡分支必须提前 return，
#      否则同一笔遗产被两条路径各派一次 = 造钱。
#
# 含变异测试：漏 Age / 比例硬编码 / 删 city 捕获 / 删旧引擎门槛 / 不排除被杀 → 必须 RED。
# ─────────────────────────────────────────────────────────────────────────────

$utf8 = New-Object System.Text.UTF8Encoding($false)

function Read-RepoText {
    param([string]$RelativePath)
    $path = Join-Path $Root $RelativePath
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { return $null }
    return [System.IO.File]::ReadAllText($path, $utf8)
}

$naturalTypes = @(
    'Plague', 'Infection', 'Tumor', 'Divine', 'AshFever', 'Metamorphosis',
    'Starvation', 'Age', 'None', 'Poison', 'Gravity', 'Drowning'
)

function New-State {
    return @{
        Patch     = Read-RepoText 'Core\Patches\PatchInheritance.cs'
        Legacy    = Read-RepoText 'Core\InheritanceEngine.cs'
    }
}

function Get-InheritanceViolation {
    param($State)

    if ([string]::IsNullOrWhiteSpace($State.Patch)) { return 'missing-file: Core\Patches\PatchInheritance.cs' }
    if ([string]::IsNullOrWhiteSpace($State.Legacy)) { return 'missing-file: Core\InheritanceEngine.cs' }
    $p = $State.Patch

    # 1) 挂点与成对补丁
    if (-not [regex]::IsMatch($p, 'AccessTools\.Method\(typeof\(Actor\), "die"\)')) { return 'not-hooked-on-Actor-die' }
    if (-not [regex]::IsMatch($p, 'prefix: new HarmonyMethod')) { return 'missing-prefix' }
    if (-not [regex]::IsMatch($p, 'postfix: new HarmonyMethod')) { return 'missing-postfix' }

    # 2) 自然死亡清单完整
    foreach ($t in $naturalTypes) {
        if (-not [regex]::IsMatch($p, 'case AttackType\.' + $t + ':')) { return "natural-death-list-incomplete: $t" }
    }

    # 4) prefix 捕获 city / isKing
    if (-not [regex]::IsMatch($p, '__state\.City = __instance\.city;')) { return 'prefix-does-not-capture-city' }
    if (-not [regex]::IsMatch($p, '__state\.WasKing = __instance\.isKing\(\);')) { return 'prefix-does-not-capture-kingship' }

    # 3.5) 烙守装配集边界：`Actor.data` / `Actor.attackedBy` 在游戏装配集里是 internal，
    #      跨装配集访问会**编译失败** —— 必须走公开 API。
    #      （先剥掉整行注释：注释里说明"为什么不能碰 attackedBy"是允许的。）
    $code = (($p -split "`n") | Where-Object {
            $s = $_.TrimStart()
            -not ($s.StartsWith('//') -or $s.StartsWith('*'))
        }) -join "`n"
    if ([regex]::IsMatch($code, 'attackedBy')) { return 'accesses-internal-member: Actor.attackedBy' }
    if ([regex]::IsMatch($code, '__instance\.data\.|\.data\.money|\.data\.loot')) {
        return 'accesses-internal-member: Actor.data (use public money/loot/giveAllLootAndMoney)'
    }

    # 4) 自然死亡门槛 + 清算走公开 API
    if (-not [regex]::IsMatch($p, 'if \(!IsNaturalDeath\(pType\)\) return;')) { return 'missing-natural-death-gate' }
    if (-not [regex]::IsMatch($p, 'long estate = __instance\.giveAllLootAndMoney\(\);')) {
        return 'estate-not-taken-via-public-api (giveAllLootAndMoney)'
    }

    # 5) 配置比例 + 补数形式 + 无家人全归金库
    if (-not [regex]::IsMatch($p, 'UnrestConfig\.Instance\.InheritFamilyRate')) { return 'inherit-rate-not-from-config' }
    if (-not [regex]::IsMatch($p, 'long toFamily = heir != null \? \(long\)\(estate \* FamilyRate\(\)\) : 0L;')) {
        return 'family-share-not-gated-on-heir'
    }
    if (-not [regex]::IsMatch($p, 'long toTreasury = estate - toFamily;')) { return 'estate-split-not-complementary' }

    # 6) 旧引擎分工（经济重构开启时不走自然死亡分支）
    if (-not [regex]::IsMatch($State.Legacy,
            'if \(UnrestConfig\.Instance\.EconReworkEnabled && UnrestConfig\.Instance\.TreasuryEnabled\) return;')) {
        return 'legacy-engine-not-gated (double payout risk)'
    }

    return ''
}

$state = New-State
$violation = Get-InheritanceViolation $state
if ($violation -ne '') {
    Write-Host "INHERITANCE_RED: $violation"
    exit 1
}

function Test-Mutation {
    param([string]$Name, $Mutated)
    $v = Get-InheritanceViolation $Mutated
    if ($v -eq '') {
        Write-Host "INHERITANCE_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

$m1 = New-State; $m1.Patch = $m1.Patch.Replace('case AttackType.Age:', 'case AttackType.OldAge:')
Test-Mutation 'natural-death-type-dropped' $m1

$m2 = New-State; $m2.Patch = $m2.Patch.Replace('UnrestConfig.Instance.InheritFamilyRate', '0.7f')
Test-Mutation 'inherit-rate-hardcoded' $m2

$m3 = New-State; $m3.Patch = $m3.Patch.Replace('__state.City = __instance.city;', '')
Test-Mutation 'prefix-city-capture-removed' $m3

$m4 = New-State
$m4.Legacy = $m4.Legacy.Replace('if (UnrestConfig.Instance.EconReworkEnabled && UnrestConfig.Instance.TreasuryEnabled) return;', '')
Test-Mutation 'legacy-engine-gate-removed' $m4

$m5 = New-State
$m5.Patch = $m5.Patch.Replace('if (!IsNaturalDeath(pType)) return;', '')
Test-Mutation 'natural-death-gate-removed' $m5

$m7 = New-State
$m7.Patch = $m7.Patch.Replace('if (__instance.money + __instance.loot <= 0) return;',
    'if (__instance.money + __instance.loot <= 0) return;`n                if (__instance.attackedBy != null) return;')
Test-Mutation 'internal-member-accessed' $m7

$m6 = New-State
$m6.Patch = $m6.Patch.Replace('long toFamily = heir != null ? (long)(estate * FamilyRate()) : 0L;',
    'long toFamily = (long)(estate * FamilyRate());')
Test-Mutation 'heir-gate-removed' $m6

Write-Host 'INHERITANCE_GREEN: die hook + complete natural list + assembly-boundary respected (public API only) + city/kingship captured in prefix + config rate + legacy engine de-conflicted (7 mutations RED)'
exit 0
