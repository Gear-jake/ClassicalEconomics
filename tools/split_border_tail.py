import io, os
root = r"E:/code/new/工程/wb/ClassicalEconomics"
src_path = os.path.join(root, "Core/Map/CityBorderMap.cs")
s = io.open(src_path, encoding="utf-8").read()
idx = s.index("namespace EconomyMod.Core.Map")
usings = s[:idx].strip() + "\n"
s = s.replace("internal static class CityBorderMap", "internal static partial class CityBorderMap", 1)

marker = "        internal static City CityAt("
start = s.index(marker)
# 找到类的收尾：从 start 起最后一个 "    }\n}" 结构
tail_end = s.rstrip().rfind("}")
# 保留类结尾前的两个收尾层级：class 的 "    }" 与 namespace 的 "}"
nl = s.rstrip().rfind("\n    }")
body = s[start:nl]
rest = s[:start] + "\n    }\n}\n"
header = usings + """
namespace EconomyMod.Core.Map
{
    /// <summary>平滑边境 · 专题图层导出与 Harmony 钩子（CityBorderMap 的 partial 分区）。</summary>
    internal static partial class CityBorderMap
    {
"""
io.open(os.path.join(root, "Core/Map/CityBorderMap.Overlay.cs"), "w", encoding="utf-8", newline="\n").write(
    header + "\n".join(line[4:] if line.startswith("    ") else line for line in body.split("\n")) + "\n    }\n}\n")
io.open(src_path, "w", encoding="utf-8", newline="\n").write(rest)
print("MOVED %d lines" % body.count("\n"))
