import os
root = r'E:/code/new/工程/wb/ClassicalEconomics'
p = os.path.join(root, 'tools/Test-FlowTrend.ps1')
s = open(p, encoding='utf-8-sig').read()
old = [l for l in s.split('\n') if 'schema-key-unregistered' in l]
print('lines', len(old))
new = "Test-Mutation -Name 'schema-key-unregistered' -Schema2 ($schema -replace '\\s+FlowTrend,', '')"
for l in old:
    s = s.replace(l, new)
open(p, 'w', encoding='utf-8-sig').write(s)
print('patched')