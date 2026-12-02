import io, re
targets = [
  (r'E:/code/new/工程/wb/ClassicalEconomics/UI/KingdomPanelWindow.cs', r'public\s+(static\s+)?void\s+Show\s*\('),
  (r'E:/code/new/工程/wb/ClassicalEconomics/UI/CityPanelWindow.cs', r'public\s+(static\s+)?void\s+Show\s*\(')
]
for p, pat in targets:
    s = io.open(p, encoding='utf-8').read()
    if 'PANEL_DISABLED' in s:
        print('SKIP', p.split('/')[-1]); continue
    m = re.search(pat, s)
    if not m:
        print('NO SHOW', p.split('/')[-1]); continue
    i = s.index('{', m.end()) 
    guard = '\n            // PANEL_DISABLED 2026-11-20 用户要求：暂时停用自定义面板（改用替换原版面板的方案）\n            if (true) return;\n'
    s = s[:i+1] + guard + s[i+1:]
    io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
    print('GUARDED', p.split('/')[-1])