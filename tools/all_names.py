import io
p = r'E:/code/new/工程/wb/ClassicalEconomics/Core/Map/Hoi4Labels.cs'
s = io.open(p, encoding='utf-8').read()
start = s.find('        private static bool Lay(Label label')
i = s.index('{', start); depth = 0
while i < len(s):
    if s[i] == '{': depth += 1
    elif s[i] == '}':
        depth -= 1
        if depth == 0: break
    i += 1
body = open(r'E:/code/new/工程/wb/ClassicalEconomics/tools/lay_new.txt', encoding='utf-8').read()
s = s[:start] + body + s[i+1:]
# 城市层：不再限制 24 座（所有城池都显示），仍按人口排序决定放置优先级
s = s.replace('            int limit = Mathf.Min(24, _citySort.Count);', '            int limit = _citySort.Count;   // 所有城池都显示')
io.open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('PATCHED')