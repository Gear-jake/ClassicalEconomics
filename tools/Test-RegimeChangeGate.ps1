# Test-RegimeChangeGate.ps1 —— 政权更替开关的守卫契约
# 背景（2026-10-12 实机）：玩家关掉 regime_change_enabled 后，普通叛乱引发的"革命"仍会移除国王，
# 表现为"国家政权莫名奇妙地更替"。革命路径原先只跟随 cycle_enabled，漏了政权更替总开关。
#
# 契约：模组内每一处 GameHelpers.TryRemoveKing(...) 调用点，必须满足
#   (a) 守卫可达性：同一方法内、该调用点之前出现过 RegimeChangeEnabled，或
#       （TriggerUprising 这类"只在守卫分支里被调用"的方法）唯一调用点位于同时含
#       GiniCollapseEnabled 与 RegimeChangeEnabled 的分支内；
#   (b) 可观测性：调用点 ±6 行内有 [经济] 政权更替 归因日志。
# 另断言：RegimeChangeEnabled 默认必须为 false（默认开 = 默认允许推翻政权）。
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$enc = New-Object System.Text.UTF8Encoding($false)
$fail = 0
function Bad([string]$m) { Write-Host "REGIME_CHANGE_GATE_FAIL: $m"; $script:fail++ }

function ReadLines([string]$rel) {
    return [System.IO.File]::ReadAllLines((Join-Path $root $rel), $enc)
}

# 「只在守卫分支里被调用」的白名单方法：唯一调用点必须带双开关
$branchGated = @{ 'TriggerUprising' = @('GiniCollapseEnabled', 'RegimeChangeEnabled') }

$files = @('Core\SocialCrisisEngine.cs', 'Core\PolicyEngine.cs', 'Core\UnrestEngine.cs', 'Core\GameHelpers.cs')
$checked = 0
foreach ($f in $files) {
    $lines = ReadLines $f
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -match 'GameHelpers\.TryRemoveKing\(' -and $lines[$i] -notmatch 'public static bool TryRemoveKing') { }
        elseif ($lines[$i] -notmatch 'GameHelpers\.TryRemoveKing\(') { continue }
        if ($f -eq 'Core\GameHelpers.cs') { continue }   # 定义处不算调用点
        $checked++

        # (b) 归因日志
        $from = [Math]::Max(0, $i - 6); $to = [Math]::Min($lines.Count - 1, $i + 6)
        if ((($lines[$from..$to]) -join "`n") -notmatch '政权更替') {
            Bad "$f`:$($i+1) 移除国王处缺少归因日志（不可观测）"
        }

        # (a) 方法作用域内的守卫，或所属方法在守卫分支里被调用
        $mStart = 0
        for ($j = $i - 1; $j -ge 0; $j--) {
            if ($lines[$j] -match '^\s*(private|public|internal|protected)\s+static\s+\w+.*\(') { $mStart = $j; break }
        }
        $methodText = ($lines[$mStart..$i]) -join "`n"
        if ($methodText -match 'RegimeChangeEnabled') { continue }

        $mName = ''
        if ($lines[$mStart] -match '(\w+)\s*\(') { $mName = $Matches[1] }
        if (-not $branchGated.ContainsKey($mName)) {
            Bad "$f`:$($i+1) 方法 $mName 内没有 RegimeChangeEnabled 守卫，且不在守卫分支白名单里"
            continue
        }
        # 唯一调用点必须同时带两个开关
        $callSites = @()
        foreach ($g in $files) {
            $gl = ReadLines $g
            for ($k = 0; $k -lt $gl.Count; $k++) {
                if ($gl[$k] -match ("\b" + $mName + "\(") -and $gl[$k] -notmatch 'static\s+\w+\s+' + $mName) { $callSites += ,@($g, $k, $gl) }
            }
        }
        if ($callSites.Count -ne 1) { Bad "$($mName) 的调用点数量为 $($callSites.Count)，期望恰好 1 处（多处则需逐个核对守卫）"; continue }
        $cs = $callSites[0]
        $cf = [Math]::Max(0, $cs[1] - 10); $ct = [Math]::Min($cs[2].Count - 1, $cs[1] + 1)
        $callWin = ($cs[2][$cf..$ct]) -join "`n"
        foreach ($need in $branchGated[$mName]) {
            if ($callWin -notmatch $need) { Bad "$($mName) 的唯一调用点（$($cs[0]):$($cs[1]+1)）缺少 $need 守卫" }
        }
    }
}

if ($checked -lt 3) { Bad "只找到 $checked 个移除国王的调用点，期望 ≥3（文件结构可能已变）" }

$cfgText = [System.IO.File]::ReadAllText((Join-Path $root 'Models\UnrestConfig.cs'), $enc)
if ($cfgText -notmatch 'RegimeChangeEnabled\s*=\s*false') { Bad 'RegimeChangeEnabled 默认值不是 false' }

if ($fail -gt 0) { Write-Host "REGIME_CHANGE_GATE_RED: $fail"; exit 1 }
Write-Host "REGIME_CHANGE_GATE_GREEN: $checked 处移除国王均在守卫与归因日志之下"