import os, re
root = r'E:/code/new/工程/wb/ClassicalEconomics'
changed = []
def edit(rel, fn):
    p = os.path.join(root, rel)
    if not os.path.isfile(p): return
    s = open(p, encoding='utf-8-sig').read(); o = s
    s = fn(s)
    if s != o:
        open(p, 'w', encoding='utf-8').write(s); changed.append(rel)
edit('Core/Industry/Factory.cs', lambda s: re.sub(r'\n[^\n]*TechLine\.TierOf\([^\n]*\n', '\n', s))
edit('Core/Patches/PatchInstaller.cs', lambda s: re.sub(r'\n[^\n]*PatchTechKingdomWindow[^\n]*\n', '\n', s))
p = os.path.join(root, 'Core/Patches/PatchTechKingdomWindow.cs')
if os.path.isfile(p): os.remove(p); changed.append('DEL PatchTechKingdomWindow.cs')
print('changed:', changed)
left = {}
for d in ('Core', 'UI', 'Models'):
    for dirpath, _, files in os.walk(os.path.join(root, d)):
        for f in files:
            if not f.endswith('.cs'): continue
            fp = os.path.join(dirpath, f)
            t = open(fp, encoding='utf-8-sig').read()
            n = len(re.findall(r'\bTech(Line|Branch|Policy|Military|Armory|Stage|ItemGroups)\b|Firearm(Registry|Issue|Spec|MuzzleFlash)', t))
            if n: left[os.path.relpath(fp, root)] = n
for k, v in sorted(left.items(), key=lambda x: -x[1])[:15]:
    print(v, k)