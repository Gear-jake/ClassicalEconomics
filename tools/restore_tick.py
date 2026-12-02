import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/EconomyModMain.cs'
s = io.open(p, encoding='utf-8').read()
old = '            // （A/B 驱动已移到 UpdateCore 包装层）'
new = '            try { Core.Map.CityBorderMap.Tick(); } catch (System.Exception) { }   // 2026-11-21 恢复每帧驱动：原版 redrawZones 不再每帧调用，没有驱动整层就不刷新'
if old in s and 'CityBorderMap.Tick()' not in s:
    s = s.replace(old, new, 1)
    print('TICK RESTORED')
elif 'CityBorderMap.Tick()' in s:
    print('ALREADY')
else:
    print('ANCHOR MISS')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)