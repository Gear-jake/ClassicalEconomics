import io, re
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.Overlay.cs'
s = io.open(p, encoding='utf-8').read()
def cut_method(text, sig):
    i = text.find(sig)
    if i < 0: return text, False
    start = text.rfind('\n', 0, i) + 1
    j = text.index('{', i); depth = 0
    while j < len(text):
        if text[j] == '{': depth += 1
        elif text[j] == '}':
            depth -= 1
            if depth == 0: break
        j += 1
    end = text.find('\n', j)
    return text[:start] + text[end+1:], True
for sig in ['internal static int PaintOverlay(', 'private static bool OverlayEdge(', 'internal static City OverlayCityAt(']:
    s, ok = cut_method(s, sig)
    print(sig[:30], ok)
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)