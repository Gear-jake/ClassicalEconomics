import os, re
root = r'E:/code/new/工程/wb/ClassicalEconomics'
p = os.path.join(root, 'Core/SaveSchema.cs')
lines = open(p, encoding='utf-8-sig').read().split('\n')
out = []
for l in lines:
    if re.search(r'rb_tech_(points|unlocked)', l): continue
    if re.search(r'^\s*Tech(Points|Unlocked),\s*$', l): continue
    if 'TechPoints' in l or 'TechUnlocked' in l: continue
    out.append(l)
open(p, 'w', encoding='utf-8').write('\n'.join(out))
print('removed', len(lines) - len(out))