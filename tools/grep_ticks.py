# -*- coding: utf-8 -*-
from pathlib import Path
src = Path('D:/Program Files (x86)/Steam/steamapps/common/worldbox/Mods/古典经济学/runtime.log')
lines = src.read_text(encoding='utf-8', errors='replace').splitlines() if src.exists() else []
start = 0
for i, ln in enumerate(lines):
    if '=== 启动' in ln:
        start = i
seg = lines[start:]
ticks = [ln for ln in seg if 'tick cur=' in ln]
Path(r'E:/code/new/工程/wb/ClassicalEconomics/evidence/ticks.txt').write_text('\n'.join(ticks[-25:]), encoding='utf-8')
print('seg', len(seg), 'ticks', len(ticks))
