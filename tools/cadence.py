import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
s = s.replace('Time.unscaledTime - _capReshapeAt > 0.12f', 'Time.unscaledTime - _capReshapeAt > 0.07f')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('CADENCE 0.07 OK')