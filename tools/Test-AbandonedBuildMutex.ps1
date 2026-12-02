param([string]$LibsDir = '')

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$repositoryRoot = [System.IO.Path]::GetFullPath($root).ToUpperInvariant()
$bytes = [System.Text.Encoding]::UTF8.GetBytes($repositoryRoot)
$sha256 = [System.Security.Cryptography.SHA256]::Create()
$hash = [System.BitConverter]::ToString($sha256.ComputeHash($bytes)).Replace('-', '').Substring(0, 16)
$sha256.Dispose()
$mutexName = "Local\ClassicalEconomicsBuild_$hash"
$shell = (Get-Process -Id $PID).Path
$command = "`$m = New-Object System.Threading.Mutex(`$false, '$mutexName'); `$null = `$m.WaitOne(); exit 0"

# Keep an open handle so the kernel retains the abandoned mutex after the child exits.
# The build is the first waiter after abandonment. Do not probe it by acquiring it here.
$keepAlive = New-Object System.Threading.Mutex($false, $mutexName)
try {
    $owner = Start-Process -FilePath $shell -ArgumentList @('-NoProfile', '-Command', $command) -PassThru
    $owner.WaitForExit()
    if ($owner.ExitCode -ne 0) {
        Write-Host "ABANDONED_BUILD_MUTEX_RED: owner exit $($owner.ExitCode)"
        exit 1
    }

    if (-not $LibsDir -and -not $env:CLASSICALECONOMICS_LIBS) {
        $sharedLibs = Join-Path $root '..\..\共用游戏源码\libs'
        if (Test-Path -LiteralPath (Join-Path $sharedLibs 'NeoModLoader.dll') -PathType Leaf) {
            $LibsDir = $sharedLibs
        }
    }
    & (Join-Path $root 'build_local.ps1') -LibsDir $LibsDir
    if ($LASTEXITCODE -ne 0) {
        Write-Host "ABANDONED_BUILD_MUTEX_RED: build exit $LASTEXITCODE"
        exit $LASTEXITCODE
    }
} finally {
    $keepAlive.Dispose()
}

Write-Host 'ABANDONED_BUILD_MUTEX_GREEN: abandoned owner recovered'
exit 0
