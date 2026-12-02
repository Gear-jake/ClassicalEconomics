import io, re, sys, os
root = r"E:/code/new/工程/wb/ClassicalEconomics"
src_path = os.path.join(root, "UI/KingdomPanelWindow.cs")
s = io.open(src_path, encoding="utf-8").read()

s = s.replace("public class KingdomPanelWindow : FloatingWindow",
              "public partial class KingdomPanelWindow : FloatingWindow", 1)

def find_method(text, name):
    m = re.search(r"(?m)^        private void " + name + r"\(", text)
    if not m: return None
    start = m.start()
    i = text.index("{", start)
    depth = 0
    while i < len(text):
        c = text[i]
        if c == "{": depth += 1
        elif c == "}":
            depth -= 1
            if depth == 0:
                return (start, i + 1)
        i += 1
    return None

header = """using System;
using UnityEngine;
using UnityEngine.UI;

namespace EconomyMod.UI
{
    /// <summary>王国面板 · %FEATURE% 分区（从 KingdomPanelWindow 拆出，保持 partial 成员可直接访问）。</summary>
    public partial class KingdomPanelWindow
    {
%BODY%
    }
}
"""
targets = [("BuildTech", "Tech", "科技页与科技树"),
           ("BuildTrend", "Trend", "趋势页（GDP 柱状图）"),
           ("BuildCulture", "Culture", "文化页（宗教+书籍+政策）")]
out = []
for name, part, desc in targets:
    rng = find_method(s, name)
    if not rng:
        out.append((name, "NOT_FOUND")); continue
    body = s[rng[0]:rng[1]]
    # 去缩进 4 空格以便放进新命名空间层级
    body = "\n".join(line[4:] if line.startswith("    ") else line for line in body.split("\n"))
    path = os.path.join(root, "UI/KingdomPanelWindow.%s.cs" % part)
    io.open(path, "w", encoding="utf-8", newline="\n").write(header.replace("%FEATURE%", desc).replace("%BODY%", body))
    s = s[:rng[0]] + s[rng[1]:]
    out.append((name, "MOVED"))

io.open(src_path, "w", encoding="utf-8", newline="\n").write(s)
print("|".join("%s:%s" % (n, st) for n, st in out))
