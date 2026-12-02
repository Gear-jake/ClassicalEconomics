import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
s = io.open(p, encoding='utf-8').read()
old = 'float deg = Mathf.Atan2(tang.y, tang.x) * Mathf.Rad2Deg;'
new = '''// 【2026-11-20 用户口径】字要「正着，稍微有点斜」，不能躺下：
                    // 主方向已强制接近水平，这里再把单字倾角钳在 ±22° 内，避免出现 90° 躺倒。
                    float deg = Mathf.Atan2(tang.y, tang.x) * Mathf.Rad2Deg;
                    if (deg > 90f) deg -= 180f; else if (deg < -90f) deg += 180f;
                    deg = Mathf.Clamp(deg, -22f, 22f);'''
if old in s:
    s = s.replace(old, new, 1)
    print('TILT OK')
else: print('TILT MISS')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)