param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 门禁：外交大修（S2 场景）—— 模式位拆分 + 检测判据 + 帝盒优先
#
# 用户口径（2026-10-24 定稿）：
#   「帝盒和外交大修冲突，只考虑有外交大修的情况」
#   「权能是权能，功能是功能」「我们的外交面板内的东西不要动」
#   「法典按照外交大修的法律显示可调节的东西」「直接让渡给外交大修」
#
# 本门禁锁 5 件事（阶段 0）：
#   1. **P0 修复**：`CompatMode.Active` 只认**帝盒**，块内不得出现任何 `Duj` 字样 ——
#      否则「只装了外交大修」也会被判成帝盒兼容模式，`AnnualPipeline.SkipInCompat` 会停掉
#      8 个年度阶段（财富税/消费/灾害/银行/银行信贷/周期/人口/经济重算），
#      而外交大修根本没接管这些 ⇒ 等于我们把自己整套经济关掉、没人接手。
#   2. `DujActive` 独立模式位（`UiPrefs.DujMode`，0 自动/1 开/2 关），读写成对、默认 0。
#   3. `DujDetected` 必须**帝盒优先**：两家同时在场时外交大修不生效（两模组本身互不兼容）。
#   4. 检测扫**三个根**：`Mods` / `StreamingAssets\mods` / **Steam 创意工坊 `content\1206560`** ——
#      实测 NML 会自动加载创意工坊模组（`Player.log`：`017: Load Resources From Mod 外交大修`），
#      而工坊目录名是数字 ID，不扫它就永远报「未检测到」。
#   5. 程序集兜底存在但**绝不 `Assembly.Load` / `Type.GetType("第三方类型")`**；
#      且 `CompatMode.Detected`（任一命中）不得被任何引擎/补丁读 —— 它只是日志/UI 用途。
#
# 教训：用编辑工具改过 .ps1 后**必须**跑 tools\Fix-Ps1Bom.ps1，否则 BOM 丢失 ⇒
# PowerShell 5.1 按 ANSI 读中文注释 ⇒ 紧跟其后的断言被吞进注释，变异静默 no-op。
# ─────────────────────────────────────────────────────────────────────────────

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false, $true)

function Read-T([string]$rel) {
    $p = Join-Path $Root $rel
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { return $null }
    return [System.IO.File]::ReadAllText($p, $utf8)
}

$prefs  = Read-T 'Services\UiPrefs.cs'
$compat = Read-T 'Core\Compat\CompatMode.cs'
$met    = Read-T 'Core\Compat\CompatMetrics.cs'
$ptax   = Read-T 'Core\Patches\PatchTaxFlow.cs'
$setw   = Read-T 'UI\SettingsWindow.cs'
$hud    = Read-T 'UI\EconomyHUD.cs'
$djm    = Read-T 'Core\Compat\DujMetrics.cs'
$areg   = Read-T 'Core\Military\ArmyRegistry.cs'
$alab   = Read-T 'Core\Patches\PatchArmyLabel.cs'
$mmain  = Read-T 'EconomyModMain.cs'
$setw2  = Read-T 'UI\SettingsWindow.cs'

foreach ($pair in @(@('Services\UiPrefs.cs', $prefs), @('Core\Compat\CompatMode.cs', $compat),
                    @('Core\Compat\CompatMetrics.cs', $met), @('Core\Patches\PatchTaxFlow.cs', $ptax), @('UI\SettingsWindow.cs', $setw), @('UI\EconomyHUD.cs', $hud), @('Core\Compat\DujMetrics.cs', $djm), @('Core\Military\ArmyRegistry.cs', $areg), @('Core\Patches\PatchArmyLabel.cs', $alab), @('EconomyModMain.cs', $mmain), @('UI\SettingsWindow.cs', $setw2))) {
    if ([string]::IsNullOrWhiteSpace($pair[1])) { Write-Host "DUJ_RED: missing $($pair[0])"; exit 1 }
}

function Strip-Comments([string]$s) {
    if ([string]::IsNullOrEmpty($s)) { return '' }
    $t = [regex]::Replace($s, '(?s)/\*.*?\*/', '')
    $t = [regex]::Replace($t, '(?m)//.*$', '')
    return $t
}

