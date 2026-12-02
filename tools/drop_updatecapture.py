import io, re, os
p = r"E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs"
s = io.open(p, encoding="utf-8").read()
m = re.search(r"(?m)^        /// <summary>占领推进[\s\S]*?private static void UpdateCapture\(\)", s)
start = m.start() if m else s.index("        private static void UpdateCapture()")
i = s.index("{", start); depth = 0
while i < len(s):
    c = s[i]
    if c == "{": depth += 1
    elif c == "}":
        depth -= 1
        if depth == 0: break
    i += 1
s = s[:start] + s[i+1:].lstrip("\n")
io.open(p, "w", encoding="utf-8", newline="\n").write(s)
print("REMOVED")
