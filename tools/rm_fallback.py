import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
s = io.open(p, encoding='utf-8').read()
s = s.replace('                else if (mode != "city" && mode != "kingdom") { SyncAlliances(); }\n', '')
s = s.replace('                // 【2026-11-20 修「同盟名字没了」】图层判定可能漏判（原版 showAllianceZones/zone_calculator 两种状态源），\n                // 所以只要当前不明显是城市层/国家层，就补一次同盟标签，避免整层名字消失。\n', '')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('FALLBACK REMOVED')