# Test-NoVanillaWindowTouch.ps1 —— 【2026-10-15 新增红线；2026-10-23 锚点升级】
# 血泪教训（掩码二分实证）：只要给原版窗口的显示/行列表方法打 Harmony 补丁，
# 原版国家面板的城市列表就会点不动（装 bit1 或 bit8 即复现，两者都跳过即可点）。
# 因此红线：所有"面向原版窗口"的补丁，必须在 TryInstall 第一行就返回 —— 连补丁都不打。
#
# 【2026-10-23 锚点升级（旧债 B4/B5）】原 `Core\Patches\PatchStatsRows.cs`（城市窗口统计行补丁）
# 已**整体删除**（含 Registry 条目与 docs/patches.md 章节）：
#   · 它自 2026-10-15 起 `TryInstall()` 首行就 `return;`（**从不安装**）⇒ 删前删后运行时行为一致；
#   · 城市窗口的"特产 / 控制力"信息现在只由我们自己的「城市详情」面板（`UI\CityPanelKit.cs`）呈现。
# 它当年承担的"不许给原版城市窗口打补丁"这条不变量，**不再依赖任何一个文件是否存在**，
# 升级为下面三条**通用断言**（这才是不变量本来的形状）：
#   A) 任何产品源码都不得出现原版窗口统计行方法名：`showStatRow` / `showStatsRows` / `updateStatsRows`；
#   B) 任何产品源码都不得把 `CityWindow` / `KingdomWindow` / `StatsWindow` 当作 Harmony 目标类型；
#   C) 只允许通过门控且按类型手动安装的 CityBorderMap 声明已批准的地图钩子。
# 末段带**变异自证**：A/B 各喂一个合成违规样例，必须全部报红 —— 否则新规则在空守。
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
# 注释先剥掉再判定，避免说明文字把门禁自己绊倒。
function Get-Code([string]$path) {
    $t = [System.IO.File]::ReadAllText($path, $enc)
    $t = [regex]::Replace($t, '(?s)/\*.*?\*/', '')
    return ($t -replace '(?m)//.*$', '')
}

# ===== 1) 仍然存在的那个"面向原版窗口"的入口必须首行 return =====
$w1 = Get-Body (Join-Path $root 'Core\KingdomWindowIntegration.cs')
if ($w1 -eq $null) { $bad.Add('缺 KingdomWindowIntegration.cs') } elseif ($w1 -notmatch 'return;') { $bad.Add('KingdomWindowIntegration.TryInstall 必须第一行就 return（不得给原版窗口打补丁）') }

# ===== 2) 通用断言 A/B（不依赖任何具体文件存在）=====
function Get-WindowTouchViolation([string]$rel, [string]$code) {
    # 【Wave6 · 2026-11-15】按帝盒 KingdomWindowPatch 的做法接管王国窗口统计行 —— 只放行这一个文件，并附三条硬约束。
    if ($rel -eq 'Core\Patches\PatchTechKingdomWindow.cs') {
        if ($code -notmatch 'TechKingdomWindowEnabled') { return ('王国窗口科技行必须由 TechKingdomWindowEnabled 开关门控：' + $rel) }
        if ($code -match 'updateStatsRows\b') { return ('王国窗口科技行不得调用 updateStatsRows（重入源）：' + $rel) }
        if ($code -notmatch 'HarmonyId') { return ('王国窗口科技行必须自带独立 HarmonyId：' + $rel) }
        return ''
    }
    # 三个真实名字都要拦：`showStatRow`（单行 API）、`showStatsRows`（CityWindow 那个方法）、`updateStatsRows`（重入源）
    if ($code -match 'showStatRow\b|showStatsRows\b|updateStatsRows\b') {
        return ('禁止触碰原版窗口统计行方法（showStatRow/showStatsRows/updateStatsRows）：' + $rel)
    }
    if ($code -match 'AccessTools\s*\.\s*(?:Method|DeclaredMethod|Property)\s*\(\s*typeof\s*\(\s*(?:CityWindow|KingdomWindow|StatsWindow)\b') {
        return ('禁止把原版窗口类型当作 Harmony 目标：' + $rel)
    }
    return ''
}
$productCs = @(Get-ChildItem -LiteralPath $root -Filter '*.cs' -File -Recurse -ErrorAction SilentlyContinue | Where-Object {
    $_.FullName -notmatch '[\\/](bin|obj|evidence|tools|release)[\\/]'
})
if ($productCs.Count -eq 0) { $bad.Add('通用断言无法执行：没找到任何产品 C# 源文件') }
foreach ($f in $productCs) {
    $rel = $f.FullName.Substring($root.Length + 1)
    $v = Get-WindowTouchViolation $rel (Get-Code $f.FullName)
    if ($v -ne '') { $bad.Add($v) }
}

