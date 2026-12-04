import os
root = r'E:/code/new/工程/wb/ClassicalEconomics'
p = os.path.join(root, 'tools/Test-DujYield.ps1')
s = open(p, encoding='utf-8-sig').read()
old = [l for l in s.split('\n') if "return 'tax-yield-gate-must-return-true'" in l]
print('found lines', len(old))
# 把「整段文件里找 return true」改成「只看 gate 到城主分支之间」
for l in old:
    s = s.replace(l, '')
anchor = "if ($iGate -gt $iLeader) { return 'tax-yield-gate-must-come-before-the-city-leader-branch' }"
ins = anchor + '\n' + "    $gateBlock = $PTax.Substring($iGate, $iLeader - $iGate)" + '\n' + "    if ($gateBlock -notmatch 'return true;') { return 'tax-yield-gate-must-return-true' }"
if anchor in s:
    s = s.replace(anchor, ins, 1)
    open(p, 'w', encoding='utf-8-sig').write(s)
    print('patched')
else:
    print('anchor missing')