import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
if 'CAP_REPAINT_ONLY' not in s:
    anchor = '                    int palIdx = IndexOf(attacker.id + CapturerOffset);'
    add = ('                    // CAP_REPAINT_ONLY 【2026-11-21】占领推进只重绘、不重采样：\n'
           + '                    // 重采样每帧跑几十块会卡；占领只需换颜色，几何沿用已有平滑轮廓。\n'
           + '                    if (city.zones != null) for (int _zz = 0; _zz < city.zones.Count; _zz++) { var _zn = city.zones[_zz]; if (_zn != null) repaint.Add(_zn.id); }\n'
           + anchor)
    if anchor in s:
        s = s.replace(anchor, add, 1)
        print('CAP OK')
    else:
        print('MISS')
else:
    print('ALREADY')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)