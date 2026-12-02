import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
s = io.open(p, encoding='utf-8').read()
old = '            bool isCity = false;'
new = '            // 【2026-11-20 修「城市名全反了」】城市名一律水平直排（不跟曲线、不旋转），\n            // 曲线旋转在局部切线朝左时会读成反的；国名继续用弧线。\n            bool isCity = scaleMul < 1f;'
if old in s:
    s = s.replace(old, new, 1)
    print('CITY STRAIGHT OK')
else: print('MISS')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)