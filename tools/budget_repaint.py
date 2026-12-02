import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
old = 'reshape.Add(calculator.zones[_i].id);'
new = 'reshape.Add(calculator.zones[_i].id); repaint.Add(calculator.zones[_i].id);   // 分帧重采样时也要重绘，否则该块永远不更新（表现为只渲染一半）'
if old in s and '分帧重采样时也要重绘' not in s:
    s = s.replace(old, new, 1)
    print('BUDGET REPAINT OK')
else:
    print('MISS/ALREADY')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)