import io
root = r'E:/code/new/工程/wb/ClassicalEconomics/'

# 1) Palette 增加逐 zone 高亮集合与颜色
p = root + 'Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
if 'HighlightZones' not in s:
    s = s.replace('            internal Color Highlight;internal float HighlightAt=-10;',
                  '            internal Color Highlight;internal float HighlightAt=-10;\n            // 【B3 2026-11-19】逐 zone 高亮：只亮鼠标指到的那几块，不再整色板染色\n            internal readonly HashSet<int> HighlightZones=new HashSet<int>();')

# 2) Palettes 里去掉「整色板混高亮」，改由 Paint 按 zone 处理
s = s.replace('            if(Time.unscaledTime<entry.HighlightAt)', '            if(false)   // 整色板高亮已废弃，见 Paint 的逐 zone 处理')

# 3) Paint：命中本 palette 的「被悬停 zone」才提亮
s = s.replace('                calculator.pixels[t]=result;',
              '''                try
                {
                    if (entry.HighlightZones.Count > 0 && Time.unscaledTime < entry.HighlightAt && tile.zone != null && entry.HighlightZones.Contains(tile.zone.id))
                        result = Color32.Lerp(result, entry.Highlight, 0.22f);
                }
                catch (Exception) { }
                calculator.pixels[t]=result;''')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)

# 4) Overlay 的 Highlight：记录 zone 集合而非仅记颜色
p2 = root + 'Core/Map/CityBorderMap.Overlay.cs'
t = io.open(p2, encoding='utf-8').read()
old = '''            colors[c].Highlight = pColor;
            colors[c].HighlightAt = Time.unscaledTime + 0.4f;
            repaint.Add(zone.id);'''
new = '''            colors[c].Highlight = pColor;
            colors[c].HighlightAt = Time.unscaledTime + 0.4f;
            colors[c].HighlightZones.Clear();          // B3：本帧只高亮被指到的 zone
            colors[c].HighlightZones.Add(zone.id);
            repaint.Add(zone.id);'''
if old in t: t = t.replace(old, new)
else: print('HIGHLIGHT ANCHOR NOT FOUND')
io.open(p2, 'w', encoding='utf-8', newline='\n').write(t)
print('PATCHED')