# Test-StatsRows.ps1 —— 【R4·步骤6】城市窗口统计行契约
# 只允许"加行"：不得自建窗口；必须挂在 showStatsRows 上；必须受 specialty_enabled 门控；
# 必须走 AccessTools（不假设 protected/internal 可见性）；每行独立 try/catch；关闭开关 ≡ 纯原版。
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$enc = New-Object System.Text.UTF8Encoding($false)
$f = Join-Path $root 'Core\Patches\PatchStatsRows.cs'
if (-not (Test-Path $f)) { Write-Host 'STATS_ROWS_RED: 缺 PatchStatsRows.cs'; exit 1 }
$src = [System.IO.File]::ReadAllText($f, $enc)
$fail = 0
function Bad([string]$m) { Write-Host "STATS_ROWS_FAIL: $m"; $script:fail++ }

if ($src -notmatch 'AccessTools\.Method\(typeof\(CityWindow\), "showStatsRows"\)') { Bad 'TryInstall 未挂在 CityWindow.showStatsRows 上' }
if ($src -notmatch 'internal static void TryInstall\(\)') { Bad '缺 TryInstall（本仓库约定，特性不会被自动处理）' }
if ($src -notmatch '\[HarmonyPriority\(Priority\.Last\)\]') { Bad '缺 Priority.Last（需在其它改城市行的模组之后执行）' }
$reg = [System.IO.File]::ReadAllText((Join-Path $root 'Core\PatchInstaller.cs'), $enc)
if ($reg -match 'Patches\.PatchStatsRows\.TryInstall\(\)') { Bad '已停用却仍被登记进 PatchInstaller.Registry（会导致打开村镇闪退，必须摘除）' }
if ($src -notmatch '已停用') { Bad '缺【已停用】标记：本补丁因重入导致闪退而停用，须在文件里写明，防止被误装' }
if ($src -notmatch '\[HarmonyPostfix\]') { Bad '不是 Postfix（应在原版行之后追加）' }
if ($src -notmatch 'if \(!UnrestConfig\.Instance\.SpecialtyEnabled\) return;') { Bad '未受 specialty_enabled 门控（关闭应 ≡ 纯原版）' }
if ($src -notmatch 'AccessTools\.Method\(') { Bad '未用 AccessTools 取行方法（不得假设可见性）' }
if ($src -notmatch 'AccessTools\.Property\(typeof\(CityWindow\), "meta_object"\)') { Bad '未用 AccessTools 取 meta_object' }
if ($src -notmatch 'catch \(Exception\) \{ \}') { Bad '缺少静默兜底（单行失败不得影响原版窗口）' }
if ($src -notmatch 'Coerce\(') { Bad '缺少参数类型强制转换（数值/字符串签名差异）' }
if ($src -match 'new CityWindow|GameObject\(|UIScrollView|Instantiate\(') { Bad '疑似自建窗口（本里程碑禁止，UI 重构另行安排）' }
# 行内容必须来自真实数据源
if ($src -notmatch 'CityEconomy\.GetSpecialty\(city\)') { Bad '特产行未取存档键数据' }
if ($src -notmatch 'data\.SpecialtyStock') { Bad '特产行未取库存计数' }
if ($src -notmatch 'data\.Control') { Bad '控制力行未取控制力' }

if ($fail -gt 0) { Write-Host "STATS_ROWS_RED: $fail"; exit 1 }
Write-Host 'STATS_ROWS_GREEN: 只加行 + showStatsRows 钩子 + 开关门控 + AccessTools + 逐行兜底 + 真实数据源'