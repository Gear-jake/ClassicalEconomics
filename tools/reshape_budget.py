import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
old = 'if (_needReshapeAll) { _needReshapeAll = false; try { foreach (var zz in calculator.zones) reshape.Add(zz.id); } catch (Exception) { } }'
new = 'if (_needReshapeAll) { try { int _budget = 64; int _n = calculator.zones.Count; if (_reshapeCursor >= _n) { _needReshapeAll = false; _reshapeCursor = 0; } else { for (int _i = _reshapeCursor; _i < _n && _budget > 0; _i++, _budget--) { reshape.Add(calculator.zones[_i].id); } _reshapeCursor += 64; if (_reshapeCursor >= _n) { _needReshapeAll = false; _reshapeCursor = 0; } } } catch (Exception) { } }'
if old in s:
    s = s.replace(old, new, 1)
    if '_reshapeCursor' not in s.split('if (_needReshapeAll)')[0]:
        s = s.replace('        private static bool _needReshapeAll;', '        private static bool _needReshapeAll;\n        private static int _reshapeCursor;')
    print('BUDGET OK')
else:
    print('MISS')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)