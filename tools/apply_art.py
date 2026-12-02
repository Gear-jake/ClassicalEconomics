# -*- coding: utf-8 -*-
from PIL import Image
from pathlib import Path
import shutil, json

ROOT = Path(__file__).resolve().parents[1]
IN = ROOT / 'art_incoming'
GR = ROOT / 'GameResources'
BK = ROOT / 'backups' / 'art_original' / '20261128'
OUT = ROOT / 'docs' / 'mockups'

# 放大预览：商队行走 4x
p = IN / 'art' / 'placeholders' / 'unit_caravan_walk_8dir.png'
if p.exists():
    im = Image.open(p).convert('RGBA')
    im.resize((im.width*4, im.height*4), Image.NEAREST).save(OUT / 'check_caravan_walk_4x.png')

copied, skipped, missing = [], [], []
for p in sorted(IN.rglob('*.png')):
    name = p.name
    if name.startswith('unit_'):
        skipped.append(name)          # B 组待复命，暂不替换
        continue
    rel = p.relative_to(IN)
    dst = GR / rel
    if not dst.exists():
        missing.append(str(rel))
        continue
    try:
        BK.mkdir(parents=True, exist_ok=True)
        bdst = BK / rel
        bdst.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(dst, bdst)       # 备份旧图
        shutil.copy2(p, dst)          # 覆盖
        copied.append(str(rel))
    except Exception as e:
        missing.append(str(rel) + ' ERR ' + str(e))

print(json.dumps(dict(copied=len(copied), skipped=len(skipped), missing=missing,
                      copiedList=copied), ensure_ascii=False))
