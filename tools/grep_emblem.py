# -*- coding: utf-8 -*-
from pathlib import Path
src = Path('D:/Program Files (x86)/Steam/steamapps/common/worldbox/Mods/古典经济学/runtime.log')
lines = src.read_text(encoding='utf-8', errors='replace').splitlines() if src.exists() else []
idx = None
for i, ln in enumerate(lines):
    if '20:37:36' in ln and 'Exception' in ln:
        idx = i; break
out = lines[idx: idx + 40] if idx is not None else lines[-40:]
Path(r'E:/code/new/工程/wb/ClassicalEconomics/evidence/emblem_err.txt').write_text('\n'.join(out), encoding='utf-8')
print('idx', idx)
