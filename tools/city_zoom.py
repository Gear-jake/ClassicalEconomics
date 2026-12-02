import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
s = io.open(p, encoding='utf-8').read()
old = 'if (zm <= 26f) SyncCities(); else HidePrefix("C");'
new = '// 【2026-11-20 修】村镇图层就是要看城名：只在极端拉远（>60）才隐藏，正常缩放一律显示\n                    if (zm <= 60f) SyncCities(); else HidePrefix("C");'
if old in s:
    s = s.replace(old, new)
    print('OK')
else: print('MISS')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)