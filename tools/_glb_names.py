import os, collections, re
p = r'D:/Program Files (x86)/Steam/steamapps/workshop/content/1206560/3841943922/Worldfall/models'
names = [f[:-4] for f in os.listdir(p) if f.lower().endswith('.glb')]
pref = collections.Counter()
for n in names:
    head = n.split('_')[0]
    pref[head] += 1
print('total', len(names))
print('prefixes', pref.most_common(12))
print('item samples', [n for n in names if n.startswith('item_')][:8])
print('building samples', [n for n in names if n.startswith('building_')][:6])
print('weapon-ish', [n for n in names if 'gun' in n or 'rifle' in n or 'cannon' in n][:8])