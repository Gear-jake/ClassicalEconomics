# Test-Specialty.ps1 —— 【R4】特产目录契约
# 计划书 §八：目录 8 种齐全 / id 唯一 / 基准价 > 0 / 加工类 inputs 非空且自然类为空 /
#              分配确定性（顺序命中即返回）/ 存档键必须引用 SaveSchema（不得外泄字面量）/ 六语言特产名齐全。
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$enc = New-Object System.Text.UTF8Encoding($false)
$src = [System.IO.File]::ReadAllText((Join-Path $root 'Core\Market\SpecialtyCatalog.cs'), $enc)
$fail = 0
function Bad([string]$m) { Write-Host "SPECIALTY_FAIL: $m"; $script:fail++ }

# 1) 目录：8 条、id 唯一、基准价 > 0
$defs = [regex]::Matches($src, 'new SpecialtyDef\(\s*"([a-z_]+)"\s*,\s*"([a-z_]+)"\s*,\s*new\[\]\s*\{[^}]*\}\s*,\s*(\d+)\s*,')
if ($defs.Count -ne 8) { Bad "目录条目数 = $($defs.Count)（应为 8）" }
$ids = @(); foreach ($d in $defs) { $ids += $d.Groups[1].Value; if ([int]$d.Groups[3].Value -le 0) { Bad "基准价非正: $($d.Groups[1].Value)" } }
if (($ids | Sort-Object -Unique).Count -ne $ids.Count) { Bad '特产 id 不唯一' }
foreach ($n in @('beer','pottery','ironware','textile','honey','herbs','fur','spice')) { if ($ids -notcontains $n) { Bad "缺特产: $n" } }

# 2) 加工类 inputs 非空、自然类为空
if ($src -notmatch 'private static readonly string\[\] NoInput = new string\[0\];') { Bad '自然类空输入常量缺失' }
$proc = [regex]::Matches($src, 'new\[\]\s*\{ "(\w+)" \}\s*,\s*new\[\]\s*\{ (\d+) \}')
if ($proc.Count -ne 4) { Bad "加工类条目数 = $($proc.Count)（应为 4：麦酒/陶器/铁器/织物）" }
foreach ($m in $proc) { if ([int]$m.Groups[2].Value -le 0) { Bad "加工类消耗量非正: $($m.Value)" } }
if (([regex]::Matches($src, 'NoInput, NoAmount')).Count -ne 4) { Bad '自然类（空输入）条目数不为 4' }

# 3) 确定性：顺序命中即返回（两套匹配都必须如此）+ 存档键引用 SaveSchema
if ($src -notmatch '(?s)internal static SpecialtyDef MatchByTags.*?for \(int i = 0; i < Defs\.Length; i\+\+\).*?return Defs\[i\];') { Bad 'MatchByTags 不是顺序确定性匹配' }
if ($src -notmatch '(?s)internal static SpecialtyDef MatchByBiomeId.*?for \(int i = 0; i < Defs\.Length.*?return Defs\[i\];') { Bad 'MatchByBiomeId 不是顺序确定性匹配' }
if ($src -notmatch 'CityCustomDataKey = SaveSchema\.CitySpecialty;') { Bad '存档键未引用 SaveSchema（禁止外泄字面量）' }
if ($src -match '"rb_[a-z_]+"') { Bad '特产目录里出现存档键字面量' }

# 4) 六语言特产名齐全（NameKey = specialty_*）
$nameKeys = [regex]::Matches($src, '"specialty_[a-z_]+"') | ForEach-Object { $_.Value.Trim('"') } | Sort-Object -Unique
if ($nameKeys.Count -ne 8) { Bad "本地化键数 = $($nameKeys.Count)（应为 8）" }
foreach ($loc in @('ch','zh_tw','en','ja','de','ru')) {
    $f = Join-Path $root ("Locales\" + $loc + '.json')
    if (-not (Test-Path $f)) { Bad "缺语言文件: $loc"; continue }
    $tl = [System.IO.File]::ReadAllText($f, $enc)
    foreach ($k in $nameKeys) { if ($tl -notmatch ('"' + [regex]::Escape($k) + '"\s*:')) { Bad "$loc 缺特产名 $k" } }
}

if ($fail -gt 0) { Write-Host "SPECIALTY_RED: $fail"; exit 1 }
Write-Host 'SPECIALTY_GREEN: 8 特产 + 产业链输入 + 顺序确定性 + SaveSchema 引用 + 六语言名齐全'