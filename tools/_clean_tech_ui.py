import os, re
root = r'E:/code/new/工程/wb/ClassicalEconomics'
def load(p): return open(os.path.join(root, p), encoding='utf-8-sig').read()
def save(p, s): open(os.path.join(root, p), 'w', encoding='utf-8').write(s)
for rel in ('UI/KingdomPanelWindow.cs', 'UI/KingdomSidePanel.cs'):
    s = load(rel)
    out = []
    for line in s.split('\n'):
        if re.search(r'Tech\.(TechCatalog|TechPolicy)|TechPolicyKind|BuildTechSection', line):
            continue
        out.append(line)
    s = '\n'.join(out)
    s = re.sub(r'Core\.Tech\.0f', '0f', s)
    s = re.sub(r'Core\.Tech\.0', '0', s)
    s = re.sub(r'Tech\.0f', '0f', s)
    s = re.sub(r'Tech\.0', '0', s)
    save(rel, s)
print('done')