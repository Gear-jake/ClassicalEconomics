# -*- coding: utf-8 -*-
from pathlib import Path
import zipfile, shutil, json, sys

ROOT = Path(__file__).resolve().parents[1]
inc = ROOT / 'art_incoming'
zips = list(inc.glob('*.zip'))
if not zips:
    print(json.dumps({'error':'no zip'}, ensure_ascii=False)); sys.exit(0)
zp = zips[0]
dst = inc / '_cabinet_victoria'
if dst.exists():
    shutil.rmtree(dst)
dst.mkdir(parents=True, exist_ok=True)
with zipfile.ZipFile(zp) as z:
    names = z.namelist()
    z.extractall(dst)
out = []
for p in sorted(dst.rglob('*')):
    if p.is_file():
        out.append([str(p.relative_to(dst)).replace('\\','/'), p.stat().st_size])
print(json.dumps({'zip': zp.name, 'count': len(out), 'files': out}, ensure_ascii=False))
