import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
s = io.open(p, encoding='utf-8').read()
s = s.replace('            bool isCity = scaleMul < 1f;', '            // 【2026-11-20 用户口径】汉字要「横着」= 跟着弧线旋转（HOI4 那种），城市名也一样；\n            // 不再强制水平正立（那会让字看起来是竖着摞的）。\n            bool isCity = false;')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('CURVED ALL OK')