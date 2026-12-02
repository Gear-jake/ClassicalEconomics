import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
old = 'else calculator._current_drawn_zones.Remove(zone);'
new = ('else { calculator._current_drawn_zones.Remove(zone); '
+ '// CLEAR_NONE 【2026-11-21】无主块必须刷成 clear 色：否则保留上一次的旧像素，表现为灰黑色块（看起来像图层没加载）'
+ 'try { if (zone.tiles != null && calculator.pixels != null) { var _px = calculator.pixels; var _cl = calculator._color_clear; for (int _ti = 0; _ti < zone.tiles.Length; _ti++) { var _t = zone.tiles[_ti]; if (_t == null) continue; int _id = _t.data.tile_id; if (_id >= 0 && _id < _px.Length) _px[_id] = _cl; } } } catch (Exception) { } }'
if old in s and 'CLEAR_NONE' not in s:
    s = s.replace(old, new, 1)
    print('CLEAR OK')
else:
    print('MISS' if old in s else 'ANCHOR MISS')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)