# 重启 WorldBox 的唯一入口：先确认没有旧进程，再启动，并校验只有 1 个实例。
# 之前直接 Start-Process 会让旧实例继续跑，结果开着好几个游戏窗口。
$ErrorActionPreference = 'Stop'
$exe = 'D:\Program Files (x86)\Steam\steamapps\common\worldbox\worldbox.exe'
$dir = 'D:\Program Files (x86)\Steam\steamapps\common\worldbox'

function Get-WorldBox { @(Get-Process worldbox -ErrorAction SilentlyContinue) }

$old = Get-WorldBox
if ($old.Count -gt 0) {
    Write-Output ("CLOSING " + $old.Count + " existing instance(s): " + (($old | ForEach-Object { $_.Id }) -join ','))
    $old | ForEach-Object { try { $_.CloseMainWindow() | Out-Null } catch { } }
    for ($i = 0; $i -lt 20; $i++) {
        Start-Sleep -Milliseconds 500
        if ((Get-WorldBox).Count -eq 0) { break }
    }
    $still = Get-WorldBox
    if ($still.Count -gt 0) {
        Write-Output ("FORCE STOP " + $still.Count + " left over")
        $still | ForEach-Object { try { Stop-Process -Id $_.Id -Force } catch { } }
        Start-Sleep -Seconds 2
    }
}

$left = Get-WorldBox
if ($left.Count -ne 0) { Write-Output ("ABORT: still " + $left.Count + " running"); exit 2 }

$r = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{ CommandLine = '"' + $exe + '"'; CurrentDirectory = $dir }
Start-Sleep -Seconds 12
$now = Get-WorldBox
Write-Output ("LAUNCHED rc=" + $r.ReturnValue + " count=" + $now.Count + " ids=" + (($now | ForEach-Object { $_.Id }) -join ','))
if ($now.Count -ne 1) { exit 3 }
