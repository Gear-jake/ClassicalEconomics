import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Compat/VassalProbe.cs'
s = io.open(p, encoding='utf-8').read()
old = '''                        var n = t.FullName ?? "";
                        if (n.IndexOf("Diplomacy", StringComparison.OrdinalIgnoreCase) < 0 &&
                            n.IndexOf("Duj", StringComparison.OrdinalIgnoreCase) < 0) continue;'''
new = '''                        var n = t.FullName ?? "";
                        // 【2026-11-20 读外交大修源码后确定】真正的入口是静态类 `Vassals`：
                        //   Vassals.GetOverlord / IsVassal / GetVassals / HasVassals / Root
                        bool isVassalsType = t.Name == "Vassals" || n.EndsWith(".Vassals");
                        if (!isVassalsType &&
                            n.IndexOf("Diplomacy", StringComparison.OrdinalIgnoreCase) < 0 &&
                            n.IndexOf("Duj", StringComparison.OrdinalIgnoreCase) < 0) continue;'''
if old in s:
    s = s.replace(old, new, 1)
    print('API TARGET OK')
else: print('MISS')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)