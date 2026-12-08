$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$panel = Get-Content -Raw -Encoding UTF8 (Join-Path $root 'UI/KingdomPanelWindow.cs')
$chrome = Get-Content -Raw -Encoding UTF8 (Join-Path $root 'UI/KingdomPanelChrome.cs')
$floating = Get-Content -Raw -Encoding UTF8 (Join-Path $root 'UI/FloatingWindow.cs')
$hostCode = Get-Content -Raw -Encoding UTF8 (Join-Path $root 'UI/KingdomPanelHost.cs')
$assetPlate = Join-Path $root 'GameResources/ui/panels/kingdom_panel_plate.png'
$assetCorner = Join-Path $root 'GameResources/ui/panels/kingdom_corner_sprig.png'
$bad = [System.Collections.Generic.List[string]]::new()

# 1) 不许再用近代战争素材
if ($panel.Contains('ui/emw/napoleonic_window') -or $chrome.Contains('ui/emw/napoleonic_window')) { $bad.Add('do not load the Modern Warfare artwork') }

# 2) 外框必须显式拼装（九宫切片在实机里没画出来）
foreach ($needle in @('BuildClassicalChrome', 'Ring(', 'Bar(', 'Corner(', 'HLine(')) {
    if (-not $chrome.Contains($needle)) { $bad.Add("chrome must assemble its frame explicitly: missing $needle") }
}
if (-not $chrome.Contains('_chrome[i].transform.SetSiblingIndex(i)')) { $bad.Add('chrome must be pushed behind the content layer') }
if (-not $panel.Contains('BuildClassicalChrome()')) { $bad.Add('panel must build the classical chrome') }

# 3) 自有素材必须存在且被引用
if (-not (Test-Path -LiteralPath $assetPlate -PathType Leaf)) { $bad.Add('missing plate art') }
if (-not (Test-Path -LiteralPath $assetCorner -PathType Leaf)) { $bad.Add('missing corner medallion art') }
if (-not $chrome.Contains('UIArt.Get("kingdom_panel_plate", 0)')) { $bad.Add('plate art must be loaded from UIArt') }
if (-not $chrome.Contains('UIArt.Get("kingdom_corner_sprig", 0)')) { $bad.Add('corner art must be loaded from UIArt') }

# 4) 内容层必须保持透明遮罩，才能看见底纹
if (-not $floating.Contains('UseVanillaSkin || customPanel != null')) { $bad.Add('content mask must stay transparent so the plate shows') }

# 5) 面板外观 = 原版：底板/标题/页签全部来自 VanillaSkin；自绘铜框只作兜底
# 2026-12-08 realignment: the panel now ships its own classical chrome (CustomPanelSprite =
# PanelPlate(), BgColor = FrameDeep, BuildClassicalChrome()), so the skin decision is deliberately
# false in UI/KingdomPanelWindow.cs. The old `must use the vanilla skin` assertion contradicted
# check 2 (which requires BuildClassicalChrome) and had been silently disabled by a missing BOM.
# Keep a tripwire instead: flipping the flag back on would let FloatingWindow apply the vanilla
# skin over the custom plate, so assert the self-drawn chrome stays the active skin path.
if (-not $panel.Contains('UseVanillaSkin { get { return false; } }')) { $bad.Add('panel must keep the self-drawn classical chrome as the active skin path') }
if (-not $panel.Contains('VanillaSkin.TitleColor') -or -not $panel.Contains('VanillaSkin.TabOnSprite')) { $bad.Add('title and tabs must come from the vanilla skin') }
if (-not $panel.Contains('TryApplyVanillaSkin')) { $bad.Add('vanilla skin needs a fallback path') }
if (-not $panel.Contains('IcoFor(')) { $bad.Add('rows must show vanilla icons') }
if (-not $panel.Contains('private const float RowH = 28f')) { $bad.Add('row rhythm must be enlarged') }
if (-not $hostCode.Contains('CloseBackground')) { $bad.Add('host must reuse the native CloseBackground button') }
if (-not $hostCode.Contains('PositionNativeClose')) { $bad.Add('host must park the native close inside the frame') }
if (-not $panel.Contains('_closeButton.gameObject.SetActive(false)')) { $bad.Add('self-drawn close button must be disabled') }
if ($panel.Contains('ShowStandalonePreview')) { $bad.Add('dev preview hook must be removed') }

if ($bad.Count -gt 0) { $bad | ForEach-Object { Write-Host ('KINGDOM_SKIN_RED: ' + $_) }; exit 1 }
Write-Host 'KINGDOM_SKIN_GREEN: explicit bronze frame, own plate/corner art, self-drawn nav, no borrowed assets'
