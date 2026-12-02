import io, re
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()

# 1) captureOwner 必须初始化为 -1（原 0 会被 EffOwner 当成有效色板 0 = clear ⇒ 整图空白）
s = s.replace('captureOwner=new int[owner.Length];_capturedTiles.Clear();',
              'captureOwner=new int[owner.Length];for(int ci=0;ci<captureOwner.Length;ci++)captureOwner[ci]=-1;_capturedTiles.Clear();')

# 2) 只有 Kingdom 的色板（占领/未结盟）也要有颜色：在 Palettes 顶部拦截
old = '                Palette entry=colors[i];\n                if (layer != null && layer.map_mode == MetaType.Alliance) { PaletteAlliance(entry, i); continue; }'
new = '''                Palette entry=colors[i];\n                if (layer != null && layer.map_mode == MetaType.Alliance) { PaletteAlliance(entry, i); continue; }\n                // 【2026-11-18】只有王国色的色板（占领覆盖色键）单独上色，否则占领区是空白\n                if (entry.City == null && entry.Kingdom != null)\n                {\n                    PaletteKingdomOnly(entry);\n                    continue;\n                }'''
s = s.replace(old, new)

# 3) 新增 PaletteKingdomOnly（放在 PaletteAlliance 后面）
anchor = '        private static void PaletteAlliance('
i = s.find(anchor)
if i > 0:
    j = s.find('\n        }', i) + len('\n        }')
    add = '''\n\n        /// <summary>只有王国、没有城市归属的色板（例如占领推进用的色键）。</summary>\n        private static void PaletteKingdomOnly(Palette entry)\n        {\n            try\n            {\n                var k = entry.Kingdom;\n                if (k == null || k.data == null) return;\n                var color = k.getColor();\n                if (color == null) return;\n                Color32 fill = calculator._cached_should_be_clear_color ? calculator._color_clear : color.getColorBorderInsideAlpha32();\n                Color32 edge = color.getColorMainSecond32();\n                entry.Inside = fill;\n                entry.Edge = Color32.Lerp(new Color32(16, 23, 29, 255), edge, .08f);\n                entry.Internal = Color32.Lerp(fill, edge, .12f);\n                entry.Rim = Color32.Lerp(fill, edge, .22f);\n                entry.KingdomLine = Color32.Lerp(fill, edge, .28f);\n                entry.KingdomLine.a = 130;\n            }\n            catch (Exception) { }\n        }'''
    s = s[:j] + add + s[j:]

# 4) 删除死方法 UpdateFrontier（无调用方）
start = s.find('        private static void UpdateFrontier()')
if start > 0:
    doc = s.rfind('        /// <summary>', 0, start)
    if doc > 0 and start - doc < 400: start = doc
    i = s.index('{', start); depth = 0
    while i < len(s):
        if s[i] == '{': depth += 1
        elif s[i] == '}':
            depth -= 1
            if depth == 0: break
        i += 1
    s = s[:start] + s[i+1:].lstrip('\n')

io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('PATCHED')