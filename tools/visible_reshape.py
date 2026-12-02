import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
old = '            foreach(var zone in calc.zones){source[zone.id]=Source(zone);paintSource[zone.id]=source[zone.id];citySource[zone.id]=zone.city!=null?zone.city.id:0L;reshape.Add(zone.id);}'
new = '''            // 【2026-11-19 性能】切图层重建时只把**可见** zone 加入 reshape：
            // 全量 1024 块一次采样的代价约 60 万次采样，会卡住一帧（表现为「切层后先看到原版，过一会才正常」）。
            // 不可见的块等它们变可见时由 Scan/Regions 自然补进来。
            int initialShape = 0;
            foreach(var zone in calc.zones)
            {
                source[zone.id]=Source(zone);
                paintSource[zone.id]=source[zone.id];
                citySource[zone.id]=zone.city!=null?zone.city.id:0L;
                if(zone.visible){ reshape.Add(zone.id); initialShape++; }
            }'''
if old in s: s = s.replace(old, new)
else: print('ENSURE LOOP NOT FOUND')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('PATCHED')