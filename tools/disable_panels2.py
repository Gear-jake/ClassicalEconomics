import io
for p in [r'E:/code/new/工程/wb/ClassicalEconomics/UI/KingdomPanelWindow.cs', r'E:/code/new/工程/wb/ClassicalEconomics/UI/CityPanelWindow.cs']:
    s = io.open(p, encoding='utf-8').read()
    key = 'public static void Create()'
    if 'PANEL_DISABLED' in s:
        print('SKIP')
        continue
    i = s.find(key)
    if i < 0:
        print('NO CREATE', p.split('/')[-1])
        continue
    j = s.index('{', i)
    guard = '\n            // PANEL_DISABLED 2026-11-20 用户要求：暂时停用自定义面板，改走「替换原版面板」方案\n            return;\n'
    s = s[:j+1] + guard + s[j+1:]
    io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
    print('GUARDED', p.split('/')[-1])