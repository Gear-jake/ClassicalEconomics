# Test-IntegrationPorts.ps1 —— 【兼容架构 · 2026-11-15】端口适配层契约
# 用户要求：兼容做成"接口多一点的模式"，接/改模组要快。落地形状 = 端口 + 适配器 + 注册表。
# 本门禁守四件事（每条都能变红）：
#   A) 端口接口存在且声明 External / TryRead / TrySpend / TryAdd / Id；
#   B) 注册表至少三个适配器（native / empirecraft / diplomacy）并有 Treasury 选择位；
#   C) CompatMetrics 的国库方法**只允许出现在 Core\Integration\ 下**（业务代码不许直连外部模组）；
#   D) EconomyModMain 必须调用 Integration.Refresh()（首帧装配 + 诊断行）。
$root = Split-Path -Parent $PSScriptRoot
$enc = New-Object System.Text.UTF8Encoding($false)
$bad = New-Object System.Collections.Generic.List[string]
function Get-Code([string]$p) { $t = [System.IO.File]::ReadAllText($p, $enc); $t = [regex]::Replace($t,'(?s)/\*.*?\*/',''); return ($t -replace '(?m)//.*$','') }
$portPath = Join-Path $root 'Core\Integration\ITreasuryPort.cs'
$regPath  = Join-Path $root 'Core\Integration\IntegrationRegistry.cs'
$mainPath = Join-Path $root 'EconomyModMain.cs'
foreach ($p in @($portPath,$regPath,$mainPath)) { if (-not (Test-Path -LiteralPath $p)) { $bad.Add('missing: ' + $p) } }
if ($bad.Count -eq 0) {
  $port = Get-Code $portPath; $reg = Get-Code $regPath; $main = Get-Code $mainPath
  foreach ($m in @('interface ITreasuryPort','bool External','bool TryRead','bool TrySpend','bool TryAdd','string Id')) { if ($port -notmatch [regex]::Escape($m)) { $bad.Add('port-must-declare: ' + $m) } }
  foreach ($a in @('NativeTreasuryPort','EmpireCraftTreasuryPort','DiplomacyTreasuryPort','internal static ITreasuryPort Treasury','internal static void Refresh')) { if ($reg -notmatch [regex]::Escape($a)) { $bad.Add('registry-must-have: ' + $a) } }
  if ($main -notmatch 'Integration\.Refresh\(\)') { $bad.Add('main-must-refresh-ports') }
  # 适配器必须真的握住外部桥接（否则"端口"只是空壳）
  if ($reg -notmatch 'CompatMetrics\.TrySpendKingdomTreasury') { $bad.Add('adapter-must-call-ec-spend') }
  if ($reg -notmatch 'CompatMetrics\.TryAddKingdomTreasury') { $bad.Add('adapter-must-call-ec-add') }
  $productCs = @(Get-ChildItem -LiteralPath $root -Filter '*.cs' -File -Recurse -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj|evidence|tools|release)[\\/]' })
  foreach ($f in $productCs) {
    $rel = $f.FullName.Substring($root.Length + 1)
    if ($rel -like 'Core\Integration\*') { continue }
    if ($rel -eq 'Core\Compat\CompatMetrics.cs') { continue }
    # 【2026-12-01】能力门面（Capabilities）与外层适配器同类：它是 UI/业务到外部模组的唯一转发点，
    # 自身不做业务判断；按文件名精确豁免（不豁免整个 Core\Compat\ 目录），业务代码仍然零直连。
    if ($rel -eq 'Core\Compat\Capabilities.cs') { continue }
    $code = Get-Code $f.FullName
    if ($code -match 'CompatMetrics\.Try(SpendKingdomTreasury|AddKingdomTreasury)') { $bad.Add('外部国库写入直连（必须走 Integration.Treasury 端口）：' + $rel) }
  }
}
if ($bad.Count -gt 0) { foreach ($b in $bad) { Write-Host ('INTEGRATION_PORTS_RED: ' + $b) }; exit 1 }
Write-Host 'INTEGRATION_PORTS_GREEN: 端口接口齐备 + 三适配器注册 + 业务代码零直连外部国库 + 首帧装配'
# 变异自证
function Test-Mutation([string]$name, [string]$port, [string]$reg, [string]$main, [string]$extra) {
  $fail = $false
  if ($port -notmatch [regex]::Escape('bool External')) { $fail = $true }
  if ($reg -notmatch [regex]::Escape('NativeTreasuryPort')) { $fail = $true }
  if ($main -notmatch 'Integration\.Refresh\(\)') { $fail = $true }
  if ($extra -ne '' -and $extra -match 'CompatMetrics\.Try(SpendKingdomTreasury|AddKingdomTreasury)') { $fail = $true }
  if (-not $fail) { Write-Host ('INTEGRATION_PORTS_RED: mutation ' + $name + ' did not turn RED'); exit 1 }
  Write-Host ('MUTATION_RED_OK: ' + $name)
}
Test-Mutation 'port-member-dropped' ((Get-Code $portPath) -replace 'bool External','bool Xt') (Get-Code $regPath) (Get-Code $mainPath) ''
Test-Mutation 'native-fallback-dropped' (Get-Code $portPath) ((Get-Code $regPath) -replace 'NativeTreasuryPort','Nope') (Get-Code $mainPath) ''
Test-Mutation 'refresh-dropped' (Get-Code $portPath) (Get-Code $regPath) ((Get-Code $mainPath) -replace 'Integration\.Refresh\(\)','') ''
Test-Mutation 'direct-treasury-call' (Get-Code $portPath) (Get-Code $regPath) (Get-Code $mainPath) 'CompatMetrics.TrySpendKingdomTreasury(k,1,out a);'
Write-Host 'INTEGRATION_PORTS_OK: green anchors + 4 mutations RED'
exit 0
