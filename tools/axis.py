import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
s = io.open(p, encoding='utf-8').read()
old = '            bool isCity = false;'
new = '''            // 【2026-11-20 用户口径】汉字要横着读：主方向强制取「更接近水平」的那条轴，
            // 这样字沿接近水平的弧线排开（略微弯曲），不会竖着摞。
            if (Mathf.Abs(dir.y) > Mathf.Abs(dir.x)) { dir = new Vector2(dir.y, -dir.x); perp = new Vector2(-dir.y, dir.x); }
            bool isCity = false;'''
if old in s:
    s = s.replace(old, new, 1)
    print('AXIS OK')
else: print('AXIS MISS')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)