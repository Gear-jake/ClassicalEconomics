import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
s = io.open(p, encoding='utf-8').read()
old = '                else if (mode == "alliance") { SyncAlliances(); HidePrefix("C"); HidePrefix("K"); }'
new = '''                else if (mode == "alliance") { SyncAlliances(); HidePrefix("C"); HidePrefix("K"); }
                // 【2026-11-20 修「同盟名字没了」】图层判定可能漏判（原版 showAllianceZones/zone_calculator 两种状态源），
                // 所以只要当前不明显是城市层/国家层，就补一次同盟标签，避免整层名字消失。
                else if (mode != "city" && mode != "kingdom") { SyncAlliances(); }'''
if old in s:
    s = s.replace(old, new, 1)
    print('ALLIANCE FALLBACK OK')
else: print('MISS')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)