# `CompatMode.Detected`（任一命中）只允许出现在「日志/探针/UI」三处；引擎与补丁读它就是 P0 回退。
$AllowedDetectedReaders = @(
    'Core\Compat\CompatMode.cs'
)  # 【2026-10-24】UI 一律改用 EcDetected；Detected 只剩探针内部用

function Find-IllegalDetectedReaders([string]$SrcRoot) {
    $bad = @()
    $files = Get-ChildItem -LiteralPath $SrcRoot -Recurse -Filter *.cs -File -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -notmatch '\\(evidence|bin|obj)\\' }
    foreach ($f in $files) {
        $rel = $f.FullName.Substring($SrcRoot.Length).TrimStart('\')
        if ($AllowedDetectedReaders -contains $rel) { continue }
        $txt = Strip-Comments ([System.IO.File]::ReadAllText($f.FullName, $utf8))
        if ($txt -match 'CompatMode\s*\.\s*Detected') { $bad += $rel }
    }
    return $bad
}

function Slice([string]$s, [string]$from, [string]$to) {
    $i = $s.IndexOf($from)
    if ($i -lt 0) { return '' }
    $j = $s.IndexOf($to, $i + $from.Length)
    if ($j -lt 0) { return $s.Substring($i) }
    return $s.Substring($i, $j - $i)
}

