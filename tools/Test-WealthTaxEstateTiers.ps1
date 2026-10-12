param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

$ErrorActionPreference = 'Stop'

# ─────────────────────────────────────────────────────────────────────────────
# R3 财富税按阶层分档门禁（**只换税率来源，不改税制结构**）：
#
#   1. 税率来源：`EstateProfile.RateOf(EstateClassifier.EstateOf(actor, line))`；
#   2. 市民线来自 R2 分类时缓存的 `CityEconomyData.BurgherLine`（逐人判定必需的第二参数）；
#   3. 门控：`EconReworkEnabled && EstatesEnabled` —— 关掉阶层开关必须**逐字回到**旧的统一
#      `wealth_tax_ratio`（镜像承诺），且旧的 `ratio <= 0` 早退只在该模式下生效；
#   4. 税制结构不变：仍是"富人线以上按比例征 → 税款均分给贫困线以下公民"，单人上限 MaxRatio 保留，
#      且必须先确认存在接收者再扣款（税款绝不凭空消失）；
#   5. 分层缓存必须由 `EstateClassifier.Store` 写入（否则逐人判定永远拿不到线）。
#
# 含变异测试：税率写死 / 去掉阶层门控 / 去掉上限 / 去掉旧比率回退 / 不写 BurgherLine → 必须 RED。
# ─────────────────────────────────────────────────────────────────────────────

$utf8 = New-Object System.Text.UTF8Encoding($false)

$collectorPath  = Join-Path $Root 'Core\DataCollector.cs'
$classifierPath = Join-Path $Root 'Core\Estates\EstateClassifier.cs'
$dataPath       = Join-Path $Root 'Core\Data\CityEconomyData.cs'
foreach ($p in @($collectorPath, $classifierPath, $dataPath)) {
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) {
        Write-Host "WEALTH_TAX_ESTATE_RED: missing $p"
        exit 1
    }
}

$collector  = [System.IO.File]::ReadAllText($collectorPath, $utf8)
$classifier = [System.IO.File]::ReadAllText($classifierPath, $utf8)
$data       = [System.IO.File]::ReadAllText($dataPath, $utf8)

function Get-EstateTierViolation {
    param([string]$Collector, [string]$Classifier, [string]$Data)

    if ([string]::IsNullOrWhiteSpace($Collector)) { return 'collector-source-missing' }

    # ── 1) 税率来源 = 阶层 ──
    if (-not [regex]::IsMatch($Collector, 'EstateProfile\.RateOf\(Estates\.EstateClassifier\.EstateOf\(actor, line\)\)')) {
        return 'wealth-tax-rate-not-from-estate-profile'
    }
    # ── 2) 市民线来自缓存字段 ──
    if (-not [regex]::IsMatch($Collector, 'Data\.CityEconomy\.Of\(acity\)'))  { return 'collector-does-not-read-city-economy-data' }
    if (-not [regex]::IsMatch($Collector, 'cd\.BurgherLine'))                 { return 'burgher-line-not-read-from-cache' }

    # ── 3) 阶层门控 + 旧比率回退 ──
    if (-not [regex]::IsMatch($Collector, 'bool estateTiers = cfg\.EconReworkEnabled && cfg\.EstatesEnabled;')) {
        return 'missing-estate-tier-switch-guard'
    }
    if (-not [regex]::IsMatch($Collector, 'if \(!estateTiers && ratio <= 0f\) return;')) {
        return 'flat-ratio-early-return-must-only-apply-when-tiers-off'
    }
    if (-not [regex]::IsMatch($Collector, 'float rate = ratio;'))             { return 'missing-fallback-to-flat-ratio' }
    if (-not [regex]::IsMatch($Collector, ': ratio;|rate = ratio;'))          { return 'fallback-rate-assignment-missing' }

    # ── 4) 税制结构不变 ──
    if (-not [regex]::IsMatch($Collector, '\(long\)Mathf\.Min\(\(w - taxLine\) \* rate, w \* MaxRatio\)')) {
        return 'exact-tax-formula-with-cap-missing'
    }
    if (-not [regex]::IsMatch($Collector, 'if \(poor\.Count == 0\) return;'))  { return 'must-confirm-recipients-before-charging' }
    if (-not [regex]::IsMatch($Collector, 'Mathf\.Clamp\((?:EstateProfile|Estates\.EstateProfile)')) {
        return 'estate-rate-must-be-clamped'
    }

    # ── 5) 缓存字段与写入点 ──
    if (-not [regex]::IsMatch($Data, 'internal int BurgherLine;'))            { return 'CityEconomyData-missing-BurgherLine' }
    if (-not [regex]::IsMatch($Classifier, 'data\.BurgherLine = burgherLine;')) { return 'classifier-does-not-cache-burgher-line' }
    if (-not [regex]::IsMatch($Classifier, 'Store\(City city, int noble, int soldier, int burgher, int commoner, int burgherLine\)')) {
        return 'classifier-Store-must-take-burgher-line'
    }
    return ''
}

$violation = Get-EstateTierViolation $collector $classifier $data
if ($violation -ne '') {
    Write-Host "WEALTH_TAX_ESTATE_RED: $violation"
    exit 1
}

function Test-Mutation {
    param([string]$Name, [string]$Collector, [string]$Classifier, [string]$Data)
    $v = Get-EstateTierViolation $Collector $Classifier $Data
    if ($v -eq '') {
        Write-Host "WEALTH_TAX_ESTATE_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    Write-Host "MUTATION_RED_OK: $Name -> $v"
}

Test-Mutation 'rate-hardcoded' ($collector -replace 'Estates\.EstateProfile\.RateOf\(Estates\.EstateClassifier\.EstateOf\(actor, line\)\)', '0.3f') $classifier $data
Test-Mutation 'estate-gate-removed' ($collector -replace 'bool estateTiers = cfg\.EconReworkEnabled && cfg\.EstatesEnabled;', 'bool estateTiers = true;') $classifier $data
Test-Mutation 'flat-ratio-fallback-removed' ($collector -replace 'float rate = ratio;', 'float rate = 0f;') $classifier $data
Test-Mutation 'per-actor-cap-removed' ($collector -replace '\(long\)Mathf\.Min\(\(w - taxLine\) \* rate, w \* MaxRatio\)', '(long)((w - taxLine) * rate)') $classifier $data
Test-Mutation 'recipient-check-removed' ($collector -replace 'if \(poor\.Count == 0\) return;', '') $classifier $data
Test-Mutation 'burgher-line-not-cached' $collector ($classifier -replace 'data\.BurgherLine = burgherLine;', '') $data
Test-Mutation 'burgher-line-field-removed' $collector $classifier ($data -replace 'internal int BurgherLine;', '')

Write-Host 'WEALTH_TAX_ESTATE_GREEN: rate source switched to estate tiers behind a switch, flat-ratio fallback intact, tax structure and per-actor cap unchanged, burgher line cached (7 mutations RED)'
exit 0
