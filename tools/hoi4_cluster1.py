import io, os
p = r"E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs"
s = io.open(p, encoding="utf-8").read()

# 1) 结构体改成带点集与去重 key 的条目
s = s.replace("""        private struct CurvedItem
        {
            internal long Id;
            internal string Text;
            internal Color Color;
            internal bool IsRegion;
        }""",
"""        private sealed class CurvedItem
        {
            internal string Key;                 // 去重键：实体 id + 岛屿序号（飞地各自算位置）
            internal string Text;
            internal Color Color;
            internal long EntityId;
            internal readonly List<Vector2> Points = new List<Vector2>(32);
        }""")

# 2) KingdomSource 改为按岛屿分组（飞地各自一块）
s = s.replace("""        private static List<CurvedItem> KingdomSource()
        {
            var outList = new List<CurvedItem>(64);
            var list = World.world != null && World.world.kingdoms != null ? World.world.kingdoms.list : null;
            if (list == null) return outList;
            for (int i = 0; i < list.Count; i++)
            {
                var k = list[i];
                if (k == null || k.isRekt() || k.data == null) continue;
                string name = null;
                try { name = k.name; } catch (Exception) { }
                if (string.IsNullOrEmpty(name)) continue;
                outList.Add(new CurvedItem { Id = k.id, Text = name.ToUpperInvariant(), Color = SafeColor(k), IsRegion = false });
            }
            return outList;
        }""",
"""        /// <summary>
        /// 王国 → 按「岛屿」分组：同一王国的飞地/跨海领土各自成为一条标签，位置单独计算，
        /// 避免整国用一个中心点导致名字叠在别人头上（HoI4 Country Names 的 Exclaves 思路）。
        /// </summary>
        private static List<CurvedItem> KingdomSource()
        {
            var outList = new List<CurvedItem>(64);
            var list = World.world != null && World.world.kingdoms != null ? World.world.kingdoms.list : null;
            if (list == null) return outList;
            var groups = new Dictionary<object, CurvedItem>();
            for (int i = 0; i < list.Count; i++)
            {
                var k = list[i];
                if (k == null || k.isRekt() || k.data == null) continue;
                string name = null;
                try { name = k.name; } catch (Exception) { }
                if (string.IsNullOrEmpty(name)) continue;
                Color col = SafeColor(k);
                groups.Clear();
                int idx = 0;
                if (k.cities != null)
                {
                    for (int c = 0; c < k.cities.Count; c++)
                    {
                        var city = k.cities[c];
                        var t = city != null ? city.getTile() : null;
                        if (t == null) continue;
                        object island = null;
                        try { island = t.region != null ? (object)t.region.island : null; } catch (Exception) { }
                        if (island == null) island = "none";
                        CurvedItem item;
                        if (!groups.TryGetValue(island, out item))
                        {
                            item = new CurvedItem { Key = k.id + "#" + (idx++), Text = name.ToUpperInvariant(), Color = col, EntityId = k.id };
                            groups[island] = item;
                            outList.Add(item);
                        }
                        item.Points.Add(new Vector2(t.posV3.x, t.posV3.y));
                    }
                }
                if (k.cities == null || k.cities.Count == 0)
                {
                    var cap = k.capital != null ? k.capital.getTile() : null;
                    if (cap != null)
                        outList.Add(new CurvedItem { Key = k.id + "#0", Text = name.ToUpperInvariant(), Color = col, EntityId = k.id, Points = { new Vector2(cap.posV3.x, cap.posV3.y) } });
                }
            }
            return outList;
        }""")

io.open(p, "w", encoding="utf-8", newline="\n").write(s)
print("PART1")
