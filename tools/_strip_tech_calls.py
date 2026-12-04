import os, re
root = r'E:/code/new/工程/wb/ClassicalEconomics'
targets = []
for d in ('Core', 'UI', 'Models'):
    for dirpath, _, files in os.walk(os.path.join(root, d)):
        for f in files:
            if f.endswith('.cs'):
                targets.append(os.path.join(dirpath, f))
subs = [
    (r'TechLine\.(StageOf|UnlockedCountOf|PointsOf)\([^()]*\)', '0'),
    (r'TechLine\.TradeBonusOf\([^()]*\)', '0f'),
    (r'TechLine\.EfficiencyOf\([^()]*\)', '1f'),
    (r'TechPolicy\.(TaxBaseBonusOf|BuildDiscountOf)\([^()]*\)', '0f'),
    (r'TechStage\.Renaissance', '0'),
]
changed = []
for p in targets:
    s = open(p, encoding='utf-8-sig').read()
    o = s
    for pat, rep in subs:
        s = re.sub(pat, rep, s)
    if s != o:
        open(p, 'w', encoding='utf-8').write(s)
        changed.append(os.path.relpath(p, root))
print(len(changed))
print('\n'.join(changed[:20]))