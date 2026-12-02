$ErrorActionPreference = 'Stop'
$runDirectory = Join-Path ([System.IO.Path]::GetTempPath()) ("ClassicalEconomics.DamageShare." + [Guid]::NewGuid().ToString('N'))
[System.IO.Directory]::CreateDirectory($runDirectory) | Out-Null
$out = Join-Path $runDirectory 'DamageShareInvariantTest.exe'
$source = Join-Path $PSScriptRoot 'DamageShareInvariantTest.cs'
. (Join-Path $PSScriptRoot 'Resolve-Csc.ps1')

try {
    & $csc @cscPre /nologo /optimize+ /langversion:latest "/out:$out" $source
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    & $out
    exit $LASTEXITCODE
} finally {
    if (Test-Path -LiteralPath $runDirectory) { Remove-Item -LiteralPath $runDirectory -Recurse -Force }
}
