import io, re
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
orig = s
# 1) 删 DIRECT_OVERLAY 覆盖块
s = re.sub(r'// DIRECT_OVERLAY.*?catch \(Exception\) \{ \}\n\s*', '', s, flags=re.S)
# 2) 删 FRESH_CAPTURE 块
s = re.sub(r'// FRESH_CAPTURE.*?catch \(Exception\) \{ \}\n\s*', '', s, flags=re.S)
# 3) 删占领→reshape/repaint 钩子
s = re.sub(r'\s*float prevProg;.*?\n\s*\}\n(?=\s*// 收集本城地格)', '\n', s, flags=re.S)
# 4) 单条诊断：每 3 秒报脏集合规模
if 'SCAN_DIAG' not in s:
    anchor = '            Ensure(__instance);'
    add = anchor + '\n            if (Time.unscaledTime >= _diagAt) { _diagAt = Time.unscaledTime + 3f; Core.RuntimeLog.Log("SCAN_DIAG 脏块=" + repaint.Count + " 待重建=" + reshape.Count + " whole=" + whole); }'
    if anchor in s:
        s = s.replace(anchor, add, 1)
        print('DIAG OK')
    else:
        print('ANCHOR MISS')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('LEN', len(orig), '->', len(s))