$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$registry = Get-Content -Raw -Encoding UTF8 (Join-Path $root 'UI/KingdomPanelActionRegistry.cs')
$adapter = Get-Content -Raw -Encoding UTF8 (Join-Path $root 'UI/KingdomPanelLegacyAdapters.cs')
$hostCode = Get-Content -Raw -Encoding UTF8 (Join-Path $root 'UI/KingdomPanelHost.cs')
$panel = Get-Content -Raw -Encoding UTF8 (Join-Path $root 'UI/KingdomPanelWindow.cs')
$uiArt = Get-Content -Raw -Encoding UTF8 (Join-Path $root 'UI/UIArt.cs')
$floating = Get-Content -Raw -Encoding UTF8 (Join-Path $root 'UI/FloatingWindow.cs')
$chrome = Get-Content -Raw -Encoding UTF8 (Join-Path $root 'UI/KingdomPanelChrome.cs')
$military = Get-Content -Raw -Encoding UTF8 (Join-Path $root 'UI/KingdomPanelWindow.Military.cs')
$settings = Get-Content -Raw -Encoding UTF8 (Join-Path $root 'UI/SettingsWindow.cs')
$prefs = Get-Content -Raw -Encoding UTF8 (Join-Path $root 'Services/UiPrefs.cs')
$bad = [System.Collections.Generic.List[string]]::new()
if (-not $registry.Contains('public static bool Register(') -or -not $registry.Contains('UnregisterOwner')) { $bad.Add('registry public lifecycle missing') }
if (-not $registry.Contains('TryOpen(') -or -not $registry.Contains('CanOpen')) { $bad.Add('safe module-owned open callback missing') }
if (-not $adapter.Contains('ParliamentWindow') -or -not $adapter.Contains('GetVassals')) { $bad.Add('DiplomacyOverhaul adapter/vassal bridge missing') }
if (-not $hostCode.Contains('addCallbackShow') -or -not $hostCode.Contains('addCallbackHide')) { $bad.Add('host must follow native ScrollWindow lifecycle') }
if ($hostCode -match 'Harmony|PatchAll|AccessTools') { $bad.Add('host must not Harmony-patch KingdomWindow methods') }
if (-not $panel.Contains('KingdomPanelHost.Install()') -or -not $panel.Contains('CreateHostedWindow')) { $bad.Add('panel is not attached to native host') }
if ($panel.Contains('kp_tab_trend') -or $panel.Contains('kp_tab_culture')) { $bad.Add('v5 must omit trend/culture standalone tabs') }
# 【架构④】城市名册行已搬到 UI/CitiesRowsProvider.cs（IRowsProvider），门禁跟着文件走
$cityRows = ''
$cityRowsHit = Get-ChildItem -Path (Split-Path -Parent $PSScriptRoot) -Recurse -Filter 'CitiesRowsProvider.cs' -ErrorAction SilentlyContinue | Select-Object -First 1
if ($cityRowsHit) { $cityRows = Get-Content -Raw -Encoding UTF8 $cityRowsHit.FullName }
if (-not ($panel.Contains('getLoyalty') -or $cityRows.Contains('getLoyalty'))) { $bad.Add('native city loyalty missing') }
if (-not $panel.Contains('KingdomPanelLinksEnabled')) { $bad.Add('external module link display setting missing') }
if (-not $settings.Contains('settings_kingdom_links')) { $bad.Add('link switch must live in Mod Settings') }
if (-not $prefs.Contains('KingdomPanelLinksEnabled = dto.KingdomPanelLinksEnabled')) { $bad.Add('link display setting must persist') }
if (-not $military.Contains('equipment_subtype') -or $military.Contains("'骑兵'")) { $bad.Add('military must group by weapon and omit cavalry') }
if (-not $hostCode.Contains('GetChild(0)')) { $bad.Add('native Background child must be the sizing baseline') }
if (-not $hostCode.Contains('HorizontalExpandFactor = 2.4f') -or -not $hostCode.Contains('MaxViewportWidthRatio = 0.78f') -or -not $hostCode.Contains('HeightExpandFactor = 1.12f') -or -not $hostCode.Contains('MaxViewportHeightRatio = 0.72f')) { $bad.Add('panel must fill the large target frame (88% x 80%)') }
if (-not $hostCode.Contains('_nativeFrameScreenRect.width * HorizontalExpandFactor')) { $bad.Add('width must expand the measured full native frame') }
if (-not $hostCode.Contains('Screen.width * MaxViewportWidthRatio') -or -not $hostCode.Contains('SetHostedFrame')) { $bad.Add('expanded width must adapt to screen resolution') }
if (-not $hostCode.Contains('_backgroundFrameSize = _backgroundRect.rect.size')) { $bad.Add('use rendered native Background bounds, not sizeDelta') }
if (-not $hostCode.Contains('MeasureNativeFrameScreenRect()') -or -not $hostCode.Contains('_scroll.transform_scrollRect') -or -not $hostCode.Contains('_scroll.transform_viewport')) { $bad.Add('native frame must include the full visible scroll area') }
if (-not $hostCode.Contains('ScreenPointToLocalPointInRectangle')) { $bad.Add('native frame screen bounds must map into hosted canvas units') }
if (-not $panel.Contains('SetHostedFrame')) { $bad.Add('host must pass measured frame size and position') }
if ($panel -match 'Mathf.Max\(660f' -or -not $panel.Contains('pageScale')) { $bad.Add('page layout must scale to the measured viewport instead of clipping') }
if (-not $panel.Contains('private const float RowH = 28f') -or -not $panel.Contains('private void NavItem(') -or -not $panel.Contains('20f, Gold, TextAnchor.MiddleCenter') -or -not $panel.Contains('private void Stripe()')) { $bad.Add('panel typography and zebra rows must be enlarged') }
if (-not (Test-Path (Join-Path $root 'UI/KingdomPanelChrome.cs')) -or -not $panel.Contains('BuildClassicalChrome()') -or $panel.Contains('ui/emw/napoleonic_window')) { $bad.Add('panel must draw its own explicit bronze chrome') }
if (-not $chrome.Contains('public partial class KingdomPanelWindow')) { $bad.Add('chrome must be a partial of the kingdom panel') }
if (-not $floating.Contains('UseVanillaSkin || customPanel != null')) { $bad.Add('custom frame content mask must stay transparent so the texture center shows') }
if ($floating -notmatch 'customPanel == null') { $bad.Add('custom frame must not receive a second vanilla-style underline/border') }
if (-not $hostCode.Contains('_backgroundGroup.alpha = 0f') -or -not $hostCode.Contains('RestoreNativeBackground')) { $bad.Add('native visuals must hide during hosting and restore on unload') }
if (-not $hostCode.Contains('MeasureNativeFrameScreenRect()') -or -not $hostCode.Contains('_scroll.transform_scrollRect') -or -not $hostCode.Contains('_scroll.transform_viewport')) { $bad.Add('native panel frame must include the scroll viewport, not only the header background') }
if (-not $hostCode.Contains('_backgroundGroup.alpha = 0f') -or -not $hostCode.Contains('_backgroundGroup.blocksRaycasts = false')) { $bad.Add('hide all vanilla panel visuals behind the hosted replacement') }
if (-not $hostCode.Contains('RestoreNativeBackground')) { $bad.Add('restore vanilla panel visuals on native hide') }
if ($hostCode.Contains('_backgroundRect.sizeDelta = HostedSize')) { $bad.Add('do not mutate the native frame rect; size only the replacement') }
if (-not $panel.Contains('_hostController.HostedSize')) { $bad.Add('panel size must follow the responsive host size') }
if ($panel -match 'ClearContent\(\);\s*EnsureDim\(\);') { $bad.Add('hosted panel must not dim the full game view') }
if ($panel.Contains('if (_dim != null) _dim.SetActive(visible);')) { $bad.Add('hosted dim layer is still activated') }
if ($bad.Count -gt 0) { $bad | ForEach-Object { Write-Host ('KINGDOM_PANEL_RED: ' + $_) }; exit 1 }
Write-Host 'KINGDOM_PANEL_GREEN: native host, public jump registry, legacy adapter, loyalty, weapon roster'
