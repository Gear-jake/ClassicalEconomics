import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
if '_lastForceAt' not in s:
    s = s.replace('        private static float _diagAt;', '        private static float _diagAt;\n        private static float _lastForceAt;')
    anchor = '            Ensure(__instance);'
    add = '''            Ensure(__instance);
            // 【2026-11-20 照近代战争「到点必画」】没有脏块也要定期全量重画，
            // 否则政治变化（易主/结盟/占领）会被漏掉，表现为画面停住、要切图层才更新。
            if (Time.unscaledTime - _lastForceAt >= 0.3f)
            {
                _lastForceAt = Time.unscaledTime;
                whole = true;
            }'''
    if anchor in s:
        s = s.replace(anchor, add, 1)
        print('FORCE OK')
    else: print('ENSURE MISS')
else: print('ALREADY')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)