import io
root = r'E:/code/new/工程/wb/ClassicalEconomics/'

# 1) CityBorderMap 增加 Tick()
p = root + 'Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
if 'internal static void Tick()' not in s:
    s = s.replace('        [HarmonyPrefix,HarmonyPatch(typeof(ZoneCalculator),nameof(ZoneCalculator.redrawZones))]',
'''        /// <summary>
        /// 【2026-11-19】独立每帧入口：某些环境下原版 `redrawZones` 不再被调用（实测日志里完全没有我们的断言行），
        /// 由 EconomyModMain.UpdateCore 直接驱动一次；内部有 scanAt/whole/repaint 节流，重复调用不会重复画。
        /// </summary>
        internal static void Tick()
        {
            try
            {
                var calc = World.world != null ? World.world.zone_calculator : null;
                if (calc == null) return;
                Draw(calc);
            }
            catch (Exception) { }
        }

        [HarmonyPrefix,HarmonyPatch(typeof(ZoneCalculator),nameof(ZoneCalculator.redrawZones))]''')
    io.open(p, 'w', encoding='utf-8', newline='\n').write(s)

# 2) EconomyModMain.UpdateCore 调 Tick
p2 = root + 'EconomyModMain.cs'
t = io.open(p2, encoding='utf-8').read()
if 'CityBorderMap.Tick()' not in t:
    anchor = '            try { if (Models.UnrestConfig.Instance != null && Models.UnrestConfig.Instance.TechArmoryEnabled) Core.Tech.TechArmory.Poll(); } catch (System.Exception) { }'
    new = anchor + '\n            // 【2026-11-19】平滑边境独立驱动：不依赖原版 redrawZones 是否被调用\n            try { if (Models.UnrestConfig.Instance == null || Models.UnrestConfig.Instance.SmoothBorderEnabled) Core.Map.CityBorderMap.Tick(); } catch (System.Exception) { }'
    if anchor in t:
        t = t.replace(anchor, new)
    else:
        print('ANCHOR NOT FOUND in EconomyModMain')
    io.open(p2, 'w', encoding='utf-8', newline='\n').write(t)
print('PATCHED')