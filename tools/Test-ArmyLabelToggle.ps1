param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 门禁：地图军队名牌开关（用户 2026-10-20 原话「将军队名称和数字显示改为可选，默认开启」）
#
# 这个门禁只管**开关本身**的正确性；Transpiler/Prefix 的渲染契约仍由
# tools\Test-ArmyMapLabel.ps1 负责（那边已改为断言"属性存在 + 经由 UiPrefs"）。
#
# 锁住的不变式（每一条都配一条能真变红的变异）：
#  1. **默认开**：UiPrefs 字段 `= true`，且 **DTO 属性初值也是 true**
#     —— Newtonsoft 对 JSON 缺失键不赋值，老玩家的 ui_prefs.json（只有 4 个键）
#        反序列化后就是 DTO 初值；初值写成 false 会把"默认开启"直接冲成关闭。
#  2. **读写成对**：Load() 必须 `ArmyMapLabel = dto.ArmyMapLabel;`，Save() 必须写回
#     —— 这个文件历史上读写各漏过一次（ControlMapOn），不能再犯。
#  3. **开关是属性**：getter 读 UiPrefs、setter 立刻落盘 ⇒ 两处按钮点一下即生效且重启保持。
#  4. **Transpiler 不许有安装期判定**：Harmony 只装一次，安装期若按开关早退，
#     「存成关 → 进游戏 → 再打开」这条路径下名称将永远不出现。
#  5. **运行时两处判定必须在**：IsOnPrefix（关 ⇒ 放行原开发者模式门槛）、
#     ArmyLabel（关 ⇒ 返回纯数字）。
#  6. **设置窗口暴露**该开关（用户要的"可选"入口），六语键齐全且带 {0} 占位。
#  7. **不许进 NML 配置**：用户铁律「设置精简到 10 项以内」⇒ default_config.json 里
#     不许出现任何 army 配置项（本开关走 ui_prefs.json sidecar）。
#
# 教训（本次真实踩到）：用编辑工具改过 .ps1 后**必须**跑 tools\Fix-Ps1Bom.ps1，
# 否则 BOM 丢失 ⇒ PowerShell 5.1 按 ANSI 读中文注释 ⇒ 紧跟其后的断言被吞进注释，
# 变异静默变成 no-op（表现为"mutation did not turn RED"，极难自查）。
# ─────────────────────────────────────────────────────────────────────────────

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false, $true)

function Read-T([string]$rel) {
    $p = Join-Path $Root $rel
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { return $null }
    return [System.IO.File]::ReadAllText($p, $utf8)
}

$prefs = Read-T 'Services\UiPrefs.cs'
$reg   = Read-T 'Core\Military\ArmyRegistry.cs'
$patch = Read-T 'Core\Patches\PatchArmyLabel.cs'
$annual = Read-T 'Core\Treasury\AnnualEconomy.cs'
$set   = Read-T 'UI\SettingsWindow.cs'
$cfg   = Read-T 'default_config.json'

foreach ($pair in @(@('Services\UiPrefs.cs', $prefs), @('Core\Military\ArmyRegistry.cs', $reg),
                    @('Core\Patches\PatchArmyLabel.cs', $patch), @('UI\SettingsWindow.cs', $set),
                    @('default_config.json', $cfg))) {
    if ([string]::IsNullOrWhiteSpace($pair[1])) { Write-Host "TOGGLE_RED: missing $($pair[0])"; exit 1 }
}

