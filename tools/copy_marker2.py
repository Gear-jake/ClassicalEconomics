# -*- coding: utf-8 -*-
from pathlib import Path
import shutil, json
ROOT = Path(__file__).resolve().parents[1]
GR = ROOT / 'GameResources'
cands = [
    GR / 'art' / 'units' / 'ce_caravan' / 'path_icon_32.png',
    GR / 'art' / 'units' / 'ce_caravan' / 'portrait_64.png',
]
dst = GR / 'ui' / 'panels' / 'caravan_marker.png'
out = []
for c in cands:
    if c.exists():
        shutil.copy2(c, dst)
        out.append(c.name)
        break
print(json.dumps(out, ensure_ascii=False))
