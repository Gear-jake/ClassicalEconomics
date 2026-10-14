# Test-StatsRows.ps1 —— 城市行补丁契约（2026-10-14 整体重写，单一口径）
# 血泪教训（均为实机日志证实）：
#   1) 触发重入：在 showStatsRows 里调 updateStatsRows()（内部 SetActive(false→true)）会重入本方法 ⇒ 无限递归 ⇒ 闪退；
#   2) 追加的行默认【未激活】⇒ 原版已激活完所有行，没人管我们这行 ⇒ 永不渲染（日志：激活=False）；
#   3) 追加的行不参与已完成的布局 ⇒ 需 ForceRebuildLayoutImmediate 重排容器（纯布局，安全）；
#   4) 必须用 DeclaredMethod 取 CityWindow 自己的 showStatsRows，否则会挂到基类、代码永不执行。
$root = Split-Path -Parent $PSScriptRoot
$enc  = New-Object System.Text.UTF8Encoding($false)
$bad  = New-Object System.Collections.Generic.List[string]
$pf   = Join-Path $root 'Core\Patches\PatchStatsRows.cs'
$reg  = Join-Path $root 'Core\PatchInstaller.cs'
if (-not (Test-Path $pf)) { $bad.Add('补丁文件缺失') } else {
    $src = [System.IO.File]::ReadAllText($pf, $enc)
    if ($src -notmatch 'AccessTools\.DeclaredMethod\(typeof\(CityWindow\), "showStatsRows"\)') { $bad.Add('必须用 DeclaredMethod 取 CityWindow.showStatsRows（否则挂到基类、代码永不执行）') }
    if ($src -notmatch 'postfix: new HarmonyMethod') { $bad.Add('未使用 Postfix') }
    if ($src -match 'SetActive\(false\)') { $bad.Add('红线：出现 SetActive(false) 切换激活（会重入 showStatsRows ⇒ 栈溢出闪退）') }
    if ($src -notmatch 'rowC\.gameObject\.SetActive\(true\)') { $bad.Add('缺本行激活：追加的行默认未激活，不激活则永不渲染') }
    if ($src -notmatch 'ForceRebuildLayoutImmediate') { $bad.Add('缺容器重排：追加的行不参与已完成的布局') }
    if ($src -notmatch 'pLocalize') { $bad.Add('缺 pLocalize 显式填参') }
    if ($src -notmatch 'LM\.Get\(') { $bad.Add('缺 LM.Get 本地化兜底') }
    if ($src -notmatch 'UnrestConfig\.Instance\.SpecialtyEnabled') { $bad.Add('缺开关门控 specialty_enabled') }
    if ($src -notmatch 'SpecialtyCatalog\.Lookup' -or $src -notmatch 'CityEconomy\.Of') { $bad.Add('缺真实数据源') }
}
if (-not (Test-Path $reg)) { $bad.Add('PatchInstaller 缺失') } else {
    if ([System.IO.File]::ReadAllText($reg, $enc) -notmatch 'Patches\.PatchStatsRows\.TryInstall\(\)') { $bad.Add('未登记进 Registry ⇒ 从不安装') }
}
if ($bad.Count -gt 0) { foreach ($b in $bad) { Write-Host ("STATS_ROWS_FAIL: " + $b) }; Write-Host ("STATS_ROWS_RED: " + $bad.Count); exit 1 }
Write-Host 'STATS_ROWS_GREEN: DeclaredMethod + Postfix + 仅激活本行(禁 SetActive(false)) + 容器重排 + 开关门控 + 本地化兜底 + 真实数据源 + 已登记'