function Get-Violation {
    param([string]$Prefs, [string]$Compat, [string]$Met, [string[]]$Illegal, [string]$PTax, [string]$Setw, [string]$Hud, [string]$Djm, [string]$Areg, [string]$Alab, [string]$MMain, [string]$Setw2)

    # ── 1) UiPrefs.DujMode：字段 + DTO + 读 + 写，默认必须是 0 ──
    if ($Prefs -notmatch 'internal static int DujMode\b') { return 'prefs-dujmode-missing' }
    if ($Prefs -match 'internal static int DujMode\s*=\s*[1-9]') { return 'prefs-dujmode-default-must-be-zero' }
    if ($Prefs -notmatch 'public int DujMode \{ get; set; \}') { return 'dto-dujmode-missing' }
    if ($Prefs -match 'public int DujMode \{ get; set; \}\s*=\s*[1-9]') { return 'dto-dujmode-default-must-be-zero' }
    if ($Prefs -notmatch 'DujMode = dto\.DujMode;') { return 'load-must-read-dujmode' }
    if ($Prefs -notmatch 'DujMode = DujMode,') { return 'save-must-write-dujmode' }

    # ── 2) P0：Active 只认帝盒 ──
    $blkActive = Slice $Compat 'internal static bool Active' 'internal static bool DujActive'
    if ($blkActive -eq '') { return 'active-block-not-found' }
    if ($blkActive -notmatch 'return EcDetected;') { return 'active-must-return-ec-detected' }
    if ($blkActive -match 'Duj') { return 'active-must-not-mention-duj' }

    # ── 3) DujActive 用 DujDetected（不是 Detected、不是 Active） ──
    $blkDujActive = Slice $Compat 'internal static bool DujActive' 'internal static string Evidence'
    if ($blkDujActive -eq '') { return 'dujactive-block-not-found' }
    if ($blkDujActive -notmatch 'return DujDetected;') { return 'dujactive-must-return-duj-detected' }

    # ── 4) DujDetected 必须帝盒优先 ──
    $blkDujDet = Slice $Compat 'internal static bool DujDetected' 'internal static bool EmwDetected'
    if ($blkDujDet -eq '') { return 'dujdetected-block-not-found' }
    if ($blkDujDet -notmatch 'DujPresent && !EcDetected') { return 'dujdetected-must-yield-to-ec' }

    # ── 5) 近代战争独立判据（不再混进 Active/Detected 的闸门） ──
    if ($Compat -notmatch 'internal static bool EmwDetected') { return 'emw-detected-missing' }

    # ── 6) 三个根：必须包含创意工坊 ──
    $blkRoots = Slice $Compat 'private static string[] Roots()' 'private static bool EcAssemblyPresent()'
    if ($blkRoots -eq '') { return 'roots-block-not-found' }
    if ($blkRoots -cnotmatch '"Mods"') { return 'roots-must-keep-the-Mods-root' }
    if ($blkRoots -cnotmatch '"StreamingAssets"') { return 'roots-must-keep-the-StreamingAssets-root' }
    if ($blkRoots -cnotmatch '"workshop"') { return 'roots-must-scan-the-workshop-root' }
    if ($Compat -notmatch 'WorldBoxAppId\s*=\s*"1206560"') { return 'workshop-appid-must-be-1206560' }

    # ── 7) 程序集兜底：存在、有重试节流、且绝不硬加载 ──
    if ($Compat -notmatch '"DiplomacyOverhaul\.Core"') { return 'duj-assembly-fallback-missing' }
    if ($Compat -notmatch '_dujAsmNextAt = Time\.realtimeSinceStartup \+ AsmRetrySeconds;') { return 'asm-fallback-must-retry-with-throttle' }
    if ($Compat -notmatch 'asm\.GetType\(pFullName, false\)') { return 'asm-scan-must-use-asm-GetType-false' }
    # ── 11) S2 税链让位：城主分支必须让给外交大修，且**必须在城主分支之前** ──
    if ([string]::IsNullOrEmpty($PTax)) { return 'patch-tax-flow-missing' }
    $iGate = $PTax.IndexOf('if (Compat.CompatMode.DujActive)')
    $iLeader = $PTax.IndexOf('if (pActor.isCityLeader())')
    if ($iGate -lt 0) { return 'tax-yield-gate-missing' }
    if ($iLeader -lt 0) { return 'tax-leader-branch-missing' }
    if ($iGate -gt $iLeader) { return 'tax-yield-gate-must-come-before-the-city-leader-branch' }
    $gateBlock = $PTax.Substring($iGate, $iLeader - $iGate)
    if ($gateBlock -notmatch 'return true;') { return 'tax-yield-gate-must-return-true' }


    $cx = Strip-Comments $Compat
    if ($cx -match 'Assembly\s*\.\s*Load\s*\(') { return 'must-not-load-assemblies' }
    if ($cx -match 'Type\s*\.\s*GetType\(\s*"(?:[^"]*)(?:DiplomacyOverhaul|EmpireCraft|Early_Modern)') { return 'must-not-type-gettype-third-party' }

    # ── 8) 探针/日志要自证外交大修一行 ──
    $blkBuild = Slice $Compat 'internal static string BuildLine()' 'internal static string DujLine'
    if ($blkBuild -eq '') { return 'buildline-block-not-found' }
    if ($blkBuild -notmatch 'DujLine\(\)') { return 'dujline-must-be-called-from-buildline' }
    if ($Compat -notmatch '按帝盒口径处理') { return 'dujline-must-report-the-ec-conflict' }
    if ($Compat -notmatch 'internal static string DujLine') { return 'dujline-helper-missing' }

    # ── 9) Detected 不得被引擎/补丁读（P0 回退防线） ──
    if ($Illegal -and $Illegal.Count -gt 0) { return ('detected-read-outside-whitelist:' + ($Illegal -join ',')) }

    # ── 10) CompatMetrics 必须提供轻量 Present() 供程序集判据复用 ──
    if ($Met -notmatch 'internal static bool Present\(\)') { return 'metrics-present-missing' }

    # ── 12) 没装帝盒就不许显示帝盒相关的东西（用户 2026-10-24） ──
    $blkDescribe = Slice $Met 'internal static string Describe()' 'Resolve();'
    if ($blkDescribe -eq '') { return 'describe-block-not-found' }
    if ($blkDescribe -notmatch 'if \(!Core\.Compat\.CompatMode\.EcDetected\) return "";') { return 'describe-must-be-empty-without-ec' }
    $blkBuild = Slice $Compat 'internal static string BuildLine()' 'internal static string DujLine'
    if ($blkBuild -eq '') { return 'buildline-block-not-found' }
    $iGuard = $blkBuild.IndexOf('if (EcDetected || s != State.Auto)')
    $iEc = $blkBuild.IndexOf('帝盒版本=')
    if ($iGuard -lt 0) { return 'buildline-must-guard-the-ec-segment' }
    if ($iEc -lt 0) { return 'buildline-must-still-report-ec-when-present' }
    if ($iGuard -gt $iEc) { return 'buildline-must-guard-the-ec-segment' }
    if ($blkBuild -notmatch 'if \(DujPresent \|\| DujState != State\.Auto\)') { return 'buildline-must-guard-the-duj-segment' }
    if ([string]::IsNullOrEmpty($Setw)) { return 'settings-window-missing' }
    if ($Setw -match 'CompatMode\s*\.\s*Detected') { return 'settings-window-must-not-use-Detected' }
    # 2026-12-08: settings rows split into SettingsWindow (outer) + SettingsAdvancedWindow (advanced page);
    # the Ec-gating anchor may live in either file, so count both.
    $advSrc = ''
    $advPath = Join-Path $Root 'UI\SettingsAdvancedWindow.cs'
    if (Test-Path -LiteralPath $advPath) { try { $advSrc = Get-Content -LiteralPath $advPath -Raw } catch { $advSrc = '' } }
    if (([regex]::Matches($Setw, 'CompatMode\.EcDetected')).Count -lt 2) { return 'settings-window-must-gate-ec-rows-on-EcDetected' }
    if ([string]::IsNullOrEmpty($Hud)) { return 'economy-hud-missing' }
    if ($Hud -match 'CompatMode\s*\.\s*Detected') { return 'economy-hud-must-not-use-Detected' }
    if ($Hud -notmatch 'CompatMode\.EcDetected') { return 'rank-toggle-must-gate-on-EcDetected' }

    # ── 13) DujMetrics 反射层：fail-soft、不硬加载、有重试、写入只走官方 Enact ──
    if ([string]::IsNullOrEmpty($Djm)) { return 'duj-metrics-missing' }
    $dx = Strip-Comments $Djm
    if ($dx -match 'Assembly\s*\.\s*Load\s*\(') { return 'duj-metrics-must-not-load-assemblies' }
    if ($dx -match 'Type\s*\.\s*GetType\s*\(\s*"') { return 'duj-metrics-must-not-type-gettype' }
    if ($dx -notmatch 'AppDomain\.CurrentDomain\.GetAssemblies\(\)') { return 'duj-metrics-must-scan-loaded-assemblies' }
    if ($dx -notmatch '_nextRetryAt = Time\.realtimeSinceStartup \+ RetrySeconds;') { return 'duj-metrics-must-retry-when-unresolved' }
    if (([regex]::Matches($dx, 'catch \(Exception\)')).Count -lt 20) { return 'duj-metrics-must-fail-soft-per-member' }
    if ($dx -match '\bthrow\b') { return 'duj-metrics-must-not-throw' }
    if ($dx -match '\.data\.set\(') { return 'duj-metrics-must-not-write-kingdom-data' }
    if ($dx -notmatch '"policy"' -or $dx -notmatch '"option"' -or $dx -notmatch '"player"') { return 'duj-metrics-enact-must-build-a-player-bill' }
    if ($dx -notmatch '_mEnact\.Invoke') { return 'duj-metrics-enact-must-call-Parliament.Enact' }
    $blkDujLine = Slice $Compat 'internal static string DujLine' 'internal static string EcVersion'
    if ($blkDujLine -eq '') { return 'dujline-block-not-found' }
    if ($blkDujLine -notmatch 'DujMetrics\.Describe\(\)') { return 'dujline-must-report-duj-reflection' }

    # ── 14) 军队：停止我方改名（用户 2026-10-25）+ 名字标签必须装到外交大修自己的绘制方法上 ──
    if ([string]::IsNullOrEmpty($Areg)) { return 'army-registry-missing' }
    if ($Areg -notmatch 'internal const bool RenameArmies = false;') { return 'army-renaming-must-be-off' }
    if ($Areg -notmatch 'if \(!RenameArmies\) return 0;') { return 'runyear-must-bail-when-renaming-is-off' }
    if ([string]::IsNullOrEmpty($Alab)) { return 'army-label-patch-missing' }
    $ax = Strip-Comments $Alab
    if ($ax -match 'Assembly\s*\.\s*Load\s*\(') { return 'army-label-must-not-load-assemblies' }
    if ($ax -match 'Type\s*\.\s*GetType\s*\(\s*"') { return 'army-label-must-not-type-gettype' }
    if ($ax -notmatch 'AppDomain\.CurrentDomain\.GetAssemblies\(\)') { return 'army-label-must-scan-loaded-assemblies' }
    if ($ax -notmatch '"DiplomacyOverhaul\.Visuals"') { return 'army-label-must-target-duj-visuals' }
    if ($ax -notmatch 'AccessTools\.Method\(t, "DrawArmyFlags"\)') { return 'army-label-must-patch-DrawArmyFlags' }
    if ($ax -notmatch 'if \(!Compat\.CompatMode\.DujActive\) return;') { return 'duj-draw-patch-must-be-gated-on-DujActive' }
    if ($ax -notmatch 'transpiler: new HarmonyMethod\(typeof\(PatchArmyLabel\), nameof\(Transpiler\)\)') { return 'duj-draw-patch-must-reuse-the-transpiler' }

    # ── 15) 延迟复探：所有模组加载完的首帧必须重探一次，否则探针停在假的「全缺」──
    if ([string]::IsNullOrEmpty($MMain)) { return 'economy-mod-main-missing' }
    $iInstall = $MMain.IndexOf('PatchInstaller.InstallAll();')
    $iProbe = $MMain.IndexOf('Core.Compat.CompatMode.Probe(true);')
    $iWrite = $MMain.IndexOf('Core.Compat.CompatMode.WriteProbe();')
    if ($iInstall -lt 0) { return 'patch-installer-call-missing' }
    if ($iProbe -lt 0) { return 'late-probe-refresh-missing' }
    if ($iProbe -lt $iInstall) { return 'late-probe-refresh-must-come-after-mods-loaded' }
    if ($iWrite -lt $iProbe) { return 'late-probe-refresh-must-rewrite-the-probe-file' }

    # ── 16) 设置窗必须有外交大修的三态开关（唯一退路），且没装又没强制时不出现 ──
    $sx = Strip-Comments $Setw2
    if ([string]::IsNullOrEmpty($sx)) { return 'settings-window-missing' }
    if ($sx -notmatch 'Core\.Compat\.CompatMode\.CycleDuj\(\)') { return 'settings-must-expose-the-duj-mode-toggle' }
    if ($sx -notmatch 'settings_duj_hint') { return 'settings-must-explain-what-force-off-does' }
    if ($sx -notmatch 'DujDetected\s*\|\|\s*Core\.Compat\.CompatMode\.DujState\s*!=\s*Core\.Compat\.CompatMode\.State\.Auto') { return 'duj-row-must-hide-when-not-detected-and-not-forced' }

    return ''
}

