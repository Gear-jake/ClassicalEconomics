import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
s = io.open(p, encoding='utf-8').read()

# 1) 字号上限 = 自己的国土宽度（保证字在自己境内）
old = '''            float perChar = size / Mathf.Max(1f, len);
            float scBase = scaleMul >= 1f
                ? Mathf.Clamp(perChar * 0.9f, 0.35f, 6f) * scaleMul * ScaleOf()
                : 1.8f * scaleMul * ScaleOf();'''
new = '''            float perChar = size / Mathf.Max(1f, len);
            float scBase = scaleMul >= 1f
                ? Mathf.Clamp(perChar * 0.9f, 0.35f, 6f) * scaleMul * ScaleOf()
                : 1.8f * scaleMul * ScaleOf();
            // 【用户口径】字必须落在自己国土内：可用宽度 = 领地在该方向的实际跨度（取 92%），
            // 字号被这个宽度反推上限 —— 地小字就小，但绝不会压到邻居的境内去。
            float availW = Mathf.Max(0.9f, size * 0.92f);
            float fitCap = availW / Mathf.Max(1f, len * _advance);
            scBase = Mathf.Min(scBase, fitCap);
            scBase = Mathf.Max(scBase, 0.22f);'''
if old in s: s = s.replace(old, new)
else: print('SCBASE NOT FOUND')

# 2) 城市点集：用城自己的 zone 铺开，得到真实跨度（否则 size=2，字被压没）
old2 = '''                var item = new Item { Key = "C" + c.data.id, Text = name, Color = SafeColor(c) };
                item.Points.Add(new Vector2(t.posV3.x, t.posV3.y + 1.1f));
                items.Add(item);'''
new2 = '''                var item = new Item { Key = "C" + c.data.id, Text = name, Color = SafeColor(c) };
                item.Points.Add(new Vector2(t.posV3.x, t.posV3.y + 1.1f));
                try
                {
                    if (c.zones != null)
                        for (int z = 0; z < c.zones.Count && item.Points.Count < 40; z++)
                        {
                            var zn = c.zones[z];
                            if (zn == null || zn.tiles == null) continue;
                            foreach (var t2 in zn.tiles) { if (t2 == null) continue; item.Points.Add(new Vector2(t2.posV3.x, t2.posV3.y)); if (item.Points.Count >= 40) break; }
                        }
                }
                catch (Exception) { }
                items.Add(item);'''
if old2 in s: s = s.replace(old2, new2)
else: print('CITY PTS NOT FOUND')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('PATCHED')