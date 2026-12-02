import io, os, re
p = r"E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs"
s = io.open(p, encoding="utf-8").read()

# 1) 用「按到征服者边界的距离排序」重建 UpdateFrontier（连续推进，不再用原版集合）
start = s.find("        private static void UpdateFrontier()")
if start < 0:
    print("NO_METHOD"); raise SystemExit
i = s.index("{", start); depth = 0
while i < len(s):
    if s[i] == "{": depth += 1
    elif s[i] == "}":
        depth -= 1
        if depth == 0: break
    i += 1
end = i + 1
new_method = '''        private static int _frontierSig = -1;
        private static void UpdateFrontier()
        {
            // 【2026-11-18 战线 v3】原版 getListToDraw 给出的 zone 集合不是「从边界连片推进」，
            // 会出现领地中间先丢一块。这里改成：按「到征服者边界的 Chebyshev 距离」排序，
            // 取最近的 N 块（N = 进度 × 该城 zone 数）⇒ 真正的战线从交界处往里推。
            frontierZones.Clear();
            try { if (paintSource.Length == source.Length) Array.Copy(source, paintSource, source.Length); } catch (Exception) { }
            int sig = 0;
            try
            {
                var cities = World.world != null && World.world.cities != null ? World.world.cities.list : null;
                if (cities == null) return;
                for (int i = 0; i < cities.Count; i++)
                {
                    var city = cities[i];
                    if (city == null || city.data == null || city.zones == null || city.zones.Count == 0) continue;
                    var cap = city.being_captured_by;
                    float prog = Mathf.Clamp01(city.last_visual_capture_ticks / 100f);
                    if (cap == null || cap.data == null || !cap.isAlive() || prog <= 0f) continue;

                    // 征服者的边界坐标（用它的城市 zone 坐标近似）
                    var capPts = new List<int>(256);
                    if (cap.cities != null)
                        for (int ci = 0; ci < cap.cities.Count; ci++)
                        {
                            var cc = cap.cities[ci];
                            if (cc == null || cc.zones == null) continue;
                            for (int zz = 0; zz < cc.zones.Count; zz++)
                            {
                                var cz = cc.zones[zz];
                                if (cz != null) capPts.Add((cz.x << 16) ^ (cz.y & 0xFFFF));
                            }
                        }
                    if (capPts.Count == 0) continue;

                    // 本城每个 zone 到征服者最近距离
                    var list = new List<KeyValuePair<int, TileZone>>(city.zones.Count);
                    for (int zz = 0; zz < city.zones.Count; zz++)
                    {
                        var z = city.zones[zz];
                        if (z == null) continue;
                        int best = int.MaxValue;
                        for (int k = 0; k < capPts.Count; k++)
                        {
                            int px = capPts[k] >> 16, py = (short)(capPts[k] & 0xFFFF);
                            int d = Math.Max(Math.Abs(z.x - px), Math.Abs(z.y - py));
                            if (d < best) { best = d; if (best == 0) break; }
                        }
                        list.Add(new KeyValuePair<int, TileZone>(best, z));
                    }
                    list.Sort((a, b) => a.Key.CompareTo(b.Key));

                    int n = (int)(prog * list.Count);
                    if (n <= 0) continue;
                    for (int k = 0; k < n; k++)
                    {
                        var z = list[k].Value;
                        if (z == null) continue;
                        frontierZones.Add(z.id);
                        if (z.id >= 0 && z.id < paintSource.Length) paintSource[z.id] = cap.id + CapturerOffset;
                        sig = (sig * 31 + z.id) & 0x7FFFFFFF;
                    }
                }
            }
            catch (Exception) { }
            try
            {
                if (calculator != null && sig != _frontierSig)
                {
                    _frontierSig = sig;
                    foreach (int zid in frontierZones)
                    {
                        reshape.Add(zid);
                        var zn = calculator.getZoneByID(zid);
                        if (zn != null && zn.neighbours_all != null)
                            for (int i = 0; i < zn.neighbours_all.Length; i++)
                                if (zn.neighbours_all[i] != null) reshape.Add(zn.neighbours_all[i].id);
                    }
                }
            }
            catch (Exception) { }
        }'''
s = s[:start] + new_method + s[end:]

# 2) 重新接线 UpdateFrontier（每 scan 调一次）
s = s.replace("            if(Time.unscaledTime>=scanAt){scanAt=Time.unscaledTime+.15f;Scan();",
              "            if(Time.unscaledTime>=scanAt){scanAt=Time.unscaledTime+.15f;Scan();UpdateFrontier();")

# 3) 绘制重新读 paintOwner（三处）
s = s.replace("                int t=tile.data.tile_id,c=owner[t];", "                int t=tile.data.tile_id,c=(paintOwner.Length==owner.Length?paintOwner[t]:owner[t]);")
s = s.replace("            int t=tile.data.tile_id;if(water[t])return;int other=owner[t];if(other==current)return;",
              "            int t=tile.data.tile_id;if(water[t])return;int other=(paintOwner.Length==owner.Length?paintOwner[t]:owner[t]);if(other==current)return;")
s = s.replace("            if(tile==null)return false;int t=tile.data.tile_id;if(owner[t]!=current)return false;",
              "            if(tile==null)return false;int t=tile.data.tile_id;if((paintOwner.Length==owner.Length?paintOwner[t]:owner[t])!=current)return false;")
io.open(p, "w", encoding="utf-8", newline="\n").write(s)
print("PATCHED")