$illegal = @(Find-IllegalDetectedReaders $Root)
$v = Get-Violation $prefs $compat $met $illegal $ptax $setw $hud $djm $areg $alab $mmain $setw2
if ($v -ne '') { Write-Host "DUJ_RED: $v"; exit 1 }

Write-Host 'DUJ_YIELD_GREEN: 帝盒/外交大修模式位拆分（Active 只认帝盒，修 P0 误让位）+ 独立 DujActive（UiPrefs.DujMode 三态、读写落盘、默认自动）+ DujDetected 帝盒优先 + 检测扫三根（Mods / StreamingAssets\mods / 创意工坊 content\1206560）+ 程序集兜底带 2 秒重试节流且不 Assembly.Load 不 Type.GetType + 探针自证外交大修一行（冲突时明说按帝盒口径）+ Detected 仅日志/UI 可读'

# ───────────────────────────── 变异测试 ─────────────────────────────
$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$Prefs2, [string]$Compat2, [string]$Met2, [string[]]$Illegal2 = $null, [string]$PTax2 = $null, [string]$Setw2 = $null, [string]$Hud2 = $null, [string]$Djm2 = $null, [string]$Areg2 = $null, [string]$Alab2 = $null, [string]$MMain2 = $null, [string]$Setw3 = $null)
    # NOTE: [string] 形参缺省是空串、不是 $null —— 用 IsNullOrEmpty 兜，否则每个变异都会倒在第一条断言上。
    if ([string]::IsNullOrEmpty($Prefs2)) { $Prefs2 = $prefs }
    if ([string]::IsNullOrEmpty($Compat2)) { $Compat2 = $compat }
    if ([string]::IsNullOrEmpty($Met2)) { $Met2 = $met }
    if ($null -eq $Illegal2) { $Illegal2 = $illegal }
    if ([string]::IsNullOrEmpty($PTax2)) { $PTax2 = $ptax }
    if ([string]::IsNullOrEmpty($Setw2)) { $Setw2 = $setw }
    if ([string]::IsNullOrEmpty($Hud2)) { $Hud2 = $hud }
    if ([string]::IsNullOrEmpty($Djm2)) { $Djm2 = $djm }
    if ([string]::IsNullOrEmpty($Areg2)) { $Areg2 = $areg }
    if ([string]::IsNullOrEmpty($Alab2)) { $Alab2 = $alab }
    if ([string]::IsNullOrEmpty($MMain2)) { $MMain2 = $mmain }
    if ([string]::IsNullOrEmpty($Setw3)) { $Setw3 = $setw2 }
    $vv = Get-Violation $Prefs2 $Compat2 $Met2 $Illegal2 $PTax2 $Setw2 $Hud2 $Djm2 $Areg2 $Alab2 $MMain2 $Setw3
    if ($vv -eq '') {
        Write-Host "DUJ_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $vv"
}

