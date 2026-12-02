import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
old = '            if(hasOwners)calculator.drawEnd(zone);'
new = '            if(!hasOwners) { try { if (zone.tiles != null && calculator.pixels != null) { var _cl = calculator._color_clear; for (int _i = 0; _i < zone.tiles.Length; _i++) { var _t = zone.tiles[_i]; if (_t == null) continue; int _id = _t.data.tile_id; if (_id >= 0 && _id < calculator.pixels.Length) calculator.pixels[_id] = _cl; } } } catch (Exception) { } }\n            if(hasOwners)calculator.drawEnd(zone);'
if old in s and 'CLEAR_NONE' not in s:
    s = s.replace(old, new, 1)
    s = s.replace('if(!hasOwners) { try', 'if(!hasOwners) { /* CLEAR_NONE */ try', 1)
    print('CLEAR OK')
else:
    print('MISS')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)