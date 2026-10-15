# Test-NoVanillaWindowTouch.ps1 —— 【2026-10-15 新增红线】
# 血泪教训（掩码二分实证）：只要给原版窗口的显示/行列表方法打 Harmony 补丁，
# 原版国家面板的城市列表就会点不动（装 bit1 或 bit8 即复现，两者都跳过即可点）。
# 因此红线：所有"面向原版窗口"的补丁，必须在 TryInstall 第一行就返回 —— 连补丁都不打。
$root = Split-Path -Parent $PSScriptRoot
$enc  = New-Object System.Text.UTF8Encoding($false)
$bad  = New-Object System.Collections.Generic.List[string]
function Get-Body([string]$path) {
    if (-not (Test-Path $path)) { return $null }
    $ls = [System.IO.File]::ReadAllLines($path, $enc)
    $i = -1; for ($q = 0; $q -lt $ls.Count; $q++) { if ($ls[$q] -match 'void TryInstall\(') { $i = $q; break } }
    if ($i -lt 0) { return '' }
    $b = -1; for ($q = $i; $q -lt $ls.Count; $q++) { if ($ls[$q].Trim() -eq '{') { $b = $q; break } }
    return ($ls[($b + 1)..([Math]::Min($ls.Count - 1, $b + 8))] -join "`n")
}
$w1 = Get-Body (Join-Path $root 'Core\KingdomWindowIntegration.cs')
$w2 = Get-Body (Join-Path $root 'Core\Patches\PatchStatsRows.cs')
if ($w1 -eq $null) { $bad.Add('缺 KingdomWindowIntegration.cs') } elseif ($w1 -notmatch 'return;') { $bad.Add('KingdomWindowIntegration.TryInstall 必须第一行就 return（不得给原版窗口打补丁）') }
if ($w2 -eq $null) { $bad.Add('缺 PatchStatsRows.cs') } elseif ($w2 -notmatch 'return;') { $bad.Add('PatchStatsRows.TryInstall 必须第一行就 return（不得给原版城市窗口打补丁）') }
$attr = Get-ChildItem (Join-Path $root 'Core') -Recurse -File -Filter '*.cs' -ErrorAction SilentlyContinue | Select-String -Pattern '^\s*\[HarmonyPatch' -Encoding UTF8
foreach ($a in $attr) { $bad.Add('禁止特性式补丁（会绕过 TryInstall 的停用开关）：' + (Split-Path $a.Path -Leaf) + ':' + $a.LineNumber) }
if ($bad.Count -gt 0) { foreach ($b in $bad) { Write-Host ('NO_VANILLA_WINDOW_FAIL: ' + $b) }; Write-Host ('NO_VANILLA_WINDOW_RED: ' + $bad.Count); exit 1 }
Write-Host 'NO_VANILLA_WINDOW_GREEN: 两个窗口补丁均不打补丁 + 无特性式补丁 ⇒ 不触碰原版窗口'