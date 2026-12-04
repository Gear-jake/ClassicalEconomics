import os, re
root = r'E:/code/new/工程/wb/ClassicalEconomics'
p = os.path.join(root, 'tools/Test-DujYield.ps1')
s = open(p, encoding='utf-8-sig').read()
lines = s.split('\n')
out = []
skip = False
for l in lines:
    if "Test-Mutation -Name 'tax-yield-return-false'" in l:
        out.append("Test-Mutation -Name 'tax-yield-return-false' `")
        out.append("    -PTax2 ($ptax -replace 'LogDujYieldOnce\\(\\);\\s*return true;', 'LogDujYieldOnce(); return false;')")
        skip = True
        continue
    if skip:
        skip = False
        if l.strip().startswith('-PTax2'):
            continue
    out.append(l)
open(p, 'w', encoding='utf-8-sig').write('\n'.join(out))
print('ok')