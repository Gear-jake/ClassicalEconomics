import os, collections, json
roots = {
  'AW3': r'D:/Program Files (x86)/Steam/steamapps/common/worldbox/mods/AncientWarfare3.0',
  'EMPIRECRAFT': r'D:/Program Files (x86)/Steam/steamapps/common/worldbox/mods/EMPIRECRAFT(帝国盒子)',
  'DiplomacyOverhaul': r'D:/Program Files (x86)/Steam/steamapps/workshop/content/1206560/3817246294',
  'EarlyModernWar': r'D:/Program Files (x86)/Steam/steamapps/common/worldbox/mods/Re-EarlyMordenWar',
  'Civilizations': r'D:/Program Files (x86)/Steam/steamapps/workshop/content/1206560/3824063532',
  'CombatGods': r'D:/Program Files (x86)/Steam/steamapps/workshop/content/1206560/3819684072',
}
for k, p in roots.items():
    if not os.path.isdir(p):
        print(k, 'MISSING', p); continue
    exts = collections.Counter(); cs = 0; dll = []
    for dp, _, fs in os.walk(p):
        for f in fs:
            e = os.path.splitext(f)[1].lower(); exts[e] += 1
            if e == '.cs': cs += 1
            if e == '.dll' and os.path.getsize(os.path.join(dp, f)) > 20000: dll.append((f, os.path.getsize(os.path.join(dp, f)) // 1024))
    top = ', '.join((a or 'noext') + 'x' + str(b) for a, b in exts.most_common(5))
    print(k, '| cs=', cs, '|', top, '| dll=', dll[:3])