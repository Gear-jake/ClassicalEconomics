import io, os, re
p = r"E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs"
s = io.open(p, encoding="utf-8").read()

# 1) 文字颜色回到国色（只让描边自适应）
s = s.replace("""                var textCol = TextColorFor(color);
                var outCol = OutlineColorFor(color);
                if (ch.Main != null) { ch.Main.text = letter; ch.Main.color = textCol; }
                for (int o = 0; o < ch.Outlines.Length; o++)
                    if (ch.Outlines[o] != null) { ch.Outlines[o].text = letter; ch.Outlines[o].color = outCol; }""",
"""                // 【用户口径】字就是国家色，只有描边按明暗自适应保证可读
                var outCol = OutlineColorFor(color);
                if (ch.Main != null) { ch.Main.text = letter; ch.Main.color = color; }
                for (int o = 0; o < ch.Outlines.Length; o++)
                    if (ch.Outlines[o] != null) { ch.Outlines[o].text = letter; ch.Outlines[o].color = outCol; }""")

# 2) 旋转恢复：沿切线方向（A4 模组那种方向感）
s = s.replace("""                ch.Root.transform.position = new Vector3(pos.x, pos.y, 0f);
                // 汉字不跟着切线转，保持正立——只是位置沿弧线排布
                ch.Root.transform.rotation = Quaternion.identity;""",
"""                ch.Root.transform.position = new Vector3(pos.x, pos.y, 0f);
                // 【用户口径】方向性照 A4 模组：字跟着弧线切线旋转
                ch.Root.transform.rotation = Quaternion.Euler(0f, 0f, charDeg);""")
s = s.replace("""                Vector2 pos = (1 - t) * (1 - t) * p0 + 2 * (1 - t) * t * p1 + t * t * p2;
                var ch = label.Chars[i];""",
"""                Vector2 pos = (1 - t) * (1 - t) * p0 + 2 * (1 - t) * t * p1 + t * t * p2;
                Vector2 tang = 2 * (1 - t) * (p1 - p0) + 2 * t * (p2 - p1);
                float charDeg = Mathf.Atan2(tang.y, tang.x) * Mathf.Rad2Deg;
                var ch = label.Chars[i];""")

# 3) 联盟恢复「每块领土一个名字」
s = s.replace("""                    Color col = SafeColor(al);
                    // 【2026-11-18 修】联盟名**整个联盟一个**（不再按岛屿拆）：
                    // 拆岛屿会让名字跑到小岛上去，主大陆反而没名字（用户实测）。
                    var whole = new Item { Key = "A" + al.id, Text = name.ToUpperInvariant(), Color = col };
                    outList.Add(whole);""",
"""                    Color col = SafeColor(al);
                    // 【用户口径】每块领土都要有自己的名字（A4 模组就是这样）：按岛屿分组，各自一个标签
                    groups.Clear();
                    int idx = 0;""")
s = s.replace("""                                whole.Points.Add(new Vector2(t.posV3.x, t.posV3.y));""",
"""                                Item item;
                                if (!groups.TryGetValue(island, out item))
                                {
                                    item = new Item { Key = "A" + al.id + "#" + (idx++), Text = name.ToUpperInvariant(), Color = col };
                                    groups[island] = item;
                                    outList.Add(item);
                                }
                                item.Points.Add(new Vector2(t.posV3.x, t.posV3.y));""")

io.open(p, "w", encoding="utf-8", newline="\n").write(s)
print("PATCHED")
