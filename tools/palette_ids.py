import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()

# 1) Palette 增加数字 id（避免对已销毁 NanoObject 取 .id 触发 NRE）
if 'internal long KingdomId' not in s:
    s = s.replace('            internal Color Highlight;internal float HighlightAt=-10;',
                  '            internal Color Highlight;internal float HighlightAt=-10;\n            // 【2026-11-19】缓存数字 id：实体销毁后再取 .id 会 NRE（实机栈 Edge:708）\n            internal long KingdomId; internal long CityId;')

# 2) IndexOf / IndexOfCity 创建色板时填 id
s = s.replace('colors.Add(new Palette { City = city, Kingdo', 'colors.Add(new Palette { CityId = city != null ? city.id : 0L, KingdomId = (city != null && city.kingdom != null) ? city.kingdom.id : 0L, City = city, Kingdo')
s = s.replace('colors.Add(new Palette { Kingdom = ck });', 'colors.Add(new Palette { Kingdom = ck, KingdomId = ck != null ? ck.id : 0L });')

# 3) Edge 里的 .id 改成缓存字段
s = s.replace('if (a.Kingdom != null && b.Kingdom != null && a.Kingdom.id < b.Kingdom.id) inner = true;',
              'if (a.KingdomId != 0 && b.KingdomId != 0 && a.KingdomId < b.KingdomId) inner = true;')
s = s.replace('{if(a.City!=null&&b.City!=null&&a.City.id<b.City.id)inner=true;return;}',
              '{if(a.CityId!=0&&b.CityId!=0&&a.CityId<b.CityId)inner=true;return;}')

# 4) 图层切换立即重画（消除「切层要等一下」）
s = s.replace('layer=__instance._mode_asset;whole=true;paintAt=0;',
              'layer=__instance._mode_asset;whole=true;paintAt=0;_nextWholeAt=0f;   // 切层立刻重画，不等节流')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('PATCHED')