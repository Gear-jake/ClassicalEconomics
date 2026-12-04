import os
root = r'E:/code/new/工程/wb/ClassicalEconomics'
p = os.path.join(root, 'tools/Test-SaveSchema.ps1')
s = open(p, encoding='utf-8-sig').read()
for k in ("'rb_tech_stage', ", "'rb_tech_points', ", "'rb_tech_unlocked', ", "'rb_tech_policy', "):
    s = s.replace(k, '')
open(p, 'w', encoding='utf-8-sig').write(s)
print('ok')