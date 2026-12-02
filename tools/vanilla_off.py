import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
s = io.open(p, encoding='utf-8').read()
old = '''                // 【2026-11-20 用户要求】铭牌显示跟随原版「地图铭牌(map_names)」开关
                bool vanillaNames = true;
                try { vanillaNames = PlayerConfig.optionBoolEnabled("map_names"); } catch (Exception) { }
                if (!vanillaNames) { HidePrefix("K"); HidePrefix("C"); HidePrefix("A"); return; }'''
new = '''                // 【2026-11-20 用户要求】我们显示铭牌时**关闭原版铭牌**，避免两套名字互相叠压。
                // 做法照 HOI4 Country Names：直接把玩家配置里的 map_names 置 false 并保存一次。
                try
                {
                    if (PlayerConfig.optionBoolEnabled("map_names"))
                    {
                        PlayerConfig.setOptionBool("map_names", false);
                        PlayerConfig.saveData();
                    }
                }
                catch (Exception) { }'''
if old in s:
    s = s.replace(old, new, 1)
    print('VANILLA OFF OK')
else: print('MISS')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)