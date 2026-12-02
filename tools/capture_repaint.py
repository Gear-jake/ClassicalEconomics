import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
old = 'ApplyCaptureOverrides(); }'
new = 'ApplyCaptureOverrides(); whole = true; }   // 【2026-11-20】占领覆盖变了必须重画，否则要切图层才看得见'
if old in s:
    s = s.replace(old, new, 1)
    print('CAPTURE REPAINT OK')
else: print('MISS')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)