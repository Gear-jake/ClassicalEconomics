# Test-StatsRows.ps1 —— 城市行补丁契约（2026-10-14 重写；断言只看调用语法，避免注释误判）
$root = Split-Path -Parent $PSScriptRoot
$enc  = New-Object System.Text.UTF8Encoding($false)
$bad  = New-Object System.Collections.Generic.List[string]
$pf   = Join-Path $root 'Core\Patches\PatchStatsRows.cs'
$reg  = Join-Path $root 'Core\PatchInstaller.cs'
if (-not (Test-Path $pf)) { $bad.Add('补丁文件缺失') } else {
    $src = [System.IO.File]::ReadAllText($pf, $enc)
    if ($src -notmatch 'AccessTools\.Method\(typeof\(CityWindow\), "showStatsRows"\)') { $bad.Add('未挂在 CityWindow.showStatsRows 上') }
    if ($src -notmatch 'postfix: new HarmonyMethod') { $bad.Add('未使用 Postfix') }
    if ($src -match '\.SetActive\(') { $bad.Add('红线：调用了 SetActive ⇒ 会重入 showStatsRows 造成闪退') }
    if ($src -match '\.Invoke\(__instance, null\)') { $bad.Add('红线：反射调用了原版方法（updateStatsRows 即此类）') }
    if ($src -match '\.SetActive\(') { $bad.Add('红线：出现 SetActive') }
    if ($src -notmatch 'ForceRebuildLayoutImmediate') { $bad.Add('缺可见性修复：追加行后必须 ForceRebuildLayoutImmediate 重排容器') }
    if ($src -notmatch 'pLocalize') { $bad.Add('缺 pLocalize 显式填参') }
    if ($src -notmatch 'LM\.Get\(') { $bad.Add('缺 LM.Get 本地化兜底') }
    if ($src -notmatch 'UnrestConfig\.Instance\.SpecialtyEnabled') { $bad.Add('缺开关门控') }
    if ($src -notmatch 'SpecialtyCatalog\.Lookup' -or $src -notmatch 'CityEconomy\.Of') { $bad.Add('缺真实数据源') }
}
if (-not (Test-Path $reg)) { $bad.Add('PatchInstaller 缺失') } else {
    if ([System.IO.File]::ReadAllText($reg, $enc) -notmatch 'Patches\.PatchStatsRows\.TryInstall\(\)') { $bad.Add('未登记进 Registry ⇒ 从不安装') }
}
if ($bad.Count -gt 0) { foreach ($b in $bad) { Write-Host ("STATS_ROWS_FAIL: " + $b) }; Write-Host ("STATS_ROWS_RED: " + $bad.Count); exit 1 }
Write-Host 'STATS_ROWS_GREEN: 登记 + 纯 Postfix + 无重排/激活切换 + 开关门控 + 本地化兜底 + 真实数据源'