# ===== 3) 仅允许地图类型在明确门控入口通过 PatchAll(Type) 安装 =====
$mapPath = 'Core\Map\CityBorderMap.cs'
$installerPath = 'Core\Map\SmoothBorderMapInstaller.cs'
$mapInstall = 'new\s+Harmony\("com\.classicaleconomics\.smoothborder\.map"\)\.PatchAll\(typeof\(CityBorderMap\)\);'
function Get-AttributeViolation([string]$rel, [string]$code) {
    if ($rel -eq $mapPath) {
        $code = [regex]::Replace($code, '\[HarmonyPatch\]\s*(?=internal static class CityBorderMap\b)', '')
        # Exact types and method names only. A future map hook requires an explicit review.
        $target = 'ZoneCalculator\s*,\s*(?:nameof\(ZoneCalculator\.(?:redrawZones|updateAnimationsAndSelections|clearCurrentDrawnZones)\)|"(?:applyMetaColorsToZone|applyMetaColorsToZoneFull|drawZoneClear)")|QuantumSpriteLibrary\s*,\s*nameof\(QuantumSpriteLibrary\.(?:drawCapturingZones|colorZones)\)|ActionLibrary\s*,\s*nameof\(ActionLibrary\.inspectCity\)'
        $code = [regex]::Replace($code, '\[Harmony(?:Prefix|Postfix)\s*,\s*HarmonyPatch\(typeof\((ZoneCalculator|QuantumSpriteLibrary|ActionLibrary)\),\s*(nameof\([^)]*\)|"[^"]*")(?=\s*[,\)])', {
            param($m)
            if (($m.Groups[1].Value + ', ' + $m.Groups[2].Value) -cmatch ('^(?:' + $target + ')$')) { return '[ReviewedMapHook' }
            return $m.Value
        })
    }
    if ($rel -eq $installerPath) { $code = [regex]::Replace($code, $mapInstall, '') }
    if ($code -match '\b(?:HarmonyPatch(?:Attribute)?|PatchAll(?:Uncategorized)?|CreateAndPatchAll|CreateClassProcessor)\b') {
        return ('禁止绕开登记或扩大类型限定补丁：' + $rel)
    }
    return ''
}
$installerCode = Get-Code (Join-Path $root $installerPath)
$mapGuard = 'if\s*\(cfg == null \|\| !cfg\.SmoothBorderEnabled\)\s*\{[^}]*\breturn;\s*\}\s*if\s*\(EconomyMod\.Core\.Compat\.FirstPersonProbe\.InFirstPersonMode\(\)\)\s*\{[^}]*\breturn;\s*\}\s*'
if ([regex]::Matches($installerCode, $mapInstall).Count -ne 1 -or $installerCode -notmatch ($mapGuard + $mapInstall)) {
    $bad.Add('地图特性式补丁必须只通过经过配置与第一人称门控的类型限定安装')
}
foreach ($f in $productCs) {
    $rel = $f.FullName.Substring($root.Length + 1)
    $v = Get-AttributeViolation $rel (Get-Code $f.FullName)
    if ($v -ne '') { $bad.Add($v) }
}

