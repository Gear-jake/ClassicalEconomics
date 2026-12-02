#!/usr/bin/env bash
set -u
powershell -NoProfile -Command 'foreach ($f in @("Core\Map\CityBorderMap.cs","Core\Map\CityBorderMap.Overlay.cs","Core\Map\CityBorderMap.Canvas.cs")) { if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f -Force -ErrorAction Stop; Write-Host ("removed " + $f) } else { Write-Host ("absent " + $f) } }'
echo "ps_exit=$?"
