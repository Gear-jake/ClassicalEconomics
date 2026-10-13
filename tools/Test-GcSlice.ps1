# Test-GcSlice.ps1 —— 【性能】增量 GC 分片收窄契约
# 契约：必须走反射（类型/属性名正确）、必须记录原始值、必须能在非省性能档恢复、
#       必须挂在 ApplyPerfPreset 且位于 level<=0 早退之前（否则"自定义档"无法恢复）。
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$enc = New-Object System.Text.UTF8Encoding($false)
$f = Join-Path $root 'Services\ConfigCallbacks.cs'
$src = [System.IO.File]::ReadAllText($f, $enc)
$fail = 0
function Bad([string]$m) { Write-Host "GC_SLICE_FAIL: $m"; $script:fail++ }

if ($src -notmatch 'UnityEngine\.Scripting\.GarbageCollector, UnityEngine\.CoreModule') { Bad '未用正确的程序集限定名反射 GarbageCollector' }
if ($src -notmatch '"incrementalTimeSliceNanoseconds"') { Bad '未读取 incrementalTimeSliceNanoseconds' }
if ($src -notmatch '_origGcSliceNs\s*=\s*cur') { Bad '未记录原始分片值（回退会失效）' }
if ($src -notmatch 'pAggressive\s*\?\s*1000000L\s*:\s*_origGcSliceNs') { Bad '未实现 1ms / 原始值 的二选一' }
if ($src -notmatch 'ApplyGcSlice\(level >= 2\)') { Bad '未按档位（>=2 省性能）应用' }
$iCall = $src.IndexOf('ApplyGcSlice(level >= 2)')
$iEarly = $src.IndexOf('if (u == null || level <= 0) return;')
if ($iCall -lt 0 -or $iEarly -lt 0) { Bad '找不到调用点或早退点' }
elseif ($iCall -gt $iEarly) { Bad '调用点在 level<=0 早退之后 ⇒ 自定义档无法恢复原始分片' }
if ($src -notmatch 'catch \(System\.Exception\) \{ \}') { Bad '缺少静默兜底（反射失败不得崩溃）' }
if ($src -notmatch 'ChangeType\(want, pi\.PropertyType\)') { Bad '写入未转换到属性真实类型（ulong 属性传 long 会静默失败）' }

if ($fail -gt 0) { Write-Host "GC_SLICE_RED: $fail"; exit 1 }
Write-Host 'GC_SLICE_GREEN: 反射取属性 + 记录原始值 + 档位二选一 + 早退前应用 + 静默兜底'