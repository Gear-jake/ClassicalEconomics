import io
root = r'E:/code/new/工程/wb/ClassicalEconomics/'

# A7：税率乘科技效率
p = root + 'Core/Patches/PatchTaxFlow.cs'
s = io.open(p, encoding='utf-8').read()
old = '                    float rate = ResolveCitizenTaxRate(city, kingdom, pActor);'
new = '''                    float rate = ResolveCitizenTaxRate(city, kingdom, pActor);
                    // 【A7 2026-11-19】科技效率接入税收：EfficiencyOf = 1 + 档位×TechEfficiencyPerStage。
                    // 只放大**税率**，keep = loot - tax 的补数形式不变 ⇒ 守恒关系不破。
                    try { rate = Mathf.Clamp(rate * Core.Tech.TechLine.EfficiencyOf(kingdom), 0f, 0.9f); } catch (Exception) { }'''
if old in s: s = s.replace(old, new)
else: print('RATE ANCHOR NOT FOUND')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)

# A5：删 CreateLegacy（无人调用）
p2 = root + 'UI/KingdomSidePanel.cs'
t = io.open(p2, encoding='utf-8').read()
old2 = '''        private static void CreateLegacy()
        {
            if (_instance != null) return;
            _instance = CreateWindow<KingdomSidePanel>("EconomyKingdomSidePanel");
        }

'''
if old2 in t:
    t = t.replace(old2, '')
    io.open(p2, 'w', encoding='utf-8', newline='\n').write(t)
    print('LEGACY REMOVED')
else: print('LEGACY NOT FOUND')