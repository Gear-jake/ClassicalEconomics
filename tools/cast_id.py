import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
s = s.replace('_capProg.TryGetValue(city.id, out prevProg)', '_capProg.TryGetValue((int)city.id, out prevProg)')
s = s.replace('_capProg[city.id] = prog;', '_capProg[(int)city.id] = prog;')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('CAST OK')