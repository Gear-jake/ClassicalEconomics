import re
p = r'D:/Program Files (x86)/Steam/steamapps/workshop/content/1206560/3814551764/Worldfall.dll'
data = open(p, 'rb').read()
pat = re.compile(rb'[ -~]{5,120}')
hits = set()
for m in pat.finditer(data):
    s = m.group().decode('ascii', 'ignore')
    if any(k in s for k in ('Worldfall', 'Possess', 'possess', 'HUD_', 'WorldfallBridge')):
        hits.add(s)
print('count', len(hits))
for s in sorted(hits)[:60]:
    print(s[:110])