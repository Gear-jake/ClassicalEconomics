import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
s = s.replace(' + (_mode_assetNow));', ');')
s = s.replace(' + \" 图层=\" + (_mode_assetNow)', '')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('PATCHED')