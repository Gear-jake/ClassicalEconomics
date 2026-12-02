$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$tmp = Join-Path ([System.IO.Path]::GetTempPath()) ('CE.Observation.' + [Guid]::NewGuid().ToString('N'))
. (Join-Path $PSScriptRoot 'Resolve-Csc.ps1')
$exe = Join-Path $tmp 'ObservationInvariantTest.exe'
[System.IO.Directory]::CreateDirectory($tmp) | Out-Null
try {
    & $csc @cscPre /nologo /langversion:latest /codepage:65001 "/out:$exe" (Join-Path $PSScriptRoot 'ObservationInvariantTest.cs') (Join-Path $root 'Core\Treasury\AnnualAudit.cs') (Join-Path $root 'Core\Telemetry\AnnualTelemetry.cs') (Join-Path $root 'Core\LogGate.cs')
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    & $exe $tmp
    $code = $LASTEXITCODE
    if ($code -ne 0) {
        Write-Host "OBSERVATION_RED: observation fixture exited $code"
        exit $code
    }
    Write-Host 'OBSERVATION_GREEN: audit, CSV and log speed behavior verified'
    exit 0
} finally {
    Remove-Item -LiteralPath $tmp -Recurse -Force
}
