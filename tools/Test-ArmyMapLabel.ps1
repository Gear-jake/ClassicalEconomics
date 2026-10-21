param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 【地图军队名牌】2026-10-18
#
# 用户方法论（原话）：「先读 dlc 是怎么实现的，然后在新版本原版中查找对应，
#                      最后查看现有模组思考有没有可以借鉴的地方」
#
# 参考实现（用户指定）：`E:\code\new\工程\政治经济文化dlc\Code\更好的显示生物信息\ArmyCountDisplay.cs`
#   （0.22 DLC，build 558，逐行核对过）
#   · `ArmyNameTranspiler`：原版 `MapIconLibrary.drawArmies` 里
#       `mapMark.text.text = unitGroup.countUnits().ToString() ?? "";`
#     → Transpiler 把 `countUnits()` … `Int32::ToString()` 换成 `ArmyLabel(unitGroup)`
#       ⇒ 返回 `城名 + "军\n" + 数量`（栈形状不变）；
#   · `ForceArmyTextPatch`：国家/城市/军队三处兵力数字被开发者模式挡住
#     （`DebugOption.ShowWarriorsCityText` / `ShowAmountNearArmy`）→ Prefix 恒为 true。
#
# 本版本（build 719）的对应点（已核对 `ilspy\decomp\base`）：
#   · 719 没有 `MapIconLibrary`（0.22 的类）→ 对应物是 `QuantumSpriteLibrary.drawArmies`（L3296），
#     同样是 `army.countUnits().ToString() ?? ""`，同样被 `DebugConfig.isOn(DebugOption.ShowAmountNearArmy)` 挡住；
#   · `DebugOption.cs:95/96` 两个枚举都在；`DebugConfig.isOn` 是 public static（`DebugConfig.cs:244`）；
#   · 国家/城市/联盟兵力行在 `NameplateText.cs:336/445/495`，同一道 `ShowWarriorsCityText` 门槛。
#
# 借鉴的现有模组：EMPIRE CRAFT 的 `EmpireCraftNamePlateLibrary.cs`（自建名牌库）、
#   Ancient Warfare 的 `AWArmyService.cs` —— 它们证明"改名牌/军队显示"在这版是常见做法；
#   但**最小改动**路线仍是 DLC 的 Transpiler + 门槛接管（不新增 GameObject、不加每帧逻辑）。
# ─────────────────────────────────────────────────────────────────────────────

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)

function Read-T([string]$rel) {
    $p = Join-Path $Root $rel
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { return $null }
    return [System.IO.File]::ReadAllText($p, $utf8)
}

$patch = Read-T 'Core\Patches\PatchArmyLabel.cs'
$installer = Read-T 'Core\PatchInstaller.cs'
$reg = Read-T 'Core\Military\ArmyRegistry.cs'
$cab = Read-T 'UI\CabinetWindow.EconomyLinePage.cs'
foreach ($pair in @(@('PatchArmyLabel.cs', $patch), @('PatchInstaller.cs', $installer),
                    @('ArmyRegistry.cs', $reg), @('CabinetWindow.EconomyLinePage.cs', $cab))) {
    if ([string]::IsNullOrWhiteSpace($pair[1])) { Write-Host "MAPLABEL_RED: missing $($pair[0])"; exit 1 }
}

