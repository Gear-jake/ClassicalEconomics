import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
s = io.open(p, encoding='utf-8').read()

# 1) 全名/城市名 跟随原版「地图铭牌」开关（PlayerConfig map_names）
old1 = 'if (mode == "kingdom") { SyncKingdoms(); HidePrefix("C"); HidePrefix("A"); }'
new1 = '''// 【2026-11-20 用户要求】铭牌显示跟随原版「地图铭牌(map_names)」开关
                bool vanillaNames = true;
                try { vanillaNames = PlayerConfig.optionBoolEnabled("map_names"); } catch (Exception) { }
                if (!vanillaNames) { HidePrefix("K"); HidePrefix("C"); HidePrefix("A"); return; }
                if (mode == "kingdom") { SyncKingdoms(); HidePrefix("C"); HidePrefix("A"); }'''
if old1 in s:
    s = s.replace(old1, new1, 1)
    print('TOGGLE OK')
else: print('TOGGLE MISS')

# 2) 城市层也保留国名（拉近不再只剩城名）
old2 = '                    SyncCities();'
new2 = '                    SyncCities();\n                    SyncKingdoms();   // 【2026-11-20】拉近后国名也要保留，否则看起来「国家铭牌消失」'
if old2 in s:
    s = s.replace(old2, new2, 1)
    print('CITY+K OK')
else: print('CITY MISS')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)