import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
s = s.replace('if (city.zones != null) for (int _zz = 0; _zz < city.zones.Count; _zz++) { var _zn = city.zones[_zz]; if (_zn != null) repaint.Add(_zn.id); }',
  'if (city.zones != null && Time.unscaledTime - _capReshapeAt > 0.12f) { _capReshapeAt = Time.unscaledTime; for (int _zz = 0; _zz < city.zones.Count; _zz++) { var _zn = city.zones[_zz]; if (_zn != null) { reshape.Add(_zn.id); repaint.Add(_zn.id); } } }')
if '_capReshapeAt' not in s.split('if (city.zones != null')[0]:
    s = s.replace('        private static int _reshapeCursor;', '        private static int _reshapeCursor;\n        private static float _capReshapeAt;')
print('OK' if '_capReshapeAt' in s else 'FIELD MISS')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)