import os, re
root = r'E:/code/new/工程/wb/ClassicalEconomics'
n = 0
for d in ('Core', 'UI', 'Models'):
    for dirpath, _, files in os.walk(os.path.join(root, d)):
        for f in files:
            if not f.endswith('.cs'): continue
            p = os.path.join(dirpath, f)
            s = open(p, encoding='utf-8-sig').read(); o = s
            s = s.replace('Core.Tech.0f', '0f').replace('Core.Tech.0', '0')
            s = s.replace('Tech.0f', '0f').replace('Tech.0', '0')
            if s != o:
                open(p, 'w', encoding='utf-8').write(s); n += 1
print('files', n)