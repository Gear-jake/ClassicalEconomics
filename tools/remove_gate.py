import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
old = 'if(Time.unscaledTime<paintAt&&!whole)return false;'
new = '_ = paintAt;   // 2026-11-21 修整层冻结：不再早退，总是走到绘制阶段'
if old in s:
    s = s.replace(old, new, 1)
    print('GATE REMOVED')
else:
    print('MISS')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)