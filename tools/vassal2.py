import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
s = io.open(p, encoding='utf-8').read()
old = '                if (k == null || k.data == null || k.isRekt()) continue;'
new = '''                if (k == null || k.data == null || k.isRekt()) continue;
                // 【2026-11-20 外交大修兼容】附庸国不显示名字，避免压住宗主国
                try { if (Compat.VassalProbe.IsVassal(k)) continue; } catch (Exception) { }'''
if old in s and 'VassalProbe' not in s:
    s = s.replace(old, new, 1)
    print('VASSAL OK')
else: print('SKIP')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)