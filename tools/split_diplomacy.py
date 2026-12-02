import io, re, os
root = r"E:/code/new/工程/wb/ClassicalEconomics"
src_path = os.path.join(root, "UI/KingdomPanelWindow.cs")
s = io.open(src_path, encoding="utf-8").read()
idx = s.index("namespace EconomyMod.UI")
usings = s[:idx].strip() + "\n"
def find_method(text, name):
    m = re.search(r"(?m)^        private void " + name + r"\(", text)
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
rng = find_method(s, "BuildDiplomacy")
if not rng:
    print("NOT_FOUND"); raise SystemExit
body = s[rng[0]:rng[1]]
body = "\n".join(line[4:] if line.startswith("    ") else line for line in body.split("\n"))
header = usings + """
namespace EconomyMod.UI
{
    /// <summary>王国面板 · 外交页（战争/联盟/商路/关系）。</summary>
    public partial class KingdomPanelWindow
    {
%BODY%
    }
}
"""
io.open(os.path.join(root, "UI/KingdomPanelWindow.Diplomacy.cs"), "w", encoding="utf-8", newline="\n").write(header.replace("%BODY%", body))
s = s[:rng[0]] + s[rng[1]:]
io.open(src_path, "w", encoding="utf-8", newline="\n").write(s)
print("MOVED")
