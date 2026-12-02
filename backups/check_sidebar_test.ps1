$root = Split-Path -Parent $PSScriptRoot
$path = Join-Path $root 'tools/Test-SideBar.ps1'
$tokens = $null
$parseErrors = $null
[System.Management.Automation.Language.Parser]::ParseFile($path, [ref]$tokens, [ref]$parseErrors) | Out-Null
foreach ($e in $parseErrors) { Write-Host (('{0}:{1}: {2} [{3}]' -f $e.Extent.StartLineNumber, $e.Extent.StartColumnNumber, $e.Message, $e.Extent.Text)) }
if ($parseErrors.Count -gt 0) { exit 1 }
Write-Host 'SIDEBAR_PARSE_GREEN'
