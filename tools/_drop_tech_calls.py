import os, re
root = r'E:/code/new/工程/wb/ClassicalEconomics'
def strip(rel, pred):
    p = os.path.join(root, rel)
    if not os.path.isfile(p): return 0
    lines = open(p, encoding='utf-8-sig').read().split('\n')
    out = [l for l in lines if not pred(l)]
    if len(out) != len(lines):
        open(p, 'w', encoding='utf-8').write('\n'.join(out)); return 1
    return 0
n = 0
n += strip('Core/PatchInstaller.cs', lambda l: 'PatchTechKingdomWindow' in l)
n += strip('EconomyModMain.cs', lambda l: 'TechArmory.Init()' in l or 'FirearmMuzzleFlash.Init()' in l)
print('files', n)