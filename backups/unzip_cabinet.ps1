$ErrorActionPreference='Stop'
$src='E:\code\new\工程\wb\ClassicalEconomics\art_incoming\内阁维多利亚方案_交付包.zip'
$dst='E:\code\new\工程\wb\ClassicalEconomics\art_incoming\_cabinet_victoria'
if (Test-Path $dst) { Remove-Item $dst -Recurse -Force }
Expand-Archive -LiteralPath $src -DestinationPath $dst -Force
Get-ChildItem -Path $dst -Recurse -File | ForEach-Object { "{0}|{1}" -f $_.FullName.Substring($dst.Length+1), $_.Length }
