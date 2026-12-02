# -*- coding: utf-8 -*-
from pathlib import Path
import shutil, json
ROOT = Path(__file__).resolve().parents[1]
GR = ROOT / 'GameResources'
src_p = GR / 'art' / 'placeholders' / 'panel_emblem_128.png'
dst_p = GR / 'ui' / 'panels' / 'emblem_128.png'
done = []
if src_p.exists():
    shutil.copy2(src_p, dst_p)
    done.append('emblem_128.png')
# 顺带把角花也放进 UI 目录，方便外框装饰用
sp = GR / 'ui' / 'panels' / 'kingdom_corner_sprig.png'
if sp.exists(): done.append('corner ok')
print(json.dumps(done, ensure_ascii=False))
