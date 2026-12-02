import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
old = 'if(hasOwners)calculator.drawEnd(zone);'
new = '''if(hasOwners)calculator.drawEnd(zone);'''
if 'calculator.updatePixels()' not in s:
    # 在 Draw 的 repaint 循环结束后补上传（照近代战争原版写法）
    anchor = '            if(hasOwners)calculator.drawEnd(zone);'
    # 找 repaint 循环之后的收尾点：在 'repaint.Clear()' 附近插入
    idx = s.find('repaint.Clear()')
    if idx > 0:
        ins = 'repaint.Clear();\n                // 【2026-11-20 照近代战争】自己上传纹理：返回 false 跳过了原版的 updatePixels，\n                // 不补这一句像素就进不了显存 —— 这正是「必须切图层才看得见」的根因。\n                try { calculator.setDirty(); calculator.updatePixels(); calculator._dirty=false; } catch (Exception) { }\n                '
        s = s[:idx] + ins + s[idx+len('repaint.Clear();'):]
        print('UPLOAD OK')
    else: print('CLEAR MISS')
else: print('ALREADY')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)