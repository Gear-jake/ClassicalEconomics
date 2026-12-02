# -*- coding: utf-8 -*-
from PIL import Image
from pathlib import Path
ROOT = Path(__file__).resolve().parents[1]
IN = ROOT / 'art_incoming' / 'art' / 'placeholders'
OUT = ROOT / 'docs' / 'mockups'
names = ['unit_caravan_walk_8dir.png','unit_caravan_swim_8dir.png','unit_caravan_die_8dir.png',
         'unit_caravan_idle_8dir.png','unit_caravan_sit_8dir.png','unit_caravan_attack_8dir.png',
         'unit_ship_walk_8dir.png','unit_ship_idle_8dir.png','unit_ship_sail_8dir.png']
scale = 3
cw, ch = 128*scale, 256*scale
cols = 3
rowsn = 3
sheet = Image.new('RGBA', (cols*cw, rowsn*ch), (24,28,26,255))
for i,n in enumerate(names):
    p = IN/n
    if not p.exists(): continue
    im = Image.open(p).convert('RGBA')
    im2 = im.resize((im.width*scale, im.height*scale), Image.NEAREST)
    x = (i%cols)*cw + (cw-im2.width)//2
    y = (i//cols)*ch
    sheet.alpha_composite(im2, (x,y))
sheet.save(OUT/'check_units_grid.png')
print('OK', sheet.size)
