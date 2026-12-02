import io, re
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
s = io.open(p, encoding='utf-8').read()
if 'VassalProbe' not in s:
    m = re.search(r'private static void SyncKingdoms\(\)\s*\n\s*\{\s*\n', s)
    if m:
        ins = '            // 【2026-11-20 外交大修兼容】附庸国不显示名字（避免盖住宗主）\n            try { if (Compat.VassalProbe.IsVassal(k)) continue; } catch (Exception) { }\n'
        # 找到该方法内的 foreach 行，紧跟其后插入
        seg = s[m.end():m.end()+1200]
        fm = re.search(r'foreach\s*\([^)]*\)\s*\n?\s*\{\s*\n', seg)
        if fm:
            pos = m.end() + fm.end()
            s = s[:pos] + ins + s[pos:]
            print('VASSAL SKIP OK')
        else: print('NO FOREACH')
    else: print('NO METHOD')
else: print('ALREADY')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)