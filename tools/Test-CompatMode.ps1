param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

# ─────────────────────────────────────────────────────────────────────────────
# 门禁：兼容模式 P0（帝盒 / 外交大修 / 近代战争）
#
# 用户口径（2026-10-22）：「他们干涉了我们相似的部分则禁用，没有则由我们替代」+
# 「只保留显示层和事件层」+「扮演能力保留」+「信贷不做」+「帝盒自己有控制力，我们只显示颜色」。
#
# P0 的**唯一职责**是：模式位 + 检测 + 日志自证，且**不许改变任何经济行为**。
# 本门禁锁的就是这三件事的边界：
#   1. 默认「自动」（模式位 0；老 ui_prefs.json 缺键也是自动）；
#   2. 检测判据**只有** `mod.json`（NML 启用约定），扫 `<game>\Mods` 与 `StreamingAssets\mods` 两个根，
#      **不许**拿 `xxx.dll` 当启用判据（Frontiers 那次就栽在"装了但禁用却判成启用"）；
#   3. 会话内缓存 + 可强制重探 + 绝不抛异常（别人的目录结构不许搞崩我们的模组）；
#   4. **P0 零行为改动**：`CompatMode.Active` 只允许出现在白名单三处
#      （CompatMode 自身 / EconomyModMain 的启动日志 / SettingsWindow 的那一行）；
#      任何引擎/补丁里读它 ⇒ 红（那是 P1 的事，必须与阶段禁用一起改）。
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

$prefs = Read-T 'Services\UiPrefs.cs'
$compat = Read-T 'Core\Compat\CompatMode.cs'
$main = Read-T 'EconomyModMain.cs'
$set = Read-T 'UI\SettingsWindow.cs'

foreach ($pair in @(@('Services\UiPrefs.cs', $prefs), @('Core\Compat\CompatMode.cs', $compat),
                    @('EconomyModMain.cs', $main), @('UI\SettingsWindow.cs', $set))) {
    if ([string]::IsNullOrWhiteSpace($pair[1])) { Write-Host "COMPAT_RED: missing $($pair[0])"; exit 1 }
}

