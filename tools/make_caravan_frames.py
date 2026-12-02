# -*- coding: utf-8 -*-
from PIL import Image, ImageDraw
from pathlib import Path
import json, os

ROOT = Path(__file__).resolve().parents[1]
SRC = ROOT / 'GameResources' / 'art' / 'units' / 'ce_caravan'
DST = ROOT / 'GameResources' / 'actors' / 'units' / 'ce_caravan' / 'ce_caravan'
DST.mkdir(parents=True, exist_ok=True)

CELL = 32
def cut(sheet_name, frames, row, prefix):
    p = SRC / sheet_name
    if not p.exists(): return []
    im = Image.open(p).convert('RGBA')
    out = []
    for f in range(frames):
        box = (f*CELL, row*CELL, (f+1)*CELL, (row+1)*CELL)
        crop = im.crop(box)
        name = '%s_%d.png' % (prefix, f)
        crop.save(DST / name)
        out.append(name)
    return out

made = []
made += cut('walk_8dir.png', 4, 0, 'walk')
made += cut('swim_8dir.png', 4, 0, 'swim')
made += cut('attack_8dir.png', 3, 0, 'attack')
made += cut('die_8dir.png', 3, 0, 'die')
made += cut('idle_8dir.png', 2, 0, 'idle')

# sprites.json：与参考模组同格式（默认 pivot 0.5 / 0）
spec = {
  "Default": {"PivotX": 0.5, "PivotY": 0.0, "RectX": 0, "RectY": 0, "PixelsPerUnit": 1},
  "Specific": []
}
(DST / 'sprites.json').write_text(json.dumps(spec, indent=2), encoding='utf-8')
print(json.dumps({'frames': made, 'dir': str(DST)}, ensure_ascii=False))
