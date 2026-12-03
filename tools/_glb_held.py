import os
p = r'D:/Program Files (x86)/Steam/steamapps/workshop/content/1206560/3841943922/Worldfall/models'
names = sorted(f[:-4] for f in os.listdir(p) if f.lower().endswith('.glb'))
print('held:', [n for n in names if n.startswith('held_')])
print('person sample:', [n for n in names if n.startswith('person_')][:6])
print('tile:', [n for n in names if n.startswith('tile_')])