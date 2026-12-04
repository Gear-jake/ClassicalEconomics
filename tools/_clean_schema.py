import os, re
root = r'E:/code/new/工程/wb/ClassicalEconomics'
p = os.path.join(root, 'Core/SaveSchema.cs')
lines = open(p, encoding='utf-8-sig').read().split('\n')
out = []
for l in lines:
    if 'rb_tech_stage' in l or 'rb_tech_policy' in l or re.search(r'^\s*TechStage,\s*$', l) or re.search(r'^\s*TechPolicy,\s*$', l):
        continue
    if 'bit = TechPolicyKind' in l:
        continue
    out.append(l)
open(p, 'w', encoding='utf-8').write('\n'.join(out))
print('removed', len(lines) - len(out))