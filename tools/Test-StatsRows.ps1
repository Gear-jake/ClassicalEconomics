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
    # 【2026-10-18 清告警】原先"往原版城市窗口追加行"的整段实现是不可达代码（TryInstall 里 return; 之后），
    # 已按"重写期停用"的既定方向删除。契约随之改写 —— 从"必须正确打补丁"改为：
    #   **不许再给原版城市窗口打任何补丁**（城市信息由我们自己的「城市详情」窗口呈现）。
    # 上面 1)~4) 那四条血泪教训保留为历史记录（它们解释了为什么"不碰原版窗口"是正确选择）。
    if ($src -notmatch 'internal static void TryInstall\(\)') { $bad.Add('缺 TryInstall 入口') }
    if ($src -notmatch '重写期停用') { $bad.Add('必须保留停用原因说明（否则后人会以为是漏写）') }
    if ($src -notmatch 'return;') { $bad.Add('TryInstall 必须早退：不再给原版城市窗口打补丁') }
    if ($src -match 'AccessTools\.(Method|DeclaredMethod)\(typeof\(CityWindow\)') { $bad.Add('红线：不许再给原版城市窗口打补丁') }
    if ($src -match 'Harmony\.Patch') { $bad.Add('红线：不许再 Harmony 补丁原版窗口') }
    if ($src -match 'SetActive\(false\)') { $bad.Add('红线：出现 SetActive(false) 切换激活（会重入 showStatsRows ⇒ 栈溢出闪退）') }
    if ($src -notmatch 'UnrestConfig\.Instance\.SpecialtyEnabled') { $bad.Add('缺开关门控 specialty_enabled') }
    if ($src -notmatch 'SpecialtyCatalog\.Lookup' -or $src -notmatch 'CityEconomy\.Of') { $bad.Add('缺真实数据源') }
}
if (-not (Test-Path $reg)) { $bad.Add('PatchInstaller 缺失') } else {
    if ([System.IO.File]::ReadAllText($reg, $enc) -notmatch 'Patches\.PatchStatsRows\.TryInstall\(\)') { $bad.Add('未登记进 Registry ⇒ 从不安装') }
}
if ($bad.Count -gt 0) { foreach ($b in $bad) { Write-Host ("STATS_ROWS_FAIL: " + $b) }; Write-Host ("STATS_ROWS_RED: " + $bad.Count); exit 1 }
Write-Host 'STATS_ROWS_GREEN: 不再给原版城市窗口打补丁（早退 + 保留停用说明 + 无 AccessTools/Harmony 补丁 + 无 SetActive 重入红线）'

# ── 变异自证：把补丁加回去必须 RED ──
$mut = $src + "`n        var m = AccessTools.DeclaredMethod(typeof(CityWindow), ""showStatsRows""); Harmony.Patch(m, postfix: new HarmonyMethod(null));"
$mutBad = New-Object System.Collections.Generic.List[string]
if ($mut -notmatch 'internal static void TryInstall\(\)') { $mutBad.Add('缺 TryInstall 入口') }
if ($mut -match 'AccessTools\.(Method|DeclaredMethod)\(typeof\(CityWindow\)') { $mutBad.Add('红线：不许再给原版城市窗口打补丁') }
if ($mutBad.Count -eq 0) { Write-Host 'STATS_ROWS_RED: mutation patch-came-back did not turn RED (gate not sensitive)'; exit 1 }
Write-Host "MUTATION_RED_OK: patch-came-back -> $($mutBad[0])"
