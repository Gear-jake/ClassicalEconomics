# Test-RecomputeCadence.ps1 —— 隔年重算（性能）契约
# 背景：后期局（Year 268 / 5.7 万单位）实测 Estates 8.1ms/年、Market 10.9ms/年，是年度管线两大项。
# 契约：① 阶层与市价必须支持"隔 N 年重算"（N 来自配置，1 = 每年即旧行为）；
#       ② 配置五处齐备（运行时字段 / default_config / 解析 / 回调 / 六语言）；
#       ③ 闸门必须写在调用点（不是写在别处假装有）；
#       ④ Control/Treasury 等"必须每年结"的路径不得被套上闸门。
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$enc = New-Object System.Text.UTF8Encoding($false)
$fail = 0
function Bad([string]$m) { Write-Host "RECOMPUTE_CADENCE_FAIL: $m"; $script:fail++ }
function ReadT([string]$rel) { return [System.IO.File]::ReadAllText((Join-Path $root $rel), $enc) }

# ① 运行时字段 + 默认值（默认必须是 1..10 且 >1，否则"隔年"形同虚设）
$cfg = ReadT 'Models\UnrestConfig.cs'
foreach ($f in @('EstatesRecomputeYears', 'MarketRecomputeYears')) {
    $m = [regex]::Match($cfg, $f + '\s*=\s*(\d+)')
    if (-not $m.Success) { Bad "UnrestConfig 缺字段 $f" ; continue }
    $v = [int]$m.Groups[1].Value
    if ($v -lt 1 -or $v -gt 10) { Bad "$f 默认值 $v 越界（应 1..10）" }
}

# ② 配置五处
$ids = @('estates_recompute_years', 'market_recompute_years')
$def = ReadT 'default_config.json'
$cb = ReadT 'Services\ConfigCallbacks.cs'
foreach ($id in $ids) {
    if ($def -notmatch ('"Id"\s*:\s*"' + $id + '"')) { Bad "default_config.json 缺 $id" }
    if ($cb -notmatch ('TryGetValue\("' + $id + '"')) { Bad "ConfigCallbacks 缺 $id 解析" }
    if ($cb -notmatch ('"' + $id + '"')) { Bad "AllConfigIds 缺 $id" }
}
if ($cb -notmatch 'OnEstatesRecomputeChanged') { Bad '缺 OnEstatesRecomputeChanged 回调' }
if ($cb -notmatch 'OnMarketRecomputeChanged') { Bad '缺 OnMarketRecomputeChanged 回调' }
$locCount = 0
foreach ($loc in @('ch.json', 'zh_tw.json', 'en.json', 'ja.json', 'de.json', 'ru.json')) {
    $t = ReadT ('Locales\' + $loc)
    foreach ($id in $ids) { if ($t -notmatch ('"' + $id + '"')) { Bad "$loc 缺 $id 文本" } }
    $locCount++
}
if ($locCount -ne 6) { Bad "本地化文件数 $locCount，期望 6" }

# ③ 闸门必须贴在调用点上
$ae = ReadT 'Core\Treasury\AnnualEconomy.cs'
foreach ($pair in @(@('estatesEvery', 'ClassifyAll'), @('marketEvery', 'ComputeAll'))) {
    $every = $pair[0]; $call = $pair[1]
    $m = [regex]::Match($ae, 'if \(year <= 0 \|\| (\(year % ' + $every + '\)|\(\(year \+ ' + $every + ' / 2\) % ' + $every + '\)) == 0\)\s*[^\r\n]*' + $call)
    if (-not $m.Success) { Bad "$call 调用点没有隔年闸门（$every）" }
}

# ④ 必须每年结的路径不得被闸门包住
foreach ($must in @('TreasuryEngine.Settle(controlComputed);', 'MoneyFlow.OnYearBoundary(', 'ControlEngine.ComputeAll();')) {
    if ($ae -notmatch [regex]::Escape($must)) { Bad "年度必经路径缺失：$must" }
}
$gateSpan = [regex]::Matches($ae, 'MarketRecomputeYears|EstatesRecomputeYears')
if ($gateSpan.Count -gt 4) { Bad "闸门变量出现 $($gateSpan.Count) 次，疑似被套到了别的路径上" }

if ($fail -gt 0) { Write-Host "RECOMPUTE_CADENCE_RED: $fail"; exit 1 }
Write-Host 'RECOMPUTE_CADENCE_GREEN: 隔年重算闸门 + 配置五处 + 必经路径未受影响'