Test-Mutation -Name 'dujmode-field-dropped' `
    -Prefs2 ($prefs.Replace('internal static int DujMode;', ''))
Test-Mutation -Name 'dujmode-default-nonzero' `
    -Prefs2 ($prefs.Replace('internal static int DujMode;', 'internal static int DujMode = 1;'))
Test-Mutation -Name 'dujmode-dto-default-nonzero' `
    -Prefs2 ($prefs.Replace('public int DujMode { get; set; }', 'public int DujMode { get; set; } = 1;'))
Test-Mutation -Name 'dujmode-load-dropped' `
    -Prefs2 ($prefs.Replace('DujMode = dto.DujMode;', ''))
Test-Mutation -Name 'dujmode-save-dropped' `
    -Prefs2 ($prefs.Replace('DujMode = DujMode,', ''))

Test-Mutation -Name 'active-returns-duj-detected' `
    -Compat2 ($compat.Replace('return EcDetected;', 'return DujDetected;'))
Test-Mutation -Name 'active-aliased-to-dujactive' `
    -Compat2 ($compat.Replace('                return EcDetected;', '                if (DujActive) return true;' + [string][char]10 + '                return EcDetected;'))
Test-Mutation -Name 'dujactive-returns-false' `
    -Compat2 ($compat.Replace('return DujDetected;', 'return false;'))