$LangFiles = @('ch.json', 'zh_tw.json', 'en.json', 'ja.json', 'ru.json', 'de.json')
$langs = @{}
foreach ($lf in $LangFiles) { $langs[$lf] = Read-T ('Locales\' + $lf) }

function Strip-Comments([string]$s) {
    if ([string]::IsNullOrEmpty($s)) { return '' }
    $t = [regex]::Replace($s, '(?s)/\*.*?\*/', '')
    $t = [regex]::Replace($t, '(?m)//.*$', '')
    return $t
}

function Get-Violation {
    param([string]$Prefs, [string]$Reg, [string]$Patch, [string]$Set, [string]$Cfg, [hashtable]$Langs)

    # ── 1) 默认开 ──
    if ($Prefs -notmatch 'internal static bool ArmyMapLabel = true;') { return 'pref-default-must-be-true' }
    if ($Prefs -notmatch 'public bool ArmyMapLabel \{ get; set; \} = true;') { return 'dto-default-must-be-true' }

    # ── 2) 读写成对 ──
    if ($Prefs -notmatch 'ArmyMapLabel = dto\.ArmyMapLabel;') { return 'load-must-read-the-key' }
    if ($Prefs -notmatch 'ArmyMapLabel = ArmyMapLabel,') { return 'save-must-write-the-key' }

    # ── 3) 开关是属性：读 UiPrefs + setter 落盘 ──
    if ($Reg -notmatch 'internal static bool MapLabelEnabled\s*\{') { return 'toggle-must-be-a-property' }
    # getter 必须**真的返回**偏好值：只匹配 'UiPrefs.ArmyMapLabel' 不够 —— setter 里也有这串，
    # 变异"getter 改成 return true"会漏过去（本次就是这样抓到的，故锁到 return 语句本身）。
    if ($Reg -notmatch 'return EconomyMod\.Services\.UiPrefs\.ArmyMapLabel;') { return 'toggle-getter-must-return-the-pref' }
    if ($Reg -notmatch 'EconomyMod\.Services\.UiPrefs\.ArmyMapLabel = value;') { return 'toggle-setter-must-write-the-pref' }
    if ($Reg -notmatch 'UiPrefs\.Save\(\)') { return 'toggle-must-persist-on-set' }
    if ($Reg -notmatch 'internal static bool MapLabelActive\(\) => MapLabelEnabled && Enabled\(\);') { return 'map-label-active-must-combine-toggle-and-gate' }

    # ── 4) Transpiler 不许有安装期判定（Harmony 只装一次）──
    if ($Patch -match 'if \(!Core\.Military\.ArmyRegistry\.MapLabelActive\(\)\) return list;') { return 'transpiler-must-not-gate-at-install-time' }

    # ── 5) 运行时两处判定必须在（IsOnPrefix + ArmyLabel）──
    $gateCount = ([regex]::Matches($Patch, 'if \(!Core\.Military\.ArmyRegistry\.MapLabelActive\(\)\)')).Count
    if ($gateCount -lt 2) { return ('runtime-gates-must-stay:' + $gateCount) }

    # ── 6) 设置窗口暴露 + 六语 ──
    # 锁带引号的键：裸子串会让 "settings_armylabel_typo" 也算通过（本次变异就是这样漏过的）
    if ($Set -notmatch '"settings_armylabel"') { return 'settings-window-must-expose-the-toggle' }
    if ($Set -notmatch 'Core\.Military\.ArmyRegistry\.MapLabelEnabled = !Core\.Military\.ArmyRegistry\.MapLabelEnabled;') { return 'settings-window-toggle-must-flip-the-property' }
    foreach ($lf in @('ch.json', 'zh_tw.json', 'en.json', 'ja.json', 'ru.json', 'de.json')) {
        $body = $Langs[$lf]
        if ([string]::IsNullOrWhiteSpace($body)) { return ('locale-missing:' + $lf) }
        if ($body -notmatch '"settings_armylabel"\s*:\s*"[^"]*\{0\}') { return ('locale-key-missing-or-no-placeholder:' + $lf) }
    }

    # ── 7) 不许新增 NML 配置项（铁律：≤10 项）──
    if ($Cfg -match 'army') { return 'must-not-add-an-11th-config-item' }

    # 【2026-10-26】每帧每支军队都会调 ArmyLabel：必须按军队缓存，否则每帧两次字符串分配（大起义时军队多）
    if ($Patch -notmatch '_labelCache\.TryGetValue\(key, out hit\)') { return 'label-must-be-cached-per-army' }
    if ($Patch -notmatch 'hit\.Count == n && hit\.Name == name') { return 'label-cache-must-invalidate-on-count-or-name' }
    if ($Patch -notmatch 'internal const int LabelCacheMax = 512;') { return 'label-cache-must-be-bounded' }
    if ($Patch -notmatch 'internal static void ClearWorldReferences\(\)') { return 'label-cache-must-be-clearable' }
    if ($Annual -notmatch 'PatchArmyLabel\.ClearWorldReferences\(\);') { return 'label-cache-must-be-cleared-on-world-exit' }
    return ''
}

$v = Get-Violation (Strip-Comments $prefs) (Strip-Comments $reg) (Strip-Comments $patch) (Strip-Comments $set) $cfg $langs
if ($v -ne '') { Write-Host "TOGGLE_RED: $v"; exit 1 }
Write-Host 'ARMY_LABEL_TOGGLE_GREEN: 地图军队名牌可选且默认开（DTO 初值 true ⇒ 老文件缺键也算开）+ 读写成对 + 属性读写即落盘 + Transpiler 无安装期判定（双向即时生效）+ 运行时两处判定 + 设置窗口与六语入口 + 不占 NML 那 10 项'

$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$Prefs2, [string]$Reg2, [string]$Patch2, [string]$Set2, [string]$Cfg2, [hashtable]$Langs2)
    $vv = Get-Violation (Strip-Comments $Prefs2) (Strip-Comments $Reg2) (Strip-Comments $Patch2) (Strip-Comments $Set2) $Cfg2 $Langs2
    if ($vv -eq '') {
        Write-Host "TOGGLE_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $vv"
}

$langsNoKey = @{}
foreach ($lf in $LangFiles) { $langsNoKey[$lf] = ($langs[$lf] -replace '"settings_armylabel"\s*:[^\r\n]*', '') }

# 老文件缺键 ⇒ DTO 初值决定默认值：初值 false 就等于"默认关闭"，直接违背用户口径
Test-Mutation -Name 'dto-default-dropped' -Prefs2 ($prefs.Replace('public bool ArmyMapLabel { get; set; } = true;', 'public bool ArmyMapLabel { get; set; }')) -Reg2 $reg -Patch2 $patch -Set2 $set -Cfg2 $cfg -Langs2 $langs
Test-Mutation -Name 'field-default-false' -Prefs2 ($prefs.Replace('internal static bool ArmyMapLabel = true;', 'internal static bool ArmyMapLabel = false;')) -Reg2 $reg -Patch2 $patch -Set2 $set -Cfg2 $cfg -Langs2 $langs
Test-Mutation -Name 'load-does-not-read' -Prefs2 ($prefs.Replace('ArmyMapLabel = dto.ArmyMapLabel;', '')) -Reg2 $reg -Patch2 $patch -Set2 $set -Cfg2 $cfg -Langs2 $langs
Test-Mutation -Name 'save-does-not-write' -Prefs2 ($prefs.Replace('ArmyMapLabel = ArmyMapLabel,', '')) -Reg2 $reg -Patch2 $patch -Set2 $set -Cfg2 $cfg -Langs2 $langs
Test-Mutation -Name 'getter-ignores-pref' -Prefs2 $prefs -Reg2 ($reg.Replace('return EconomyMod.Services.UiPrefs.ArmyMapLabel;', 'return true;')) -Patch2 $patch -Set2 $set -Cfg2 $cfg -Langs2 $langs
Test-Mutation -Name 'setter-does-not-save' -Prefs2 $prefs -Reg2 ($reg.Replace('EconomyMod.Services.UiPrefs.Save();', '')) -Patch2 $patch -Set2 $set -Cfg2 $cfg -Langs2 $langs
Test-Mutation -Name 'install-time-gate-back' -Prefs2 $prefs -Reg2 $reg -Patch2 ($patch.Replace('MethodInfo toStr = typeof(int).GetMethod("ToString", Type.EmptyTypes);', 'if (!Core.Military.ArmyRegistry.MapLabelActive()) return list; MethodInfo toStr = typeof(int).GetMethod("ToString", Type.EmptyTypes);')) -Set2 $set -Cfg2 $cfg -Langs2 $langs
Test-Mutation -Name 'runtime-gate-dropped' -Prefs2 $prefs -Reg2 $reg -Patch2 ($patch.Replace('if (!Core.Military.ArmyRegistry.MapLabelActive()) return true;', 'if (false) return true;')) -Set2 $set -Cfg2 $cfg -Langs2 $langs
Test-Mutation -Name 'settings-row-missing' -Prefs2 $prefs -Reg2 $reg -Patch2 $patch -Set2 ($set.Replace('settings_armylabel', 'settings_armylabel_typo')) -Cfg2 $cfg -Langs2 $langs
Test-Mutation -Name 'locale-key-missing' -Prefs2 $prefs -Reg2 $reg -Patch2 $patch -Set2 $set -Cfg2 $cfg -Langs2 $langsNoKey
Test-Mutation -Name 'eleventh-config-item' -Prefs2 $prefs -Reg2 $reg -Patch2 $patch -Set2 $set -Cfg2 ($cfg -replace '"log_worldlog"', '"army_map_label": true, "log_worldlog"') -Langs2 $langs

Test-Mutation -Name 'label-cache-dropped' -Prefs2 $prefs -Reg2 $reg -Patch2 ($patch.Replace('_labelCache.TryGetValue(key, out hit)', 'false')) -Set2 $set -Cfg2 $cfg -Langs2 $langs
Test-Mutation -Name 'label-cache-not-invalidated' -Prefs2 $prefs -Reg2 $reg -Patch2 ($patch.Replace('hit.Count == n && hit.Name == name', 'hit.Count == n')) -Set2 $set -Cfg2 $cfg -Langs2 $langs
Test-Mutation -Name 'label-cache-unbounded' -Prefs2 $prefs -Reg2 $reg -Patch2 ($patch.Replace('internal const int LabelCacheMax = 512;', 'internal const int LabelCacheMaxX = 512;')) -Set2 $set -Cfg2 $cfg -Langs2 $langs
Test-Mutation -Name 'label-cache-not-clearable' -Prefs2 $prefs -Reg2 $reg -Patch2 ($patch.Replace('internal static void ClearWorldReferences()', 'internal static void ClearWorldReferencesX()')) -Set2 $set -Cfg2 $cfg -Langs2 $langs
Write-Host ("ARMY_LABEL_TOGGLE_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
