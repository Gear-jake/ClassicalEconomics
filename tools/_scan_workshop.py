import json, os, collections
root = r'D:/Program Files (x86)/Steam/steamapps/workshop/content/1206560'
for d in sorted(os.listdir(root)):
    p = os.path.join(root, d)
    mj = os.path.join(p, 'mod.json')
    name = ''
    if os.path.isfile(mj):
        try:
            name = json.load(open(mj, encoding='utf-8')).get('name', '')
        except Exception:
            name = '?'
    exts = collections.Counter()
    for dirpath, _, files in os.walk(p):
        for f in files:
            exts[os.path.splitext(f)[1].lower()] += 1
    low = name.lower()
    if ('civil' in low) or ('worldfall' in low) or ('bridge' in low) or ('3d' in low):
        top = ', '.join((k or 'noext') + 'x' + str(v) for k, v in exts.most_common(6))
        print(d, '|', name, '|', top)