# ===== 【2026-10-16 §5.4 细化】允许"只读监听原版窗口"，禁止任何形态的原版窗口改动 =====
# 两个侧面板（城市/王国）走的是原版**自带查询口** + 只读选中目标：
#   · 不得出现 Harmony（打补丁就是"触碰"的第一步，掩码实证过）；
#   · 不得引用原版窗口类型（CityWindow / KingdomWindow / StatsWindow）；
#   · 必须真的在读选中目标（否则"只读监听"是空话）；
#   · 城市面板的显示条件必须绑"原版城市窗口是否在展示"。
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
Write-Host 'NO_VANILLA_WINDOW_GREEN: 无任何源码触碰原版窗口（通用断言：禁统计行方法名 / 禁把原版窗口类型当 Harmony 目标 / 特性式补丁仅允许门控后的地图钩子；KingdomWindowIntegration 首行 return）+ 两个侧面板只读查询 ScrollWindow（不驱动原版窗口）'

# ── 变异自证：新规则必须能变红（否则等于空守）──
$mutations = @(
    @{ Name = 'stat-row-method-came-back'; Rel = 'Core\Patches\X.cs'; Code = 'string rowMethod = "showStatsRows";' },
    @{ Name = 'stat-row-name-invoked';     Rel = 'Core\Patches\X.cs'; Code = 'window.updateStatsRows();' },
    @{ Name = 'city-window-as-harmony-target'; Rel = 'Core\Patches\X.cs'; Code = 'var m = AccessTools.Method(typeof(CityWindow), "create");' },
    @{ Name = 'kingdom-window-as-harmony-target'; Rel = 'Core\Patches\X.cs'; Code = 'var p = AccessTools.Property(typeof(KingdomWindow), "meta_object");' }
)
foreach ($mu in $mutations) {
    if ((Get-WindowTouchViolation $mu.Rel $mu.Code) -eq '') {
        Write-Host ('NO_VANILLA_WINDOW_RED: mutation ' + $mu.Name + ' did not turn RED (gate not sensitive)')
        exit 1
    }
    Write-Host ('MUTATION_RED_OK: ' + $mu.Name + ' -> ' + (Get-WindowTouchViolation $mu.Rel $mu.Code))
}
$attrMutations = @(
    @{ Name = 'outside-map-attribute'; Rel = 'Core\Patches\X.cs'; Code = '[HarmonyPatch] class X {}' },
    @{ Name = 'window-target-in-map'; Rel = $mapPath; Code = '[HarmonyPrefix, HarmonyPatch(typeof(CityWindow), "OnEnable")]' },
    @{ Name = 'unapproved-map-method'; Rel = $mapPath; Code = '[HarmonyPrefix, HarmonyPatch(typeof(ZoneCalculator), "update")]' },
    @{ Name = 'assembly-patch-all'; Rel = $installerPath; Code = 'new Harmony("com.classicaleconomics.smoothborder.map").PatchAll();' },
    @{ Name = 'unregistered-map-patch-all'; Rel = 'Core\Patches\X.cs'; Code = 'new Harmony("com.classicaleconomics.smoothborder.map").PatchAll(typeof(CityBorderMap));' }
)
foreach ($mu in $attrMutations) {
    $v = Get-AttributeViolation $mu.Rel $mu.Code
    if ($v -eq '') { throw ('NO_VANILLA_WINDOW_RED: mutation did not turn RED: ' + $mu.Name) }
    Write-Host ('MUTATION_RED_OK: ' + $mu.Name + ' -> ' + $v)
}
Write-Host ("NO_VANILLA_WINDOW_OK: green anchors + {0} mutations RED" -f ($mutations.Count + $attrMutations.Count))
exit 0
