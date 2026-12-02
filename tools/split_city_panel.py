import io, re, os
root = r"E:/code/new/工程/wb/ClassicalEconomics"
src_path = os.path.join(root, "UI/CityPanelWindow.cs")
s = io.open(src_path, encoding="utf-8").read()
s = s.replace("public class CityPanelWindow", "public partial class CityPanelWindow", 1)

idx = s.index("namespace EconomyMod.UI")
usings = s[:idx].strip() + "\n"

def find_method(text, name):
    m = re.search(r"(?m)^        (?:private|public|internal) [A-Za-z<>\[\],\. ]+ " + name + r"\(", text)
    if not m: return None
    start = m.start(); i = text.index("{", start); depth = 0
    while i < len(text):
        c = text[i]
        if c == "{": depth += 1
        elif c == "}":
            depth -= 1
            if depth == 0: return (start, i + 1)
        i += 1
    return None

header = usings + """
namespace EconomyMod.UI
{
    /// <summary>城市面板 · %FEATURE% 分区（从 CityPanelWindow 拆出）。</summary>
    public partial class CityPanelWindow
    {
%BODY%
    }
}
"""
targets = [("BuildEconomy", "Economy", "经济页（税率滑条与特产）"),
           ("BuildPopulation", "Population", "人口页"),
           ("BuildBuildings", "Buildings", "设施页（工厂/书院）"),
           ("BuildRelations", "Relations", "关系页（跳转原版窗口）")]
out = []
for name, part, desc in targets:
    rng = find_method(s, name)
    if not rng:
        out.append((name, "NOT_FOUND")); continue
    body = s[rng[0]:rng[1]]
    body = "\n".join(line[4:] if line.startswith("    ") else line for line in body.split("\n"))
    io.open(os.path.join(root, "UI/CityPanelWindow.%s.cs" % part), "w", encoding="utf-8", newline="\n").write(
        header.replace("%FEATURE%", desc).replace("%BODY%", body))
    s = s[:rng[0]] + s[rng[1]:]
    out.append((name, "MOVED"))
io.open(src_path, "w", encoding="utf-8", newline="\n").write(s)
print("|".join("%s:%s" % (n, st) for n, st in out))
