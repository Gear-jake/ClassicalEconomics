param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 【特产分配】2026-10-17 实机 bug 修复的契约
#
# 实机症状（用户截图 + 日志）：
#   · 一个王国 10 座城**全产麦酒**（供给城 10 / 库存 1515），其余 7 种特产供给城 0、需求城拉满
#     ⇒ 城际贸易一笔都做不成（perf-capture 里 specialty.trades = 0）；
#   · 日志反复刷 `[经济][R4] 未匹配 biome: biome_maple`。
#
# 两个根因：
#   ① 关键词**包含匹配** + 目录里写了不存在的 `forest` —— 原版温带森林是
#      `biome_maple/birch/lemon/pumpkin`，`grass` 又过宽（城市中心多落在默认地面 biome_grass）；
#   ② 只看**城市中心那一格** —— 中心几乎总在默认地面 ⇒ 整张图的城市同一种特产。
#
# 契约（本门禁锁死）：
#   A. 目录用**精确 biome id 表**，禁止关键词包含匹配；
#   B. **游戏里存在的 biome 必须全部登记**（给特产 或 明确列为异常地形）——
#      游戏更新加了 biome 而目录没跟上，这里直接报红（而不是像以前那样只在日志里刷）；
#   C. 分配必须用**周边直方图**（半径采样），不许再用单格；
#   D. 必须有**多样性上限**（每种特产 ≤ 约 1/3 的城），否则供需永远对不上；
#   E. 旧存档必须**一次性迁移**（版本键落后 ⇒ 重算 + 清掉旧规则攒下的死库存）。
# ─────────────────────────────────────────────────────────────────────────────

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)

function Read-T([string]$rel) {
    $p = Join-Path $Root $rel
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { return $null }
    return [System.IO.File]::ReadAllText($p, $utf8)
}

$catalog = Read-T 'Core\Market\SpecialtyCatalog.cs'
$market = Read-T 'Core\Market\NationalMarket.cs'
$schema = Read-T 'Core\SaveSchema.cs'
$cityEcon = Read-T 'Core\Data\CityEconomyData.cs'
foreach ($pair in @(@('SpecialtyCatalog.cs', $catalog), @('NationalMarket.cs', $market),
                    @('SaveSchema.cs', $schema), @('CityEconomyData.cs', $cityEcon))) {
    if ([string]::IsNullOrWhiteSpace($pair[1])) { Write-Host "SPECIALTY_RED: missing $($pair[0])"; exit 1 }
}

# 游戏里真实存在的 biome id（取自反编译工程的字符串字面量清单；新增 biome 时这里会先红）
$GameBiomes = @(
    'biome_biomass', 'biome_birch', 'biome_candy', 'biome_celestial', 'biome_clover',
    'biome_corrupted', 'biome_crystal', 'biome_cybertile', 'biome_desert', 'biome_enchanted',
    'biome_enchanted_sparks', 'biome_flower', 'biome_garlic', 'biome_grass', 'biome_hill',
    'biome_infernal', 'biome_inferno_fires', 'biome_inferno_tile_low_animations', 'biome_jungle',
    'biome_lemon', 'biome_library', 'biome_low_swamp_animations', 'biome_maple', 'biome_mapple',
    'biome_mushroom', 'biome_paradox', 'biome_permafrost', 'biome_pumpkin', 'biome_rocklands',
    'biome_sand', 'biome_savanna', 'biome_seed', 'biome_singularity',
    'biome_singularity_tile_animations', 'biome_swamp', 'biome_tumor', 'biome_wasteland'
)

