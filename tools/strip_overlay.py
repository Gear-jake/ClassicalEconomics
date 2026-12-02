import io, re
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.Overlay.cs'
s = io.open(p, encoding='utf-8').read()
def cut(text, sig):
    i = text.find(sig)
    if i < 0: return text, False
    start = text.rfind('\n', 0, i) + 1
    j = text.index('{', i); d = 0
    while j < len(text):
        if text[j] == '{': d += 1
        elif text[j] == '}':
            d -= 1
            if d == 0: break
        j += 1
    end = text.find('\n', j) + 1
    return text[:start] + text[end:], True
for sig in ['private static void AfterDraw()', 'private static bool ColorZoneTakeover(']:
    s, ok = cut(s, sig)
    print(sig[:28], ok)
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('LINES', s.count(chr(10)))