import io, re, os
root = r"E:/code/new/工程/wb/ClassicalEconomics"
src_path = os.path.join(root, "Core/Map/CityBorderMap.cs")
s = io.open(src_path, encoding="utf-8").read()
idx = s.index("namespace EconomyMod.Core.Map")
usings = s[:idx].strip() + "\n"
s = s.replace("internal static class CityBorderMap", "internal static partial class CityBorderMap", 1)

def find_member(text, name):
    m = re.search(r"(?m)^        (?:\[[^\]]*\]\s*)?(?:private|internal|public)\s+(?:static\s+)?[A-Za-z_<>\[\],\. ]+\s+" + name + r"\s*(\(|=>)", text)
    if not m: return None
    start = m.start()
    if m.group(1) == "=>":
        end = text.index(";", m.end()) + 1
        return (start, end)
    i = text.index("{", m.start()); depth = 0
    while i < len(text):
        c = text[i]
        if c == "{": depth += 1
        elif c == "}":
            depth -= 1
            if depth == 0: return (start, i + 1)
        i += 1
    return None

HEADER = usings + """
namespace EconomyMod.Core.Map
{
    /// <summary>平滑边境 · %FEATURE%（CityBorderMap 的 partial 分区）。</summary>
    internal static partial class CityBorderMap
    {
%BODY%
    }
}
"""
groups = {
    "Paint": ("逐格上色（Palettes / Paint / Edge / 分割级别）",
              ["Palettes","PaletteAlliance","Paint","Equal","IsWater","CityRelation","CityRelAt",
               "NeighborRelation","RelationOf","Rim","Outer","CaptureSide","Edge"]),
    "Overlay": ("专题图层导出（PaintOverlay / OverlayCityAt / CityAt）",
                ["CityAt","PaintOverlay","OverlayEdge","OverlayCityAt"]),
    "Patches": ("Harmony 钩子与诊断（redrawZones / colorZones / inspectCity）",
                ["LogSkip","Cleared","Invalidated","Terrain","Highlight","HighlightPooled","CaptureSprites","Inspect"]),
}
report = []
for part, (desc, names) in groups.items():
    moved = []
    for name in names:
        rng = find_member(s, name)
        if not rng:
            report.append("%s:%s MISS" % (part, name)); continue
        moved.append(s[rng[0]:rng[1]])
        s = s[:rng[0]] + s[rng[1]:]
    if moved:
        body = "\n\n".join(moved)
        body = "\n".join(("\n".join(line[4:] if line.startswith("    ") else line for line in chunk.split("\n"))) for chunk in body.split("\n\n"))
        io.open(os.path.join(root, "Core/Map/CityBorderMap.%s.cs" % part), "w", encoding="utf-8", newline="\n").write(
            HEADER.replace("%FEATURE%", desc).replace("%BODY%", body))
        report.append("%s:%d" % (part, len(moved)))
io.open(src_path, "w", encoding="utf-8", newline="\n").write(s)
print("|".join(report))
