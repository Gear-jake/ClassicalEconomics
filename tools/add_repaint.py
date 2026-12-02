import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
old = 'if (zn0 != null) reshape.Add(zn0.id);'
new = 'if (zn0 != null) { reshape.Add(zn0.id); repaint.Add(zn0.id); }   // reshape 只重采样，必须同时进 repaint 才会真正上色'
if old in s and 'reshape 只重采样' not in s:
    s = s.replace(old, new, 1)
    print('REPAINT ADD OK')
else: print('SKIP', old in s)
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)