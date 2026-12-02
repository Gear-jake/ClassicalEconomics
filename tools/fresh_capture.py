import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
if 'FRESH_CAPTURE' not in s:
    idx = s.find('if(repaint.Count>0)')
    if idx > 0:
        ins = '// FRESH_CAPTURE 【2026-11-21】上色前再算一次占领覆盖，保证画出来的是最新战线\n                try { if (Core.PerfSwitches.On("capture")) ApplyCaptureOverrides(); } catch (Exception) { }\n                '
        s = s[:idx] + ins + s[idx:]
        print('FRESH OK')
    else: print('NO PAINT BLOCK')
else: print('ALREADY')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)