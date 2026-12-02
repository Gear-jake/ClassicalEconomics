import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
s = io.open(p, encoding='utf-8').read()

# 1) 整段替换 SyncCities：改成走弧形管线（scaleMul 0.42），颜色=所属王国色
start = s.find('        private static void SyncCities()')
if start > 0:
    i = s.index('{', start); depth = 0
    while i < len(s):
        if s[i] == '{': depth += 1
        elif s[i] == '}':
            depth -= 1
            if depth == 0: break
        i += 1
    new_body = '''        private static void SyncCities()
        {
            // 【A3/Q5】城市名也走同一套弧形管线（与国名同规则），但整体缩放压到 0.42，
            // 否则两三个字的城名会显得比国名还大。
            var list = World.world != null && World.world.cities != null ? World.world.cities.list : null;
            if (list == null) return;
            _cityBuf.Clear(); _cityRects.Clear();
            for (int i = 0; i < list.Count; i++)
            {
                var cc = list[i];
                if (cc == null || cc.data == null) continue;
                int pop = 0;
                try { pop = cc.getPopulationPeople(); } catch (Exception) { }
                _cityBuf.Add(new KeyValuePair<int, City>(pop, cc));
            }
            _cityBuf.Sort((a, b) => b.Key.CompareTo(a.Key));
            int limit = Math.Min(24, _cityBuf.Count);
            var items = new List<Item>(limit);
            for (int idx = 0; idx < limit; idx++)
            {
                var c = _cityBuf[idx].Value;
                var tile = c.getTile();
                if (tile == null) continue;
                string name = null;
                try { name = c.name; } catch (Exception) { }
                if (string.IsNullOrEmpty(name)) continue;
                Color col = new Color(0.93f, 0.92f, 0.86f, 1f);
                try { var ck = c.kingdom; if (ck != null && ck.getColor() != null) col = ck.getColor().getColorText(); } catch (Exception) { }
                var it = new Item { Key = 'C' + c.data.id, Text = name, Color = col };
                it.Points.Add(new Vector2(tile.posV3.x, tile.posV3.y + 1.0f));
                if (c.zones != null)
                    for (int z = 0; z < c.zones.Count && it.Points.Count < 24; z++)
                    {
                        var zn = c.zones[z];
                        if (zn == null || zn.tiles == null) continue;
                        foreach (var t2 in zn.tiles) { if (t2 == null) continue; it.Points.Add(new Vector2(t2.posV3.x, t2.posV3.y)); if (it.Points.Count >= 24) break; }
                    }
                items.Add(it);
            }
            SyncCurved(items, 0.42f);
        }'''
    s = s[:start] + new_body + s[i+1:]

# 2) SyncCurved 增加 scaleMul 透传
s = s.replace('        private static void SyncCurved(List<Item> items)', '        private static void SyncCurved(List<Item> items, float scaleMul = 1f)')
s = s.replace('if (!ApplyCurve(label, it.Text, it.Color, it.Points))', 'if (!ApplyCurve(label, it.Text, it.Color, it.Points, scaleMul))')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('PATCHED')