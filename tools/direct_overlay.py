import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
if 'DIRECT_OVERLAY' not in s:
    anchor = 'repaint.Clear();if (BorderCanvas.Enabled) BorderCanvas.Publish(calculator.pixels);'
    add = '''// DIRECT_OVERLAY 【2026-11-21】占领格直接写进像素（绕开 Paint 的块级逻辑），保证战线一定可见\n                try\n                {\n                    if (captureOwner.Length == owner.Length && calculator.pixels != null)\n                    {\n                        var px = calculator.pixels;\n                        for (int i = 0; i < captureOwner.Length; i++)\n                        {\n                            int pi = captureOwner[i];\n                            if (pi <= 0 || pi >= colors.Count) continue;\n                            if (i >= px.Length) break;\n                            px[i] = colors[pi].Inside;\n                        }\n                    }\n                }\n                catch (Exception) { }\n                ''' + anchor
    if anchor in s:
        s = s.replace(anchor, add, 1)
        print('OVERLAY OK')
    else: print('ANCHOR MISS')
else: print('ALREADY')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)