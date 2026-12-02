import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
if '_capProg' not in s:
    s = s.replace('        private static float _diagAt;', '        private static float _diagAt;\n        private static readonly System.Collections.Generic.Dictionary<int, float> _capProg = new System.Collections.Generic.Dictionary<int, float>();')
    anchor = '                    int palIdx = IndexOf(attacker.id + CapturerOffset);\n                    if (palIdx <= 0) continue;'
    add = anchor + '''
                    // 【2026-11-20 修「战线不刷新」·正解】占领进度一变，就把本城所有块加入 reshape：
                    // 走 Shape() 重新做 3×3 采样 ⇒ 仍然平滑；只处理打仗的几座城 ⇒ 不卡；
                    // 而且是「数据驱动」的，不依赖 Scan 检测真实归属（占领本就不改归属）。
                    float prevProg;
                    bool progChanged = !_capProg.TryGetValue(city.id, out prevProg) || Mathf.Abs(prevProg - prog) > 0.01f;
                    if (progChanged)
                    {
                        _capProg[city.id] = prog;
                        if (city.zones != null)
                            for (int zz = 0; zz < city.zones.Count; zz++)
                            {
                                var zn0 = city.zones[zz];
                                if (zn0 != null) reshape.Add(zn0.id);
                            }
                    }'''
    if anchor in s:
        s = s.replace(anchor, add, 1)
        print('RESHAPE HOOK OK')
    else: print('ANCHOR MISS')
else: print('ALREADY')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)