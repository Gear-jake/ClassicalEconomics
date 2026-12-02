# -*- coding: utf-8 -*-
from PIL import Image
from pathlib import Path
import json

ROOT = Path(__file__).resolve().parents[1]
IN = ROOT / 'art_incoming' / 'art' / 'placeholders'
OUT = ROOT / 'docs' / 'mockups'
OUT.mkdir(parents=True, exist_ok=True)

SPEC = {
 'unit_caravan_walk_8dir.png': (128,256,4),
 'unit_caravan_idle_8dir.png': (64,256,2),
 'unit_caravan_attack_8dir.png': (96,256,3),
 'unit_caravan_swim_8dir.png': (128,256,4),
 'unit_caravan_die_8dir.png': (96,256,3),
 'unit_caravan_sit_8dir.png': (64,256,2),
 'unit_ship_walk_8dir.png': (128,256,4),
 'unit_ship_idle_8dir.png': (64,256,2),
 'unit_ship_sail_8dir.png': (128,256,4),
}

rows = []
for name,(ew,eh,frames) in SPEC.items():
    p = IN/name
    if not p.exists():
        rows.append(dict(file=name, status='MISSING')); continue
    im = Image.open(p).convert('RGBA')
    w,h = im.size
    size_ok = (w==ew and h==eh)
    cell = 32
    colors = len({c for c in im.getdata() if c[3] > 8})
    # per-row frame variety + per-cell margin
    rowVariety = []
    marginOk = True
    for r in range(8):
        sigs = set()
        for f in range(frames):
            box = (f*cell, r*cell, (f+1)*cell, (r+1)*cell)
            crop = im.crop(box)
            sigs.add(crop.tobytes())
            # 2px transparent margin
            px = crop.load()
            for x in range(cell):
                for y in list(range(0,2)) + list(range(cell-2,cell)):
                    if px[x,y][3] > 8: marginOk = False
            for y in range(cell):
                for x in list(range(0,2)) + list(range(cell-2,cell)):
                    if px[x,y][3] > 8: marginOk = False
        rowVariety.append(len(sigs))
    # row distinctness: count distinct row images
    rowSigs = set()
    for r in range(8):
        rowSigs.add(im.crop((0, r*cell, w, (r+1)*cell)).tobytes())
    ok = size_ok and colors <= 12 and marginOk and min(rowVariety) >= max(2, frames//2) and len(rowSigs) >= 4
    rows.append(dict(file=name, size='%dx%d'%(w,h), expect='%dx%d'%(ew,eh), size_ok=size_ok,
                     frames=frames, colors=colors, margin_ok=marginOk,
                     frame_variety=rowVariety, distinct_rows=len(rowSigs), pass_=ok))

# contact sheet 4x
cell=32; scale=4
names=[n for n in SPEC if (IN/n).exists()]
cols=len(names)
cw=128*scale; ch=256*scale
sheet=Image.new('RGBA',(cols*cw, ch),(26,30,28,255))
for i,n in enumerate(names):
    im=Image.open(IN/n).convert('RGBA')
    im2=im.resize((im.width*scale, im.height*scale), Image.NEAREST)
    sheet.alpha_composite(im2,(i*cw + (cw-im2.width)//2, 0))
sheet.save(OUT/'incoming_units_sheet.png')
print(json.dumps(rows, ensure_ascii=False))
