import os, re
root = r'E:/code/new/工程/wb/ClassicalEconomics'
p = os.path.join(root, 'UI/KingdomSidePanel.cs')
lines = open(p, encoding='utf-8-sig').read().split('\n')
# 删除 325~344（1-based）这段失去方法头的科技块
del lines[324:344]
s = '\n'.join(lines)
s = '\n'.join(l for l in s.split('\n') if 'BuildTechSection' not in l)
open(p, 'w', encoding='utf-8').write(s)
print('ok', len(lines))