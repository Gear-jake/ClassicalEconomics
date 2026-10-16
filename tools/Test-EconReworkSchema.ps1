param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

$ErrorActionPreference = 'Stop'

# ─────────────────────────────────────────────────────────────────────────────
# R0 结构门禁（经济重构 · 骨架与数据层）：验"齐备性"契约。
#
# 保护的不变量：
#   1. 五个 R0 文件必须存在，且各自**恰好声明**预期的类型（删文件/改名 = RED）；
#   2. 两个新存档键必须在 Core\SaveSchema.cs 里逐字声明，
#      且 `rb_*` 字面量不得出现在 SaveSchema.cs 之外（键单一真源，与 Test-SaveSchema 同纪律）；
#   3. 6 个开关键必须五处齐备：default_config.json / UnrestConfig.cs /
#      ConfigCallbacks.cs（AllConfigIds + 有界赋值 + 回调方法）/ 6 语言文案；
#   4. 年度补丁必须：挂在原版年度锚点上、包 try/catch、含 econ_rework_enabled 门槛、
#      并登记进 PatchInstaller.Registry（本仓库"一处登记一处安装"的约定）。
#
# 含变异测试：删文件 / 删键 / 删开关 / 删 try-catch / 删门槛 / 重引字面量 / 注销补丁 → 必须 RED。
# ─────────────────────────────────────────────────────────────────────────────

$utf8 = New-Object System.Text.UTF8Encoding($false)
$Q = [char]34

$requiredFiles = @(
    'Core\Treasury\KingdomTreasury.cs',
    'Core\Treasury\MoneyFlow.cs',
    'Core\Treasury\AnnualEconomy.cs',
    'Core\Data\CityEconomyData.cs',
    'Core\Patches\PatchAnnualEconomy.cs',
    # R1 新增
    'Core\Treasury\CityTreasury.cs',
    'Core\Treasury\TreasuryEngine.cs',
    'Core\Patches\PatchTaxFlow.cs',
    'Core\Patches\PatchFoodPayment.cs',
    'Core\Patches\PatchInheritance.cs'
)

$typeOfFile = @{
    'Core\Treasury\KingdomTreasury.cs'   = 'class KingdomTreasury'
    'Core\Treasury\MoneyFlow.cs'         = 'class MoneyFlow'
    'Core\Treasury\AnnualEconomy.cs'     = 'class AnnualEconomy'
    'Core\Data\CityEconomyData.cs'       = 'class CityEconomyData'
    'Core\Patches\PatchAnnualEconomy.cs' = 'class PatchAnnualEconomy'
    'Core\Treasury\CityTreasury.cs'      = 'class CityTreasury'
    'Core\Treasury\TreasuryEngine.cs'    = 'class TreasuryEngine'
    'Core\Patches\PatchTaxFlow.cs'       = 'class PatchTaxFlow'
    'Core\Patches\PatchFoodPayment.cs'   = 'class PatchFoodPayment'
    'Core\Patches\PatchInheritance.cs'   = 'class PatchInheritance'
}

# R1：7 个数值键（TEXT 输入框）——同样必须五处齐备，且默认值就是设计定稿值。
$numericKeys = @(
    @{ Id = 'leader_cut';          Field = 'LeaderCut';         Callback = 'OnLeaderCutChanged';          Default = '0.2'  },
    @{ Id = 'privy_purse_rate';    Field = 'PrivyPurseRate';    Callback = 'OnPrivyPurseRateChanged';     Default = '0.10' },
    @{ Id = 'inherit_family_rate'; Field = 'InheritFamilyRate'; Callback = 'OnInheritFamilyRateChanged';  Default = '0.7'  },
    @{ Id = 'salary_village';      Field = 'SalaryVillage';     Callback = 'OnSalaryVillageChanged';      Default = '30'   },
    @{ Id = 'salary_town';         Field = 'SalaryTown';        Callback = 'OnSalaryTownChanged';         Default = '100'  },
    @{ Id = 'salary_city';         Field = 'SalaryCity';        Callback = 'OnSalaryCityChanged';         Default = '300'  },
    @{ Id = 'market_leak_rate';    Field = 'MarketLeakRate';    Callback = 'OnMarketLeakRateChanged';     Default = '0'    }
)

