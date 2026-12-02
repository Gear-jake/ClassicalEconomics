import io, os
root = r"E:/code/new/工程/wb/ClassicalEconomics"
src = io.open(os.path.join(root, "UI/KingdomPanelWindow.cs"), encoding="utf-8").read()
idx = src.index("namespace EconomyMod.UI")
usings = src[:idx].strip() + "\n"
for part in ["Tech", "Trend", "Culture"]:
    p = os.path.join(root, "UI/KingdomPanelWindow.%s.cs" % part)
    t = io.open(p, encoding="utf-8").read()
    tidx = t.index("namespace EconomyMod.UI")
    t = usings + "\n" + t[tidx:]
    io.open(p, "w", encoding="utf-8", newline="\n").write(t)
print("OK")