$LangFiles = @('ch.json', 'zh_tw.json', 'en.json', 'ja.json', 'ru.json', 'de.json')
$langs = @{}
foreach ($lf in $LangFiles) { $langs[$lf] = Read-T ('Locales\' + $lf) }
$BtnKeys = @('cab_econ_armylabel_title', 'cab_econ_armylabel_line', 'cab_econ_armylabel_btn',
             'cab_econ_armylabel_toast', 'cab_econ_armylabel_hint', 'cab_econ_on', 'cab_econ_off')

function Strip-Comments([string]$s) {
    $s = [regex]::Replace($s, '(?s)/\*.*?\*/', '')
    return ($s -replace '(?m)//.*$', '')
}

function Get-Violation {
    param([string]$Patch, [string]$Installer, [string]$Reg, [string]$Cab, [hashtable]$Langs, [string]$PatchRaw)

    # ── 出处：必须写明参考实现与 719 对应点（防"以后有人不知道为什么要这么写"）──
    if ($PatchRaw -notmatch 'ArmyCountDisplay') { return 'patch-must-cite-the-0.22-DLC-reference' }
    if ($PatchRaw -notmatch 'QuantumSpriteLibrary\.drawArmies') { return 'patch-must-name-the-719-target' }
    if ($PatchRaw -notmatch 'ShowAmountNearArmy') { return 'patch-must-mention-the-devmode-gate' }

    # ── ① 门槛接管：只改两个枚举，其余放行 ──
    if ($Patch -notmatch '(?s)private static bool IsOnPrefix\(DebugOption pOption, ref bool __result\)') { return 'ison-prefix-missing' }
    if ($Patch -notmatch 'pOption == DebugOption\.ShowAmountNearArmy') { return 'prefix-must-handle-ShowAmountNearArmy' }
    if ($Patch -notmatch 'pOption == DebugOption\.ShowWarriorsCityText') { return 'prefix-must-handle-ShowWarriorsCityText' }
    if ($Patch -notmatch '(?s)__result = true;\s*return false;') { return 'prefix-must-skip-the-original' }
    if ($Patch -notmatch '(?s)if \(!Core\.Military\.ArmyRegistry\.MapLabelActive\(\)\) return true;') { return 'prefix-must-be-gated' }
    if ($Patch -notmatch '(?s)private static bool IsOnPrefix\([^)]*\)\s*\{.*?catch \(System\.Exception\) \{ \}\s*return true;') { return 'prefix-must-let-other-options-through' }
    if ($Patch -notmatch '(?s)__result = true;\s*return false;\s*\}\s*\}\s*catch \(System\.Exception\)') { return 'prefix-must-not-block-other-options' }

    # ── ② 标签：名称 + 换行 + 数量；缺失退化纯数字；异常不炸 ──
    if ($Patch -notmatch '(?s)internal static string ArmyLabel\(Army pArmy\)') { return 'armylabel-missing' }
    # 【2026-10-19 换锚点·不删断言】文案契约没变（**名称↵数量**），变的是写法：
    # 加了永久诊断后，原来那句 `return name + "\n" + n;` 拆成了
    # `string outText = name + "\n" + n;` + 诊断 + `return outText;` ⇒ 旧锚点匹配不到。
    # 这里把断言锚到**契约本身**（构造出"名称↵数量"、且**返回的就是它**），比旧锚点更贴契约：
    # 只把结果赋给变量却不返回、或返回别的字符串，都会被下面第二条抓住。
    if ($Patch -notmatch 'string outText = name \+ "\\n" \+ n;') { return 'label-must-be-name-newline-count' }
    if ($Patch -notmatch '(?s)string outText = name \+ "\\n" \+ n;.*?return outText;') { return 'label-must-return-name-newline-count' }
    # 【2026-10-19 换锚点·不删断言】加了永久诊断后，退化分支从"一行串起来"变成了
    # 先取 registry 名、再单独一个 guard 块（块内先打诊断、再 `return n.ToString();`）。
    # 锚点改为**契约**：① 名称为空时必须去问 registry；② 仍然空 ⇒ 必须退化为纯数字
    #（用 [^}]* 允许 guard 块里多出诊断语句，而不是精确匹配单行 —— 契约不变，断言不放宽）。
    if ($Patch -notmatch 'Core\.Military\.ArmyRegistry\.LabelOf\(pArmy\)') { return 'label-must-consult-registry' }
    if ($Patch -notmatch '(?s)if \(string\.IsNullOrEmpty\(name\)\)\s*\{[^}]*return n\.ToString\(\);') { return 'label-must-fall-back-to-plain-number' }
    if ($Patch -notmatch 'catch \(System\.Exception\) \{ return "0"; \}') { return 'label-must-never-throw' }

    # ── ③ Transpiler：找 countUnits + Int32::ToString；保留标签；找不到原样返回 ──
    if ($Patch -notmatch 'mi\.Name != "countUnits"') { return 'transpiler-must-look-for-countUnits' }
    if ($Patch -notmatch 'typeof\(int\)\.GetMethod\("ToString"') { return 'transpiler-must-look-for-int-ToString' }
    if ($Patch -notmatch 'repl\.labels\.AddRange\(ci\.labels\);') { return 'transpiler-must-preserve-labels' }
    if ($Patch -notmatch 'list\.RemoveRange\(i, end - i \+ 1\);') { return 'transpiler-must-replace-the-whole-range' }
    if ($Patch -notmatch '(?s)if \(end < 0\) continue;') { return 'transpiler-must-skip-when-pattern-not-found' }
    if ($Patch -notmatch '(?s)catch \(System\.Exception\) \{ \}\s*return list;') { return 'transpiler-must-return-original-on-error' }

    # ── ④ 安装：两个目标都要装，且幂等 ──
    if ($Patch -notmatch 'AccessTools\.Method\(typeof\(DebugConfig\), "isOn"\)') { return 'must-patch-DebugConfig-isOn' }
    if ($Patch -notmatch 'AccessTools\.Method\(typeof\(QuantumSpriteLibrary\), "drawArmies"\)') { return 'must-patch-QuantumSpriteLibrary-drawArmies' }
    if ($Patch -notmatch 'if \(_installed\) return;') { return 'install-must-be-idempotent' }
    if ($Installer -notmatch 'Patches\.PatchArmyLabel\.TryInstall\(\)') { return 'patch-not-registered-in-installer' }

    # ── ⑤ 开关 + 内阁按钮 + 六语言 ──
    # 【2026-10-20 用户要求「军队名称和数字显示改为可选，默认开启」】
    #   开关由"会话级字段 `MapLabelEnabled = true`"改成**持久化属性**（读 UiPrefs.ArmyMapLabel）：
    #   这里只锁「属性存在 + 必须经由 UiPrefs」；默认值/DTO 初值/落盘/双击即生效等细节
    #   由 tools\Test-ArmyLabelToggle.ps1 专门负责（那个门禁才是这次需求的主门禁）。
    if ($Reg -notmatch 'internal static bool MapLabelEnabled\s*\{') { return 'map-label-toggle-property-missing' }
    if ($Reg -notmatch 'UiPrefs\.ArmyMapLabel') { return 'map-label-toggle-must-use-prefs' }
    if ($Reg -notmatch 'internal static bool MapLabelActive\(\) => MapLabelEnabled && Enabled\(\);') { return 'map-label-active-must-combine-toggle-and-gate' }
    if ($Cab -notmatch 'Core\.Military\.ArmyRegistry\.MapLabelEnabled = !Core\.Military\.ArmyRegistry\.MapLabelEnabled;') { return 'cabinet-toggle-button-missing' }
    if ($Cab -notmatch 'UIHelpers\.L\("cab_econ_armylabel_btn"\)') { return 'cabinet-toggle-label-missing' }
    foreach ($lf in $LangFiles) {
        $body = $Langs[$lf]
        if ([string]::IsNullOrWhiteSpace($body)) { return "locale-missing: $lf" }
        foreach ($k in $BtnKeys) {
            if ($body -notmatch ('"' + [regex]::Escape($k) + '"\s*:')) { return "locale-key-missing: $lf/$k" }
        }
    }
    return ''
}

$script:PatchRawText = $patch
$v = Get-Violation (Strip-Comments $patch) (Strip-Comments $installer) (Strip-Comments $reg) (Strip-Comments $cab) $langs $patch
if ($v -ne '') { Write-Host "MAPLABEL_RED: $v"; exit 1 }
Write-Host 'MAPLABEL_GREEN: 按 0.22 DLC 参考实现落地 —— 开发者模式门槛接管（仅两个枚举）+ drawArmies Transpiler（名称↵数量，栈形状不变、找不到模式原样返回、异常不炸）+ 已注册 + 会话开关与内阁按钮 + 六语言齐备'

$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$Patch2, [string]$Installer2, [string]$Reg2, [string]$Cab2, [hashtable]$Langs2, [string]$PatchRaw2)
    if ([string]::IsNullOrEmpty($PatchRaw2)) { $PatchRaw2 = $script:PatchRawText }
    $vv = Get-Violation (Strip-Comments $Patch2) (Strip-Comments $Installer2) (Strip-Comments $Reg2) (Strip-Comments $Cab2) $Langs2 $PatchRaw2
    if ($vv -eq '') {
        Write-Host "MAPLABEL_RED: mutation '$Name' did not turn RED"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $vv"
}

$langsNoKey = @{}
foreach ($lf in $LangFiles) { $langsNoKey[$lf] = ($langs[$lf] -replace '"cab_econ_armylabel_btn"\s*:[^\r\n]*', '') }

Test-Mutation -Name 'gate-forced-off' -Patch2 ($patch -replace 'if \(!Core\.Military\.ArmyRegistry\.MapLabelActive\(\)\) return true;', 'if (false) return true;') `
    -Installer2 $installer -Reg2 $reg -Cab2 $cab -Langs2 $langs
Test-Mutation -Name 'prefix-does-not-skip' -Patch2 ($patch -replace '__result = true;\s*\r?\n\s*return false;', '__result = true;') `
    -Installer2 $installer -Reg2 $reg -Cab2 $cab -Langs2 $langs
Test-Mutation -Name 'prefix-blocks-other-options' -Patch2 ($patch -replace '(?s)(if \(pOption == DebugOption\.ShowAmountNearArmy \|\| pOption == DebugOption\.ShowWarriorsCityText\)\s*\{[^}]*\})\s*\}', '${1} return false; }') `
    -Installer2 $installer -Reg2 $reg -Cab2 $cab -Langs2 $langs
Test-Mutation -Name 'label-without-count' -Patch2 ($patch -replace 'string outText = name \+ "\\n" \+ n;', 'string outText = name;') `
    -Installer2 $installer -Reg2 $reg -Cab2 $cab -Langs2 $langs
Test-Mutation -Name 'label-built-but-not-returned' -Patch2 ($patch -replace 'return outText;', 'return n.ToString();') `
    -Installer2 $installer -Reg2 $reg -Cab2 $cab -Langs2 $langs
Test-Mutation -Name 'label-no-fallback' -Patch2 ($patch -replace 'if \(string\.IsNullOrEmpty\(name\)\)\s*\{', 'if (false) {') `
    -Installer2 $installer -Reg2 $reg -Cab2 $cab -Langs2 $langs
Test-Mutation -Name 'label-throws' -Patch2 ($patch -replace 'catch \(System\.Exception\) \{ return "0"; \}', 'catch (System.Exception) { throw; }') `
    -Installer2 $installer -Reg2 $reg -Cab2 $cab -Langs2 $langs
Test-Mutation -Name 'transpiler-loses-labels' -Patch2 ($patch -replace 'repl\.labels\.AddRange\(ci\.labels\);', '') `
    -Installer2 $installer -Reg2 $reg -Cab2 $cab -Langs2 $langs
Test-Mutation -Name 'transpiler-no-pattern-skip' -Patch2 ($patch -replace 'if \(end < 0\) continue;', 'if (end < 0) return list;') `
    -Installer2 $installer -Reg2 $reg -Cab2 $cab -Langs2 $langs
Test-Mutation -Name 'transpiler-throws' -Patch2 ($patch -replace '(?s)catch \(System\.Exception\) \{ \}\s*return list;', 'catch (System.Exception) { throw; } return list;') `
    -Installer2 $installer -Reg2 $reg -Cab2 $cab -Langs2 $langs
Test-Mutation -Name 'not-registered' -Patch2 $patch -Installer2 ($installer -replace 'Patches\.PatchArmyLabel\.TryInstall\(\)', '') `
    -Reg2 $reg -Cab2 $cab -Langs2 $langs
Test-Mutation -Name 'toggle-missing' -Patch2 $patch -Installer2 $installer `
    -Reg2 ($reg -replace 'internal static bool MapLabelEnabled\s*\{', 'internal static bool MapLabelEnabledRenamed {') -Cab2 $cab -Langs2 $langs
Test-Mutation -Name 'cabinet-button-missing' -Patch2 $patch -Installer2 $installer -Reg2 $reg `
    -Cab2 ($cab -replace 'Core\.Military\.ArmyRegistry\.MapLabelEnabled = !Core\.Military\.ArmyRegistry\.MapLabelEnabled;', '') -Langs2 $langs
Test-Mutation -Name 'locale-key-missing' -Patch2 $patch -Installer2 $installer -Reg2 $reg -Cab2 $cab -Langs2 $langsNoKey

Write-Host ("MAPLABEL_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
