# 门禁：侧栏设置必须是"真开关"（会话内不被 SyncFromModConfig 覆盖回旧值）
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '..'
$cb  = [System.IO.File]::ReadAllText((Join-Path $root 'Services\ConfigCallbacks.cs'))
$sw  = [System.IO.File]::ReadAllText((Join-Path $root 'UI\SettingsWindow.cs'))

function Get-Violation([string]$Cb, [string]$Sw) {
    if ($Cb -notmatch 'private static readonly System\.Collections\.Generic\.HashSet<string> _sessionOverrides') {
        return 'config-must-track-session-overrides'
    }
    if ($Cb -notmatch 'public static void MarkSessionOverride\(string pKey\)') {
        return 'config-must-expose-mark-session-override'
    }
    if ($Cb -notmatch 'if \(_sessionOverrides\.Contains\(kvp\.Key\)\) continue;') {
        return 'sync-must-skip-session-overridden-keys'
    }
    if ($Sw -notmatch 'MarkSessionOverride\("perf_diagnostics_enabled"\)') {
        return 'sidebar-perf-toggle-must-register-an-override'
    }
    if ($Sw -notmatch 'MarkSessionOverride\("ui_scale"\)') {
        return 'sidebar-scale-change-must-register-an-override'
    }
    return ''
}

$v = Get-Violation $cb $sw
if ($v) { Write-Host "CONFIG_OVERRIDE_RED: $v"; exit 1 }

function Test-Mutation([string]$Name, [string]$Cb2, [string]$Sw2) {
    $r = Get-Violation $Cb2 $Sw2
    if (-not $r) { Write-Host "CONFIG_OVERRIDE_RED: mutation '$Name' did not turn RED (gate not sensitive)"; exit 1 }
    Write-Host "MUTATION_RED_OK: $Name -> $r"
}

Test-Mutation 'override-set-removed'      ($cb -replace 'private static readonly System\.Collections\.Generic\.HashSet<string> _sessionOverrides', 'private static readonly System.Collections.Generic.List<string> _sessionOverrides') $sw
Test-Mutation 'mark-api-removed'          ($cb -replace 'public static void MarkSessionOverride\(string pKey\)', 'public static void MarkX(string pKey)') $sw
Test-Mutation 'skip-removed'              ($cb -replace 'if \(_sessionOverrides\.Contains\(kvp\.Key\)\) continue;', '') $sw
Test-Mutation 'perf-toggle-not-marked'    $cb ($sw -replace 'MarkSessionOverride\("perf_diagnostics_enabled"\)', '')
Test-Mutation 'scale-not-marked'          $cb ($sw -replace 'MarkSessionOverride\("ui_scale"\)', '')

Write-Host 'CONFIG_OVERRIDE_OK: green anchors + 5 mutations RED'