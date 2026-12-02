import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
s = io.open(p, encoding='utf-8').read()
anchor = 'if (Mathf.Abs(dir.y) > Mathf.Abs(dir.x)) { dir = new Vector2(dir.y, -dir.x); perp = new Vector2(-dir.y, dir.x); }'
add = anchor + '\n            // 【2026-11-20 修「名字倒过来」】方向必须朝右（x>0），否则字符从右往左排、读起来是反的\n            if (dir.x < 0f) { dir = new Vector2(-dir.x, -dir.y); perp = new Vector2(-perp.x, -perp.y); }'
if anchor in s:
    s = s.replace(anchor, add, 1)
    print('DIRECTION OK')
else: print('MISS')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)