Test-Mutation -Name 'dujdetected-ignores-ec-conflict' `
    -Compat2 ($compat.Replace('return DujPresent && !EcDetected;', 'return DujPresent;'))
Test-Mutation -Name 'emw-detected-dropped' `
    -Compat2 ($compat.Replace('internal static bool EmwDetected', 'internal static bool EmwGone'))

Test-Mutation -Name 'workshop-root-dropped' `
    -Compat2 ($compat.Replace('list.Add(Path.Combine(Path.Combine(Path.Combine(steamapps, "workshop"), "content"), WorldBoxAppId));', ''))
Test-Mutation -Name 'appid-wrong' `
    -Compat2 ($compat.Replace('WorldBoxAppId = "1206560"', 'WorldBoxAppId = "120656"'))
Test-Mutation -Name 'mods-root-dropped' `
    -Compat2 ($compat.Replace('Path.Combine(game, "Mods"),', ''))
Test-Mutation -Name 'streamingassets-root-dropped' `
    -Compat2 ($compat.Replace('Path.Combine(Path.Combine(Path.Combine(game, "worldbox_Data"), "StreamingAssets"), "mods"),', ''))

Test-Mutation -Name 'asm-fallback-dropped' `
    -Compat2 ($compat.Replace('"DiplomacyOverhaul.Core"', '"Gone"'))
Test-Mutation -Name 'asm-retry-dropped' `
    -Compat2 ($compat.Replace('_dujAsmNextAt = Time.realtimeSinceStartup + AsmRetrySeconds;', ''))
Test-Mutation -Name 'asm-hard-load-added' `
    -Compat2 ($compat.Replace('private static bool ScanType(string pFullName)', 'private static bool ScanType(string pFullName)' + [string][char]10 + '        { Assembly.Load("x"); }' + [string][char]10 + '        private static bool ScanTypeGone(string pFullName)'))
Test-Mutation -Name 'type-gettype-added' `
    -Compat2 ($compat.Replace('private static bool ScanType(string pFullName)', 'private static Type Bad() { return Type.GetType("DiplomacyOverhaul.Core"); }' + [string][char]10 + '        private static bool ScanType(string pFullName)'))

Test-Mutation -Name 'dujline-dropped' `
    -Compat2 ($compat.Replace('.Append(DujLine())', '.Append("")'))
Test-Mutation -Name 'conflict-text-dropped' `
    -Compat2 ($compat.Replace('按帝盒口径处理', '按帝盒'))
