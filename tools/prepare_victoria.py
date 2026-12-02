# -*- coding: utf-8 -*-
from pathlib import Path
import json, shutil
from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
src_dir = ROOT / 'art_incoming' / '_cabinet_victoria'
OUT = ROOT / 'docs' / 'mockups'

pngs = sorted([p for p in src_dir.rglob('*.png')])
order = ['qian','zhengce','faling','waijiao','jingji']
info = []
for i, p in enumerate(pngs):
    tag = order[i] if i < len(order) else 'extra%d' % i
    dst = OUT / ('victoria_%s.png' % tag)
    shutil.copy2(p, dst)
    im = Image.open(p)
    info.append({'tag': tag, 'size': list(im.size), 'bytes': p.stat().st_size,
                 'name': p.name.encode('utf-8', 'replace').decode('utf-8')})

mds = [p for p in src_dir.rglob('*.md')]
md_info = []
for p in mds:
    dst = ROOT / 'docs' / 'cabinet-victoria-spec.md'
    shutil.copy2(p, dst)
    md_info.append(dst.name)

print(json.dumps({'images': info, 'spec': md_info}, ensure_ascii=False))
