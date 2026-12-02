import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
if 'FORCE_UPLOAD' not in s:
    idx = s.find('repaint.Clear()')
    if idx > 0:
        ins = 'repaint.Clear();\n                // FORCE_UPLOAD 【2026-11-20】Draw 返回 false 跳过了原版，必须自己 setDirty+updatePixels，
                // 否则像素只写进数组、永远传不到显存 ⇒ 战线推进了却看不出来。\n                try { calculator.setDirty(); calculator.updatePixels(); calculator._dirty = false; } catch (Exception) { }\n                '
        s = s[:idx] + ins + s[idx+len('repaint.Clear();'):]
        print('UPLOAD INSERTED')
    else: print('NO CLEAR')
else: print('ALREADY')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)