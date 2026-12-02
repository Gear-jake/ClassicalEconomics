$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $PSScriptRoot
function Fail([string]$m) { Write-Host ("CITY_BORDER_RED: " + $m); exit 1 }
$map = Join-Path $Root "Core\Map\CityBorderMap.cs"
$ins = Join-Path $Root "Core\Map\SmoothBorderMapInstaller.cs"
$main = Join-Path $Root "EconomyModMain.cs"
foreach ($p in @($map, $ins, $main)) { if (-not (Test-Path -LiteralPath $p)) { Fail ("missing:" + (Split-Path -Leaf $p)) } }
$m = Get-Content -LiteralPath $map -Raw -Encoding UTF8
$i = Get-Content -LiteralPath $ins -Raw -Encoding UTF8
$mn = Get-Content -LiteralPath $main -Raw -Encoding UTF8
if ($m -notmatch "nameof\(ZoneCalculator\.redrawZones\)") { Fail "no-redrawzones-prefix" }
if ($m -notmatch "nameof\(ZoneCalculator\.clearCurrentDrawnZones\)") { Fail "no-clear-postfix" }
if ($m -notmatch "calculator\.setDirty\(\)") { Fail "no-setdirty" }
if ($m -notmatch "calculator\.updatePixels\(\)") { Fail "no-updatepixels" }
if ($m -notmatch "CityBorderGeometry\.Sample") { Fail "no-geometry-sampling" }
if ($m -notmatch "checkFadeAndSelectionColors") { Fail "no-native-selection-colors" }
$sd = ([regex]::Matches($m, "calculator\.setDirty\(\)")).Count
$up = ([regex]::Matches($m, "calculator\.updatePixels\(\)")).Count
if ($sd -ne 1) { Fail ("setDirty-once:" + $sd) }
if ($up -ne 1) { Fail ("updatePixels-once:" + $up) }
if ($i -notmatch "PatchAll\(typeof\(CityBorderMap\)\)") { Fail "installer-target" }
if ($m -notmatch "nameof\(ZoneCalculator\.updateAnimationsAndSelections\)") { Fail "render-driver-missing" }
if ($mn -match "Core\.Map\.CityBorderMap\.Tick\(") { Fail "economy-driver-still-present" }
if ($m -match 'if \(visibleShapes\.Count != 0\).*return' -or $m -match '\bready\s*&&\s*pixelsChanged') { Fail 'whole-view-blocks-upload' }
if ($m -notmatch 'if \(stagedZones\.Count != 0 && Time\.unscaledTime >= paintAt\)' -or $m -notmatch 'calculator\.pixels\[t\] = staging\[t\];' -or $m -notmatch 'if \(!IsShapeReady\(zone\)\) continue;') { Fail 'missing-ready-chunk-publication' }
if ($m -match "zone\.city\s*=[^=]") { Fail "must-not-write-zone-owner" }
if ($m -match "zone\.city\s*=[^=]|zone\.setCity") { Fail "must-not-reassign-zone-city" }
foreach ($hook in @('drawCapturingZones', 'applyMetaColorsToZone', 'applyMetaColorsToZoneFull')) {
    if ($m -notmatch [regex]::Escape($hook)) { Fail ('missing-native-gate:' + $hook) }
}
if ($m -notmatch 'CityBorderGeometry\.Sample' -or $m -notmatch 'visualSource\[map' -or $m -notmatch 'SetVisualOwner\(calculator\.getZoneByID') { Fail 'capture-geometry-wiring' }
if ($m -notmatch 'asset == MetaTypeLibrary\.alliance' -or $m -notmatch 'country\.getAlliance\(\)') { Fail 'alliance-mode-wiring' }
if ($m -notmatch 'entry\.Alliance!=alliance' -or $m -notmatch 'edge == 2\) result = entry\.KingdomLine') { Fail 'alliance-palette-and-edge-wiring' }
if ($m -notmatch 'shapeDeadline = BudgetDeadline\(' -or $m -notmatch 'paintDeadline = BudgetDeadline\(' -or $m -notmatch 'Stopwatch\.GetTimestamp\(\) >= shapeDeadline' -or $m -notmatch 'Stopwatch\.GetTimestamp\(\) >= paintDeadline') { Fail 'missing-bounded-frame-work' }
if ($m -notmatch 'if \(stagedZones\.Count >= MaxStagedZones[^\r\n]+break;' -or $m -notmatch 'PerfSections\.End\("BorderTextureUpload", uploadStamp\)') { Fail 'missing-staging-cap-or-upload-timer' }
Write-Host "CITY_BORDER_OK: renderer and occupation wiring checks passed"
exit 0
