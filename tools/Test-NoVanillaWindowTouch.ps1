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

# ===== 【2026-10-16 §5.4 细化】允许"只读监听原版窗口"，禁止任何形态的原版窗口改动 =====
# 两个侧面板（城市/王国）走的是原版**自带查询口** + 只读选中目标：
#   · 不得出现 Harmony（打补丁就是"触碰"的第一步，掩码实证过）；
#   · 不得引用原版窗口类型（CityWindow / KingdomWindow / StatsWindow）；
#   · 必须真的在读选中目标（否则"只读监听"是空话）；
#   · 城市面板的显示条件必须绑"原版城市窗口是否在展示"。
# 注释先剥掉再判定，避免说明文字把门禁自己绊倒。
function Get-Code([string]$path) {
    $t = [System.IO.File]::ReadAllText($path, $enc)
    $t = [regex]::Replace($t, '(?s)/\*.*?\*/', '')
    return ($t -replace '(?m)//.*$', '')
}
$sidePanels = @(
    @{ Name = '城市侧面板'; Path = 'UI\CitySidePanel.cs'; Need = 'SelectedMetas\.selected_city'; Trigger = 'IsCityWindowOpen' },
    @{ Name = '王国侧面板'; Path = 'UI\KingdomSidePanel.cs'; Need = 'SelectedMetas\.selected_kingdom'; Trigger = 'IsKingdomWindowOpen' },
    @{ Name = '只读探测';   Path = 'UI\VanillaWindowProbe.cs'; Need = 'isCurrentWindow'; Trigger = 'IdCity' }
)
foreach ($sp in $sidePanels) {
    $full = Join-Path $root $sp.Path
    if (-not (Test-Path $full)) { $bad.Add('缺 ' + $sp.Path + '（' + $sp.Name + '）'); continue }
    $code = Get-Code $full
    if ($code -match 'Harmony') { $bad.Add($sp.Name + ' 不得使用 Harmony（只读监听必须走轮询/查询，不许打补丁）') }
    if ($code -match '\bCityWindow\b|\bKingdomWindow\b|\bStatsWindow\b') { $bad.Add($sp.Name + ' 不得引用原版窗口类型（红线：原版窗口零接触）') }
    if ($code -notmatch $sp.Need) { $bad.Add($sp.Name + ' 必须只读监听 ' + $sp.Need) }
    if ($code -notmatch $sp.Trigger) { $bad.Add($sp.Name + ' 必须绑定 ' + $sp.Trigger) }
    # 【只读契约】ScrollWindow 只许出现 isCurrentWindow / isWindowActive 两个查询；
    # 任何"驱动原版窗口"的调用（打开/关闭/移动/排队）一律禁止。
    $drive = @('showWindow', 'hideAllEvent', 'moveAllToLeftAndRemove', 'moveAllToRightAndRemove',
               'clickHide', 'clickCloseButton', 'queueWindow', 'setActive', 'forceShow', 'showSameWindow')
    foreach ($d in $drive) {
        if ($code -match ('ScrollWindow\s*\.\s*' + $d + '\b')) {
            $bad.Add($sp.Name + ' 禁止调用 ScrollWindow.' + $d + '（只读查询，不得驱动原版窗口）')
        }
    }
    foreach ($m in [regex]::Matches($code, '\bScrollWindow\s*\.\s*([A-Za-z_][A-Za-z0-9_]*)')) {
        $member = $m.Groups[1].Value
        if ($member -ne 'isCurrentWindow' -and $member -ne 'isWindowActive') {
            $bad.Add($sp.Name + ' 只允许 ScrollWindow.isCurrentWindow / isWindowActive，发现：' + $member)
        }
    }
}

if ($bad.Count -gt 0) { foreach ($b in $bad) { Write-Host ('NO_VANILLA_WINDOW_FAIL: ' + $b) }; Write-Host ('NO_VANILLA_WINDOW_RED: ' + $bad.Count); exit 1 }
Write-Host 'NO_VANILLA_WINDOW_GREEN: 两个窗口补丁均不打补丁 + 无特性式补丁 + 两个侧面板只读查询 ScrollWindow（不驱动原版窗口）⇒ 不触碰原版窗口'