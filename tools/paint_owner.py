import io, re, os
p = r"E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs"
s = io.open(p, encoding="utf-8").read()

# 1) Paint / Edge / Outer 改用 paintOwner
s = s.replace("                int t=tile.data.tile_id,c=owner[t];", "                int t=tile.data.tile_id,c=(paintOwner.Length==owner.Length?paintOwner[t]:owner[t]);")
s = s.replace("            int t=tile.data.tile_id;if(water[t])return;int other=owner[t];if(other==current)return;",
              "            int t=tile.data.tile_id;if(water[t])return;int other=(paintOwner.Length==owner.Length?paintOwner[t]:owner[t]);if(other==current)return;")
s = s.replace("            if(tile==null)return false;int t=tile.data.tile_id;if(owner[t]!=current)return false;",
              "            if(tile==null)return false;int t=tile.data.tile_id;if((paintOwner.Length==owner.Length?paintOwner[t]:owner[t])!=current)return false;")

# 2) 删掉旧的「战线描线」块（现在边界会自己动）
old_block = s.find("                // 【2026-11-18】战线推进：只画")
if old_block >= 0:
    end = s.find("                calculator.pixels[t]=result;", old_block)
    s = s[:old_block] + s[end:]

# 3) UpdateFrontier：变化时标记 reshape（让几何层重新采样 paintSource）
s = s.replace("""        private static void UpdateFrontier()
        {
            frontierZones.Clear();""",
"""        private static int _frontierSig;
        private static void UpdateFrontier()
        {
            frontierZones.Clear();""")
s = s.replace("""            catch (Exception) { }
        }

        private static void Scan()""",
"""            catch (Exception) { }
            try
            {
                if (calculator != null && frontierZones.Count != _frontierSig)
                {
                    _frontierSig = frontierZones.Count;
                    foreach (int zid in frontierZones) reshape.Add(zid);
                }
            }
            catch (Exception) { }
        }

        private static void Scan()""")
io.open(p, "w", encoding="utf-8", newline="\n").write(s)
print("PATCHED")