function Get-Violation {
    param([string]$Catalog, [string]$Market, [string]$Schema, [string]$CityEcon)

    # ── A. 精确表，禁止关键词包含匹配 ──
    if ($Catalog -match 'BiomeKeywords') { return 'catalog-must-not-use-keyword-table' }
    if ($Catalog -match 'id\.Contains\(keys\[') { return 'catalog-must-not-substring-match' }
    if ($Catalog -notmatch 'private static readonly Dictionary<string, int> _biomeToDef') { return 'exact-biome-index-missing' }
    if ($Catalog -notmatch 'internal static SpecialtyDef MatchByBiomeId\(string biomeId\)') { return 'match-by-biome-id-missing' }

    # 目录里登记的 biome：从每个 def 的 new[] { ... } 里抓
    $mapped = New-Object System.Collections.Generic.List[string]
    foreach ($m in [regex]::Matches($Catalog, '(?s)new\[\]\s*\{(?<ids>[^}]*?)\}\s*,\s*\d+\s*,')) {
        foreach ($idm in [regex]::Matches($m.Groups['ids'].Value, '"(biome_[a-z_0-9]+)"')) { $mapped.Add($idm.Groups[1].Value) }
    }
    if ($mapped.Count -lt 15) { return "mapped-biome-count-too-low: $($mapped.Count)" }
    $dup = $mapped | Group-Object | Where-Object { $_.Count -gt 1 } | Select-Object -First 1
    if ($dup) { return "biome-mapped-twice: $($dup.Name)" }

    $anomaly = New-Object System.Collections.Generic.List[string]
    $ab = [regex]::Match($Catalog, '(?s)AnomalyBiomes\s*=\s*\{(?<ids>.*?)\};')
    if ($ab.Success) { foreach ($idm in [regex]::Matches($ab.Groups['ids'].Value, '"(biome_[a-z_0-9]+)"')) { $anomaly.Add($idm.Groups[1].Value) } }

    # ── B. 游戏 biome 必须全部登记（给特产或明确异常） ──
    foreach ($b in $GameBiomes) {
        if (($mapped -notcontains $b) -and ($anomaly -notcontains $b)) { return "game-biome-not-registered: $b" }
    }
    # 反向：登记了游戏里不存在的 biome（写错 id，如曾经的 biome_forest）
    foreach ($b in $mapped) {
        if ($GameBiomes -notcontains $b) { return "mapped-biome-not-in-game: $b" }
    }
    foreach ($b in $anomaly) {
        if ($GameBiomes -notcontains $b) { return "anomaly-biome-not-in-game: $b" }
    }

    # ── C. 周边直方图（不是单格） ──
    if ($Market -notmatch 'internal const int SampleRadius = \d+;') { return 'sample-radius-missing' }
    if ($Market -notmatch 'SampleBiomeHistogram\(city, SampleRadius\)') { return 'assign-must-sample-surroundings' }
    if ($Market -notmatch 'PickByHistogram\(_hist,') { return 'assign-must-pick-by-histogram' }
    if ($Market -match 'MatchByBiomeId\(biomeId\)') { return 'assign-must-not-decide-from-a-single-tile' }

    # ── D. 多样性上限 ──
    if ($Market -notmatch 'internal static int DiversityCap\(int cityCount\)') { return 'diversity-cap-missing' }
    if ($Market -notmatch 'int cap = \(cityCount \+ 2\) / 3;') { return 'diversity-cap-formula-changed' }
    if ($Market -notmatch '_banned\.Add\(d\);') { return 'diversity-cap-not-applied' }

    # ── E. 一次性迁移 ──
    if ($Market -notmatch 'internal const int SpecialtyAssignmentVersion = \d+;') { return 'assignment-version-missing' }
    if ($Market -notmatch 'CityEconomy\.GetSpecialtyVersion\(city\) < SpecialtyAssignmentVersion') { return 'migration-check-missing' }
    if ($Market -notmatch 'CityEconomy\.SetSpecialtyVersion\(city, SpecialtyAssignmentVersion\)') { return 'migration-write-missing' }
    if ($Market -notmatch 'data\.SpecialtyStock = 0;') { return 'stale-stock-must-be-cleared-on-reassign' }
    if ($Schema -notmatch 'public const string CitySpecialtyVersion = "rb_city_specialty_v";') { return 'schema-key-missing' }
    if ($Schema -notmatch '(?s)FixedKeys\s*=\s*\{[^}]*CitySpecialtyVersion') { return 'schema-key-not-registered' }
    if ($CityEcon -notmatch 'internal static int GetSpecialtyVersion\(City c\)') { return 'version-getter-missing' }
    if ($CityEcon -notmatch 'internal static void SetSpecialtyVersion\(City c, int version\)') { return 'version-setter-missing' }
    if ($CityEcon -match '"rb_city_specialty_v"') { return 'schema-literal-must-live-in-SaveSchema-only' }

    return ''
}

$v = Get-Violation $catalog $market $schema $cityEcon
if ($v -ne '') { Write-Host "SPECIALTY_RED: $v"; exit 1 }
Write-Host 'SPECIALTY_GREEN: 精确 biome 表（无关键词包含）+ 游戏 37 个 biome 全部登记 + 周边直方图（半径 5）+ 多样性上限 1/3 + 旧档一次性迁移与死库存清理'

$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$Catalog2, [string]$Market2, [string]$Schema2, [string]$CityEcon2)
    $vv = Get-Violation $Catalog2 $Market2 $Schema2 $CityEcon2
    if ($vv -eq '') {
        Write-Host "SPECIALTY_RED: mutation '$Name' did not turn RED"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $vv"
}

Test-Mutation 'keyword-matching-back'    ($catalog -replace '_biomeToDef', 'BiomeKeywords _biomeToDef') $market $schema $cityEcon
Test-Mutation 'biome-maple-unmapped'     ($catalog -replace '"biome_maple", ', '') $market $schema $cityEcon
Test-Mutation 'mapped-forest-ghost'      ($catalog -replace '"biome_grass"', '"biome_forest"') $market $schema $cityEcon
Test-Mutation 'single-tile-decision'     $catalog ($market -replace 'SampleBiomeHistogram\(city, SampleRadius\);', 'var def0 = SpecialtyCatalog.MatchByBiomeId(biomeId);') $schema $cityEcon
Test-Mutation 'diversity-cap-removed'    $catalog ($market -replace 'int cap = \(cityCount \+ 2\) / 3;', 'int cap = 999999;') $schema $cityEcon
Test-Mutation 'migration-removed'        $catalog ($market -replace 'CityEconomy\.GetSpecialtyVersion\(city\) < SpecialtyAssignmentVersion', 'false') $schema $cityEcon
Test-Mutation 'stale-stock-kept'         $catalog ($market -replace 'data\.SpecialtyStock = 0;', '') $schema $cityEcon
Test-Mutation 'schema-key-dropped'       $catalog $market ($schema -replace 'public const string CitySpecialtyVersion = "rb_city_specialty_v";', '') $cityEcon
Test-Mutation 'schema-literal-leaked'    $catalog $market $schema ($cityEcon -replace 'SaveSchema\.CitySpecialtyVersion', '"rb_city_specialty_v"')

Write-Host ("SPECIALTY_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
