import io, re
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.cs'
s = io.open(p, encoding='utf-8').read()
if '_lastCam' in s and 'private static Vector3 _lastCam' not in s:
    m = re.search(r'(\n\s*private static bool whole[^\n]*\n)', s)
    if m:
        s = s[:m.end(1)] + '        private static Vector3 _lastCam;\n        private static float _forceWholeAt;\n' + s[m.end(1):]
        print('FIELDS ADDED')
    else: print('NO DECL')
else: print('SKIP')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)