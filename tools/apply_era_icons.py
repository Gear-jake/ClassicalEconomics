# -*- coding: utf-8 -*-
from pathlib import Path
import shutil, json
ROOT = Path(__file__).resolve().parents[1]
IN = ROOT / 'art_incoming' / 'art' / 'placeholders'
GR = ROOT / 'GameResources'
BK = ROOT / 'backups' / 'art_original' / '20261128' / 'ui' / 'Icons'
MAP = {
 'iconEraCollapse.png': 'ui/Icons/iconEraCollapse.png',
 'iconEraFlourish.png': 'ui/Icons/iconEraFlourish.png',
 'iconEraGolden.png':   'ui/Icons/iconEraGolden.png',
 'iconEraRevival.png':  'ui/Icons/iconEraRevival.png',
 'iconIncite.png':      'ui/Icons/iconIncite.png',
 'iconSuppress.png':    'ui/Icons/iconSuppress.png',
}
done, missing = [], []
for src_name, rel in MAP.items():
    s = IN / src_name
    d = GR / rel
    if not s.exists() or not d.exists():
        missing.append(rel); continue
    BK.mkdir(parents=True, exist_ok=True)
    shutil.copy2(d, BK / src_name)
    shutil.copy2(s, d)
    done.append(rel)
print(json.dumps(dict(done=done, missing=missing), ensure_ascii=False))
