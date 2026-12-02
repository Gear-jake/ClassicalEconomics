import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/CityBorderMap.Overlay.cs'
s = io.open(p, encoding='utf-8').read()
marker = '    // 【2026-11-19 全面接管】'
start = s.find(marker)
if start < 0:
    print('BLOCK NOT FOUND'); raise SystemExit
sig = s.find('private static bool ColorZoneTakeover', start)
i = s.index('{', sig); depth = 0
while i < len(s):
    if s[i] == '{': depth += 1
    elif s[i] == '}':
        depth -= 1
        if depth == 0: break
    i += 1
end = s.find('\n', i) + 1
block = s[start:end]
s = s[:start] + s[end:]
anchor = '    [HarmonyPrefix,HarmonyPatch(typeof(QuantumSpriteLibrary),nameof(QuantumSpriteLibrary.drawCapturingZones))]'
j = s.find(anchor)
if j < 0:
    print('ANCHOR GONE'); raise SystemExit
s = s[:j] + block + '\n' + s[j:]
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('MOVED')