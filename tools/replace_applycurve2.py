import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
s = io.open(p, encoding='utf-8').read()
start = s.find('        private static bool ApplyCurve(')
i = s.index('{', start); depth = 0
while i < len(s):
    if s[i] == '{': depth += 1
    elif s[i] == '}':
        depth -= 1
        if depth == 0: break
    i += 1
body = open(r'E:/code/new/工程/wb/ClassicalEconomics/tools/applycurve2.txt', encoding='utf-8').read()
s = s[:start] + body + s[i+1:]
# 字段：宽度缓冲
if '_widthBuf' not in s:
    s = s.replace('        private static readonly List<Vector4> _labelRects = new List<Vector4>(64);',
                  '        private static readonly List<Vector4> _labelRects = new List<Vector4>(64);\n        private static readonly List<float> _widthBuf = new List<float>(32);')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('REPLACED2')