$LangFiles = @('ch.json', 'zh_tw.json', 'en.json', 'ja.json', 'ru.json', 'de.json')
$langs = @{}
foreach ($lf in $LangFiles) { $langs[$lf] = Read-T ('Locales\' + $lf) }

# 白名单：允许读取 CompatMode.Active 的文件（相对路径）
$AllowedActiveReaders = @('Core\Compat\CompatMode.cs', 'EconomyModMain.cs', 'UI\SettingsWindow.cs')

function Strip-Comments([string]$s) {
    if ([string]::IsNullOrEmpty($s)) { return '' }
    $t = [regex]::Replace($s, '(?s)/\*.*?\*/', '')
    $t = [regex]::Replace($t, '(?m)//.*$', '')
    return $t
}

function Find-IllegalActiveReaders([string]$SrcRoot) {
    $bad = @()
    $files = Get-ChildItem -LiteralPath $SrcRoot -Recurse -Filter *.cs -File -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -notmatch '\\(evidence|bin|obj)\\' }
    foreach ($f in $files) {
        $rel = $f.FullName.Substring($SrcRoot.Length).TrimStart('\')
        if ($AllowedActiveReaders -contains $rel) { continue }
        $txt = [System.IO.File]::ReadAllText($f.FullName, $utf8)
        $txt = Strip-Comments $txt
        if ($txt -match 'CompatMode\s*\.\s*Active') { $bad += $rel }
    }
    return $bad
}

function Get-Violation {
    param([string]$Prefs, [string]$Compat, [string]$Main, [string]$Set, [hashtable]$Langs, [string[]]$Illegal)

    # ── 1) 默认自动 ──
    if ($Prefs -notmatch 'internal static int CompatMode\s*;') { return 'pref-default-must-be-zero-init' }
    if ($Prefs -notmatch 'public int CompatMode \{ get; set; \}\s*$' -and $Prefs -notmatch 'public int CompatMode \{ get; set; \}\r?\n') { return 'dto-default-must-be-zero-init' }
    if ($Compat -notmatch '(?s)enum State\s*\{[^}]*Auto\s*=\s*0') { return 'state-auto-must-be-0' }

    # ── 2) 读写成对 ──
    if ($Prefs -notmatch 'CompatMode = dto\.CompatMode;') { return 'load-must-read-the-key' }
    if ($Prefs -notmatch 'CompatMode = CompatMode,') { return 'save-must-write-the-key' }

    # ── 3) 判据只有 mod.json（不许 dll）──
    if ($Compat -notmatch 'Path\.Combine\(dir, "mod\.json"\)') { return 'probe-must-use-mod-json' }
    if ($Compat -match 'File\.Exists\([^)]*\.dll') { return 'probe-must-not-use-dll' }
    if ($Compat -match 'File\.Exists\([^)]*\.close') { return 'probe-must-not-check-close-marker' }

    # ── 4) 扫两个根 ──
    if ($Compat -notmatch 'Path\.Combine\(game, "Mods"\)') { return 'probe-must-scan-game-mods-root' }
    if ($Compat -notmatch '"StreamingAssets"') { return 'probe-must-scan-streamingassets-root' }
    if ($Compat -notmatch 'Path\.Combine\([^)]*"mods"\)') { return 'probe-must-combine-mods-subdir' }

    # ── 5) 会话缓存 + 可强制重探 ──
    if ($Compat -notmatch 'if \(_probed && !pForce\) return;') { return 'probe-must-cache-per-session' }

    # ── 6) 不碰第三方程序集 ──
    if ($Compat -match 'Assembly\.Load|Type\.GetType') { return 'must-not-touch-third-party-assemblies' }

    # ── 7) 绝不抛 ──
    if ($Compat -notmatch '(?s)catch \(Exception e\)\s*\{[^}]*_detected = false') { return 'probe-must-fail-soft' }

    # ── 8) P0 零行为改动：Active 只许白名单读 ──
    if ($Illegal -and $Illegal.Count -gt 0) { return ('active-read-outside-whitelist:' + ($Illegal -join ',')) }

    # ── 9) 启动日志自证 ──
    if ($Main -notmatch 'CompatMode\.LogOnce\(\)') { return 'startup-must-log-compat-state' }
    if ($Compat -notmatch '兼容模式：') { return 'log-must-state-mode-and-evidence' }
    if ($Compat -notmatch 'Evidence') { return 'log-must-include-evidence' }

    # ── 10) 设置窗口入口 + 六语 ──
    if ($Set -notmatch '"settings_compat"') { return 'settings-window-must-expose-compat' }
    if ($Set -notmatch 'CompatMode\.Cycle\(\)') { return 'settings-window-must-cycle-the-mode' }
    foreach ($lf in @('ch.json', 'zh_tw.json', 'en.json', 'ja.json', 'ru.json', 'de.json')) {
        $body = $Langs[$lf]
        if ([string]::IsNullOrWhiteSpace($body)) { return ('locale-missing:' + $lf) }
        if ($body -notmatch '"settings_compat"\s*:\s*"[^"]*\{0\}') { return ('locale-settings-compat-bad:' + $lf) }
        if ($body -notmatch '"compat_state_auto"\s*:\s*"[^"]+"') { return ('locale-state-auto-missing:' + $lf) }
    }

    # ── 11) 模式位必须落盘 ──
    if ($Compat -notmatch 'UiPrefs\.Save\(\)') { return 'set-state-must-persist' }

    return ''
}

$illegal = Find-IllegalActiveReaders $Root
$v = Get-Violation (Strip-Comments $prefs) (Strip-Comments $compat) (Strip-Comments $main) (Strip-Comments $set) $langs $illegal
if ($v -ne '') { Write-Host "COMPAT_RED: $v"; exit 1 }
Write-Host 'COMPAT_MODE_GREEN: 模式位默认自动（0）+ mod.json 判据扫两个根 + 会话缓存/可重探 + 不碰第三方程序集 + 失败静默 + 启动日志自证 + 设置窗口三态入口 + 六语 + P0 零行为改动（Active 仅白名单三处可读）'

$script:MutationCount = 0
function Test-Mutation {
    param([string]$Name, [string]$Prefs2, [string]$Compat2, [string]$Main2, [string]$Set2, [hashtable]$Langs2, [string[]]$Illegal2)
    $vv = Get-Violation (Strip-Comments $Prefs2) (Strip-Comments $Compat2) (Strip-Comments $Main2) (Strip-Comments $Set2) $Langs2 $Illegal2
    if ($vv -eq '') {
        Write-Host "COMPAT_RED: mutation '$Name' did not turn RED (gate not sensitive)"
        exit 1
    }
    $script:MutationCount++
    Write-Host "MUTATION_RED_OK: $Name -> $vv"
}

$langsNoAuto = @{}
foreach ($lf in $LangFiles) { $langsNoAuto[$lf] = ($langs[$lf] -replace '"compat_state_auto"\s*:[^\r\n]*', '') }
$langsNoKey = @{}
foreach ($lf in $LangFiles) { $langsNoKey[$lf] = ($langs[$lf] -replace '"settings_compat"\s*:[^\r\n]*', '') }

$empty = @()
Test-Mutation -Name 'pref-default-not-zero' -Prefs2 ($prefs.Replace('internal static int CompatMode;', 'internal static int CompatMode = 1;')) -Compat2 $compat -Main2 $main -Set2 $set -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'dto-default-not-zero' -Prefs2 ($prefs.Replace('public int CompatMode { get; set; }', 'public int CompatMode { get; set; } = 1;')) -Compat2 $compat -Main2 $main -Set2 $set -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'state-auto-not-zero' -Prefs2 $prefs -Compat2 ($compat.Replace('Auto = 0,', 'Auto = 2,')) -Main2 $main -Set2 $set -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'load-does-not-read' -Prefs2 ($prefs.Replace('CompatMode = dto.CompatMode;', '')) -Compat2 $compat -Main2 $main -Set2 $set -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'save-does-not-write' -Prefs2 ($prefs.Replace('CompatMode = CompatMode,', '')) -Compat2 $compat -Main2 $main -Set2 $set -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'probe-uses-dll' -Prefs2 $prefs -Compat2 ($compat.Replace('Path.Combine(dir, "mod.json")', 'Path.Combine(dir, "Frontiers.dll")')) -Main2 $main -Set2 $set -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'probe-checks-close-marker' -Prefs2 $prefs -Compat2 ($compat.Replace('Path.Combine(dir, "mod.json")', 'Path.Combine(dir, "mod.json.close")')) -Main2 $main -Set2 $set -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'probe-single-root' -Prefs2 $prefs -Compat2 ($compat.Replace('Path.Combine(Path.Combine(Path.Combine(game, "worldbox_Data"), "StreamingAssets"), "mods"),', '')) -Main2 $main -Set2 $set -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'probe-no-cache' -Prefs2 $prefs -Compat2 ($compat.Replace('if (_probed && !pForce) return;', '')) -Main2 $main -Set2 $set -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'probe-loads-assembly' -Prefs2 $prefs -Compat2 ($compat.Replace('string dirName = Path.GetFileName(dir) ?? "";', 'System.Reflection.Assembly.Load("EmpireCraft"); string dirName = Path.GetFileName(dir) ?? "";')) -Main2 $main -Set2 $set -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'probe-throws' -Prefs2 $prefs -Compat2 ($compat.Replace('_detected = false;' + [string][char]10 + '                _evidence = "检测异常，按未检测到处理：" + e.GetType().Name;', 'throw;')) -Main2 $main -Set2 $set -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'active-read-in-engine' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Langs2 $langs -Illegal2 @('Core\EconomyEngine.cs')
Test-Mutation -Name 'no-startup-log' -Prefs2 $prefs -Compat2 $compat -Main2 ($main.Replace('CompatMode.LogOnce()', 'CompatMode.Probe(false)')) -Set2 $set -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'settings-row-missing' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 ($set.Replace('"settings_compat"', '"settings_compat_typo"')) -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'settings-cycle-missing' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 ($set.Replace('CompatMode.Cycle()', 'CompatMode.Probe(false)')) -Langs2 $langs -Illegal2 $empty
Test-Mutation -Name 'locale-key-missing' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Langs2 $langsNoKey -Illegal2 $empty
Test-Mutation -Name 'locale-auto-missing' -Prefs2 $prefs -Compat2 $compat -Main2 $main -Set2 $set -Langs2 $langsNoAuto -Illegal2 $empty
Test-Mutation -Name 'set-state-no-save' -Prefs2 $prefs -Compat2 ($compat.Replace('Services.UiPrefs.Save();', '')) -Main2 $main -Set2 $set -Langs2 $langs -Illegal2 $empty

Write-Host ("COMPAT_MODE_OK: green anchors + {0} mutations RED" -f $script:MutationCount)
exit 0
