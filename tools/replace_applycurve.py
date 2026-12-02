import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
s = io.open(p, encoding='utf-8').read()
start = s.find('        private static bool ApplyCurve(')
if start < 0:
    print('NO METHOD'); raise SystemExit
i = s.index('{', start); depth = 0
while i < len(s):
    if s[i] == '{': depth += 1
    elif s[i] == '}':
        depth -= 1
        if depth == 0: break
    i += 1
body = open(r'E:/code/new/工程/wb/ClassicalEconomics/tools/applycurve_new.txt', encoding='utf-8').read()
s = s[:start] + body + s[i+1:]
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('REPLACED')