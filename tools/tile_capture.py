import io
p = r"E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs"
s = io.open(p, encoding="utf-8").read()

# fields
s = s.replace("        private static long[] paintSource = Array.Empty<long>();",
"""        private static long[] paintSource = Array.Empty<long>();
        // 【SB 做法】逐**格**的占领覆盖：-1=无覆盖，否则=色板索引。按「到进攻方中心的距离」由近到远推进。
        private static int[] captureOwner = Array.Empty<int>();
        private static readonly System.Collections.Generic.List<int> _capturedTiles = new System.Collections.Generic.List<int>(4096);""")

s = s.replace("            paintSource=new long[calc.zones.Count];paintOwner=new int[owner.Length];",
              "            paintSource=new long[calc.zones.Count];paintOwner=new int[owner.Length];captureOwner=new int[owner.Length];_capturedTiles.Clear();")

# 有效归属取值 helper + 覆盖计算
s = s.replace("        private static void Paint(TileZone zone)\n        {",
'''        /// <summary>绘制用归属：占领覆盖优先，其次 paintOwner（平滑结果的逐格归属）。</summary>
        private static int EffOwner(int t)
        {
            if (captureOwner.Length == owner.Length && captureOwner[t] >= 0) return captureOwner[t];
            if (paintOwner.Length == owner.Length) return paintOwner[t];
            return owner[t];
        }

        /// <summary>
        /// 【照 SB 的 ApplyLiveCaptures】逐格占领推进：以进攻方领土中心为原点，
        /// 按「到原点的距离」从近到远覆盖 progress 比例的地格 ⇒ 战线从进攻方那一侧整片往里推，
        /// 连续、不出现中间空洞；只写 captureOwner（绘制层），真实归属不动。
        /// </summary>
        private static void ApplyCaptureOverrides()
        {
            try
            {
                if (captureOwner.Length != owner.Length) return;
                for (int i = 0; i < _capturedTiles.Count; i++) captureOwner[_capturedTiles[i]] = -1;
                _capturedTiles.Clear();
                var cities = World.world != null && World.world.cities != null ? World.world.cities.list : null;
                if (cities == null) return;
                for (int i = 0; i < cities.Count; i++)
                {
                    var city = cities[i];
                    if (city == null || city.data == null || city.zones == null) continue;
                    var attacker = city.being_captured_by;
                    int ticks = city.last_visual_capture_ticks;
                    if (attacker == null || attacker.data == null || !attacker.isAlive() || ticks <= 0) continue;
                    float prog = Mathf.Clamp01(ticks / 100f);
                    if (prog <= 0f) continue;

                    // 进攻方领土中心
                    float cx = 0f, cy = 0f; int cn = 0;
                    if (attacker.cities != null)
                        for (int ci = 0; ci < attacker.cities.Count; ci++)
                        {
                            var ac = attacker.cities[ci];
                            var at = ac != null ? ac.getTile() : null;
                            if (at == null) continue;
                            cx += at.posV3.x; cy += at.posV3.y; cn++;
                        }
                    if (cn == 0) continue;
                    cx /= cn; cy /= cn;

                    int palIdx = IndexOf(attacker.id + CapturerOffset);
                    if (palIdx <= 0) continue;

                    // 收集本城地格与距离
                    var tiles = new System.Collections.Generic.List<WorldTile>(256);
                    var dists = new System.Collections.Generic.List<float>(256);
                    for (int z = 0; z < city.zones.Count; z++)
                    {
                        var zn = city.zones[z];
                        if (zn == null || zn.tiles == null) continue;
                        foreach (var tile in zn.tiles)
                        {
                            if (tile == null) continue;
                            int t = tile.data.tile_id;
                            if (t < 0 || t >= owner.Length) continue;
                            if (water[t]) continue;
                            float dx = tile.posV3.x - cx, dy = tile.posV3.y - cy;
                            tiles.Add(tile); dists.Add(dx * dx + dy * dy);
                        }
                    }
                    if (tiles.Count == 0) continue;
                    // 取最近的 prog 比例
                    var order = new System.Collections.Generic.List<int>(tiles.Count);
                    for (int k = 0; k < tiles.Count; k++) order.Add(k);
                    order.Sort((a, b) => dists[a].CompareTo(dists[b]));
                    int take = Mathf.Clamp(Mathf.RoundToInt(prog * tiles.Count), 0, tiles.Count);
                    for (int k = 0; k < take; k++)
                    {
                        int t = tiles[order[k]].data.tile_id;
                        captureOwner[t] = palIdx;
                        _capturedTiles.Add(t);
                    }
                }
            }
            catch (Exception) { }
        }

        private static void Paint(TileZone zone)
        {''')

# Paint/Edge/Outer 使用 EffOwner
s = s.replace("                int t=tile.data.tile_id,c=(paintOwner.Length==owner.Length?paintOwner[t]:owner[t]);",
              "                int t=tile.data.tile_id,c=EffOwner(t);")
s = s.replace("            int t=tile.data.tile_id;if(water[t])return;int other=(paintOwner.Length==owner.Length?paintOwner[t]:owner[t]);if(other==current)return;",
              "            int t=tile.data.tile_id;if(water[t])return;int other=EffOwner(t);if(other==current)return;")
s = s.replace("            if(tile==null)return false;int t=tile.data.tile_id;if((paintOwner.Length==owner.Length?paintOwner[t]:owner[t])!=current)return false;",
              "            if(tile==null)return false;int t=tile.data.tile_id;if(EffOwner(t)!=current)return false;")

# 每次绘制前刷一次覆盖
s = s.replace("                Palettes();", "                Palettes();\n                ApplyCaptureOverrides();")
io.open(p, "w", encoding="utf-8", newline="\n").write(s)
print("PATCHED")