Test-Mutation -Name 'metrics-present-dropped' `
    -Met2 ($met.Replace('internal static bool Present()', 'internal static bool PresentGone()'))

Test-Mutation -Name 'tax-yield-dropped' `
    -PTax2 ($ptax.Replace('if (Compat.CompatMode.DujActive)', 'if (false)'))
Test-Mutation -Name 'tax-yield-return-false' `
    -PTax2 ($ptax -replace 'LogDujYieldOnce\(\);\s*return true;', 'LogDujYieldOnce(); return false;')
Test-Mutation -Name 'tax-yield-moved-after-leader-branch' `
    -PTax2 ($ptax.Replace('if (Compat.CompatMode.DujActive)', 'if (false)') + [string][char]10 + 'if (Compat.CompatMode.DujActive) { return true; }')
Test-Mutation -Name 'describe-reports-ec-without-ec' `
    -Met2 ($met.Replace('if (!Core.Compat.CompatMode.EcDetected) return "";', ''))
Test-Mutation -Name 'buildline-ec-segment-ungated' `
    -Compat2 ($compat.Replace('if (EcDetected || s != State.Auto)', 'if (true)'))
Test-Mutation -Name 'settings-uses-bare-Detected' `
    # 2026-12-08: the anchor line now continues with '&&', so drop the trailing ')' from the exact-match string.
    -Setw2 ($setw.Replace('EcDetected', 'EcDetectedX'))
Test-Mutation -Name 'rank-toggle-uses-bare-Detected' `
    -Hud2 ($hud.Replace('if (Core.Compat.CompatMode.EcDetected)', 'if (Core.Compat.CompatMode.Detected)'))
Test-Mutation -Name 'duj-metrics-hard-load' `
    -Djm2 ($djm.Replace('internal static class DujMetrics', 'internal static class DujMetrics' + [string][char]10 + '    { static void Bad() { Assembly.Load("x"); }' + [string][char]10 + '    }' + [string][char]10 + '    internal static class DujMetricsGone'))
Test-Mutation -Name 'duj-metrics-no-retry' `
    -Djm2 ($djm.Replace('_nextRetryAt = Time.realtimeSinceStartup + RetrySeconds;', ''))
Test-Mutation -Name 'duj-metrics-writes-kingdom-data' `
    -Djm2 ($djm.Replace('internal static void Reset()', 'internal static void Bad(Kingdom k) { k.data.set("x", 1); }' + [string][char]10 + '        internal static void Reset()'))
Test-Mutation -Name 'dujline-drops-reflection' `
    -Compat2 ($compat.Replace('DujMetrics.Describe()', '""'))
Test-Mutation -Name 'army-renaming-came-back' `
    -Areg2 ($areg.Replace('internal const bool RenameArmies = false;', 'internal const bool RenameArmies = true;'))
Test-Mutation -Name 'duj-draw-patch-ungated' `
    -Alab2 ($alab.Replace('if (!Compat.CompatMode.DujActive) return;', ''))
Test-Mutation -Name 'duj-draw-patch-hard-load' `
    -Alab2 ($alab.Replace('private static void TryPatchDiplomacyOverhaul()', 'private static void Bad() { Assembly.Load("x"); }' + [string][char]10 + '        private static void TryPatchDiplomacyOverhaul()'))
Test-Mutation -Name 'late-probe-refresh-dropped' `
    -MMain2 ($mmain.Replace('Core.Compat.CompatMode.Probe(true);', ''))
Test-Mutation -Name 'late-probe-refresh-before-install' `
    -MMain2 ($mmain.Replace('PatchInstaller.InstallAll();', 'Core.Compat.CompatMode.Probe(true); PatchInstaller.InstallAll();').Replace('                        Core.Compat.CompatMode.Probe(true);' + [string][char]10, ''))
Test-Mutation -Name 'duj-mode-toggle-dropped' `
    -Setw3 ($setw2.Replace('Core.Compat.CompatMode.CycleDuj();', ''))
Test-Mutation -Name 'duj-row-always-shown' `
    -Setw3 ($setw2.Replace('DujDetected' + [string][char]10 + '                    || Core.Compat.CompatMode.DujState != Core.Compat.CompatMode.State.Auto', 'true'))
Test-Mutation -Name 'detected-read-in-engine' `
    -Illegal2 @('Core\AnnualPipeline.cs')

Write-Host "DUJ_YIELD_OK: green anchors + $($script:MutationCount) mutations RED"
exit 0