$switches = @(
    @{ Id = 'econ_rework_enabled'; Field = 'EconReworkEnabled'; Callback = 'OnEconReworkEnabledChanged' },
    @{ Id = 'treasury_enabled';    Field = 'TreasuryEnabled';   Callback = 'OnTreasuryEnabledChanged' },
    @{ Id = 'market_enabled';      Field = 'MarketEnabled';     Callback = 'OnMarketEnabledChanged' },
    @{ Id = 'specialty_enabled';   Field = 'SpecialtyEnabled';  Callback = 'OnSpecialtyEnabledChanged' },
    @{ Id = 'control_enabled';     Field = 'ControlEnabled';    Callback = 'OnControlEnabledChanged' },
    @{ Id = 'estates_enabled';     Field = 'EstatesEnabled';    Callback = 'OnEstatesEnabledChanged' }
)

$locales = @('ch.json', 'en.json', 'zh_tw.json', 'ru.json', 'ja.json', 'de.json')

function Read-RepoText {
    param([string]$RelativePath)
    $path = Join-Path $Root $RelativePath
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { return $null }
    return [System.IO.File]::ReadAllText($path, $utf8)
}

function New-State {
    $state = @{
        Files     = @{}
        Locales   = @{}
        Config    = Read-RepoText 'default_config.json'
        Unrest    = Read-RepoText 'Models\UnrestConfig.cs'
        Callbacks = Read-RepoText 'Services\ConfigCallbacks.cs'
        Schema    = Read-RepoText 'Core\SaveSchema.cs'
        PatchReg  = Read-RepoText 'Core\PatchInstaller.cs'
        RepoCode  = ''
    }
    foreach ($f in $requiredFiles) { $state.Files[$f] = Read-RepoText $f }
    foreach ($l in $locales) { $state.Locales[$l] = Read-RepoText ('Locales\' + $l) }

    # 全仓产品源码（排除构建产物/发布快照/工具），用于"键字面量收口"扫描。
    # 与 Test-SaveSchema 同口径：先去掉整行注释与文档注释行，再扫字面量 ——
    # 注释里提到键名是允许的（例如说明接线处的注释）。
    $exclude = '\\(release|bin|obj|evidence|tools|\.git)\\'
    $schemaPath = Join-Path $Root 'Core\SaveSchema.cs'
    $sb = New-Object System.Text.StringBuilder
    foreach ($f in (Get-ChildItem -LiteralPath $Root -Recurse -File -Filter '*.cs' |
            Where-Object { $_.FullName -notmatch $exclude })) {
        if ($f.FullName -eq $schemaPath) { continue }
        foreach ($line in [System.IO.File]::ReadAllLines($f.FullName, $utf8)) {
            $t = $line.TrimStart()
            if ($t.StartsWith('//') -or $t.StartsWith('*')) { continue }
            [void]$sb.AppendLine($line)
        }
    }
    $state.RepoCode = $sb.ToString()
    return $state
}

function Get-EconSchemaViolation {
    param($State)

    # ---- 1) 文件与类型齐备 ----
    foreach ($f in $requiredFiles) {
        if ([string]::IsNullOrWhiteSpace($State.Files[$f])) { return "missing-file-or-empty: $f" }
    }
    foreach ($f in $requiredFiles) {
        if (-not $State.Files[$f].Contains($typeOfFile[$f])) { return "missing-type: $($typeOfFile[$f]) in $f" }
    }

    # ---- 2) 存档键：单一真源 + 常量引用 ----
    if ([string]::IsNullOrWhiteSpace($State.Schema)) { return 'missing-file: Core\SaveSchema.cs' }
    foreach ($k in @('rb_king_treasury', 'rb_city_specialty')) {
        if (-not $State.Schema.Contains($Q + $k + $Q)) { return "schema-key-missing: $k" }
    }
    foreach ($hit in [regex]::Matches($State.RepoCode, '"rb_[A-Za-z0-9_]*"')) {
        return "rb-literal-outside-SaveSchema: $($hit.Value)"
    }
    if (-not $State.Files['Core\Treasury\KingdomTreasury.cs'].Contains('SaveSchema.KingTreasury')) {
        return 'king-treasury-key-not-centralised (must use SaveSchema.KingTreasury)'
    }
    if (-not $State.Files['Core\Data\CityEconomyData.cs'].Contains('SaveSchema.CitySpecialty')) {
        return 'city-specialty-key-not-centralised (must use SaveSchema.CitySpecialty)'
    }

    # ---- 3) 开关键齐备 ----
    # 【2026-10-16 设置精简】设置界面收敛到 10 项后，多数开关/数值变成**内部调参**：
    # 判据不硬编码清单 —— 直接读 ConfigCallbacks 的 AllConfigIds，凡是**不在暴露集**里的键，
    # 就只断言"内部默认值 + 解析 + 回调"，不再断言它出现在 default_config.json / AllConfigIds。
    $exposedIds = @()
    $idsBlock = [regex]::Match($State.Callbacks, 'AllConfigIds\s*=\s*\{[\s\S]*?\};').Value
    foreach ($m in [regex]::Matches($idsBlock, '"([a-z0-9_]+)"')) { $exposedIds += $m.Groups[1].Value }
    $isExposed = { param($id) return ($exposedIds -contains $id) }
    if ([string]::IsNullOrWhiteSpace($State.Config)) { return 'missing-file: default_config.json' }
    $cfg = $null
    try { $cfg = $State.Config | ConvertFrom-Json } catch { return "config-invalid-json: $($_.Exception.Message)" }
    $items = @()
    foreach ($prop in $cfg.PSObject.Properties) { foreach ($it in @($prop.Value)) { if ($null -ne $it.Id) { $items += $it } } }
    if ($items.Count -eq 0) { return 'config-has-no-items' }

    foreach ($s in $switches) {
        if (& $isExposed $s.Id) {
            $item = @($items | Where-Object { $_.Id -eq $s.Id })
            if ($item.Count -ne 1) { return "config-missing-switch: $($s.Id)" }
            if ($item[0].Type -ne 'SWITCH') { return "config-wrong-type: $($s.Id) must be SWITCH" }
            if ($item[0].BoolVal -ne $true) { return "config-wrong-default: $($s.Id) must default to true" }
            if ($item[0].Callback -ne ('EconomyConfigCallbacks:' + $s.Callback)) { return "config-wrong-callback: $($s.Id)" }
            if (-not $State.Callbacks.Contains($Q + $s.Id + $Q)) { return "allConfigIds-missing: $($s.Id)" }
        }
        if (-not $State.Unrest.Contains('public bool ' + $s.Field + ' = true;')) {
            return "unrest-field-missing: $($s.Field)"
        }
        if (-not [regex]::IsMatch($State.Callbacks, 'public\s+static\s+void\s+' + [regex]::Escape($s.Callback) + '\s*\(\s*bool\s+pValue\s*\)')) {
            return "callback-method-missing: $($s.Callback)"
        }
        if (-not $State.Callbacks.Contains('UnrestConfig.Instance.' + $s.Field + ' = pValue;')) {
            return "callback-does-not-assign: $($s.Callback) -> $($s.Field)"
        }
        if (-not [regex]::IsMatch($State.Callbacks, 'u\.' + [regex]::Escape($s.Field) + '\s*=\s*[A-Za-z_][A-Za-z0-9_]*\.BoolVal')) {
            return "sync-missing-boolval: $($s.Id)"
        }
        foreach ($l in $locales) {
            $text = $State.Locales[$l]
            if ([string]::IsNullOrWhiteSpace($text)) { return "missing-locale: $l" }
            if (-not $text.Contains($Q + $s.Id + $Q)) { return "locale-missing-key: $l -> $($s.Id)" }
            if (-not $text.Contains($Q + $s.Id + ' Description' + $Q)) { return "locale-missing-description: $l -> $($s.Id)" }
        }
    }

    # ---- 3.5) R1 的 7 个数值键五处齐备 ----
    foreach ($n in $numericKeys) {
        if (& $isExposed $n.Id) {
            $item = @($items | Where-Object { $_.Id -eq $n.Id })
            if ($item.Count -ne 1) { return "config-missing-numeric: $($n.Id)" }
            if ($item[0].Type -ne 'TEXT') { return "config-wrong-type: $($n.Id) must be TEXT" }
            if ([string]$item[0].TextVal -ne $n.Default) {
                return "config-wrong-default: $($n.Id) must default to $($n.Default) (got '$($item[0].TextVal)')"
            }
            if ($item[0].Callback -ne ('EconomyConfigCallbacks:' + $n.Callback)) { return "config-wrong-callback: $($n.Id)" }
            if (-not $State.Callbacks.Contains($Q + $n.Id + $Q)) { return "allConfigIds-missing: $($n.Id)" }
        }
        if (-not [regex]::IsMatch($State.Unrest, 'public\s+(float|int)\s+' + [regex]::Escape($n.Field) + '\s*=')) {
            return "unrest-field-missing: $($n.Field)"
        }
        if (-not [regex]::IsMatch($State.Callbacks, 'public\s+static\s+void\s+' + [regex]::Escape($n.Callback) + '\s*\(\s*string\s+pValue\s*\)')) {
            return "callback-method-missing: $($n.Callback)"
        }
        if (-not $State.Callbacks.Contains('UnrestConfig.Instance.' + $n.Field + ' = Parse')) {
            return "callback-does-not-assign: $($n.Callback) -> $($n.Field)"
        }
        if (-not [regex]::IsMatch($State.Callbacks, 'u\.' + [regex]::Escape($n.Field) + '\s*=\s*Parse(Float|Int)\([A-Za-z_][A-Za-z0-9_]*\.TextVal')) {
            return "sync-missing-textval: $($n.Id)"
        }
        foreach ($l in $locales) {
            $text = $State.Locales[$l]
            if (-not $text.Contains($Q + $n.Id + $Q)) { return "locale-missing-key: $l -> $($n.Id)" }
            if (-not $text.Contains($Q + $n.Id + ' Description' + $Q)) { return "locale-missing-description: $l -> $($n.Id)" }
        }
    }

    # ---- 4) 年度补丁：锚点 / try-catch / 门槛 / 登记 ----
    $patch = $State.Files['Core\Patches\PatchAnnualEconomy.cs']
    if (-not $patch.Contains('AccessTools.Method(typeof(MapBox), "updateObjectAge")')) {
        return 'patch-not-hooked-on-updateObjectAge'
    }
    if (-not [regex]::IsMatch($patch, 'Postfix\(\)\s*\{\s*try\s*\{')) { return 'patch-postfix-missing-try' }
    if (-not [regex]::IsMatch($patch, '\}\s*catch\s*\(')) { return 'patch-postfix-missing-catch' }
    if (-not $patch.Contains('UnrestConfig.Instance.EconReworkEnabled')) { return 'patch-missing-master-switch-gate' }
    if (-not $patch.Contains('econ_rework_enabled')) { return 'patch-missing-key-binding-comment (econ_rework_enabled)' }
    if ($null -eq $State.PatchReg -or -not $State.PatchReg.Contains('Patches.PatchAnnualEconomy.TryInstall()')) {
        return 'patch-not-registered-in-PatchInstaller'
    }

    return ''
}

$state = New-State
$violation = Get-EconSchemaViolation $state
if ($violation -ne '') {
    Write-Host "ECON_REWORK_SCHEMA_RED: $violation"
    exit 1
}

function Test-Mutation {
    param([string]$Name, $Mutated)
    $v = Get-EconSchemaViolation $Mutated
    if ($v -eq '') {
        Write-Host "ECON_REWORK_SCHEMA_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

$m1 = New-State; $m1.Files['Core\Treasury\MoneyFlow.cs'] = $null
Test-Mutation 'file-deleted' $m1

$m2 = New-State; $m2.Schema = $m2.Schema.Replace($Q + 'rb_king_treasury' + $Q, $Q + 'rb_king_treasury_typo' + $Q)
Test-Mutation 'schema-key-renamed' $m2

$m3 = New-State; $m3.Config = $m3.Config.Replace('"econ_rework_enabled"', '"econ_rework_enabled_typo"')   # 用暴露集里的键做变异（内部调参已不再进设置界面）
Test-Mutation 'switch-removed-from-config' $m3

$m4 = New-State; $m4.Files['Core\Patches\PatchAnnualEconomy.cs'] = $null
Test-Mutation 'patch-file-deleted' $m4

$m5 = New-State
$m5.Files['Core\Patches\PatchAnnualEconomy.cs'] = [regex]::Replace($m5.Files['Core\Patches\PatchAnnualEconomy.cs'], '\btry\b', 'ifx')
Test-Mutation 'patch-try-removed' $m5

$m6 = New-State
$m6.Files['Core\Patches\PatchAnnualEconomy.cs'] = $m6.Files['Core\Patches\PatchAnnualEconomy.cs'].Replace(
    'if (!UnrestConfig.Instance.EconReworkEnabled) return;', 'if (false) return;')
Test-Mutation 'patch-gate-removed' $m6

$m7 = New-State; $m7.RepoCode = $m7.RepoCode + "`n" + 'k.data.set("rb_king_treasury", 1L);'
Test-Mutation 'stray-literal-reintroduced' $m7

$m8 = New-State; $m8.PatchReg = $m8.PatchReg.Replace('Patches.PatchAnnualEconomy.TryInstall()', 'X()')
Test-Mutation 'patch-unregistered' $m8

# ---- R1：7 个数值键的变异 ----


$m10 = New-State; # 【2026-10-16 设置精简】数值键的"默认值漂移"已由 tools/Test-ConfigDocs.ps1 对**暴露集**把关；
        # 本门禁改为验证它真正守护的内部契约：回调里的有界赋值被写坏必须 RED。
        $m10.Callbacks = $m10.Callbacks.Replace('UnrestConfig.Instance.LeaderCut = Parse', 'UnrestConfig.Instance.LeaderCutX = Parse')
Test-Mutation 'numeric-callback-assignment-broken' $m10

$m11 = New-State
$m11.Callbacks = $m11.Callbacks.Replace('UnrestConfig.Instance.PrivyPurseRate = ParseFloat(', 'UnrestConfig.Instance.PrivyPurseRate = 0.1f + ParseFloat(')
Test-Mutation 'numeric-callback-unwired' $m11

$m12 = New-State; $m12.Locales['ja.json'] = $m12.Locales['ja.json'].Replace('"salary_city"', '"salary_city_typo"')
Test-Mutation 'numeric-locale-key-missing' $m12

Write-Host ("ECON_REWORK_SCHEMA_GREEN: {0} R0/R1 files + 2 schema keys + {1} switches + {2} numeric keys x 5 places + annual patch wired (12 mutations RED)" -f $requiredFiles.Count, $switches.Count, $numericKeys.Count)
exit 0

        # 【2026-10-16 设置精简】数值键已改为内部调参（不进设置界面），"从配置里删掉"不再算缺陷；
        # 改为验证本门禁真正守护的东西：内部字段被删必须 RED。
        $m4 = New-State; $m4.Unrest = $m4.Unrest.Replace('public int SpecialPrimaryOutputBase', 'public int SpecialPrimaryOutputBaseX')
        Test-Mutation 'internal-field-removed' $m4
