import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
s = s.replace('            if (Time.unscaledTime - _lastForceAt >= 0.3f) { _lastForceAt = Time.unscaledTime; whole = true; }\n', '')
s = s.replace('if (Time.unscaledTime - _lastForceAt >= 0.3f) { _lastForceAt = Time.unscaledTime; whole = true; }', '')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('FORCE REMOVED' if 'whole = true; }' not in s else 'CHECK')