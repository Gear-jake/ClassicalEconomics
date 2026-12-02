# -*- coding: utf-8 -*-
from pathlib import Path
src = Path('D:/Program Files (x86)/Steam/steamapps/common/worldbox/Mods/古典经济学/runtime.log')
lines = src.read_text(encoding='utf-8', errors='replace').splitlines() if src.exists() else []
start = 0
for i, ln in enumerate(lines):
    if '=== 启动' in ln:
        start = i
seg = lines[start:]
hits = [ln for ln in seg if ('[商队]' in ln) or ('[Unity:' in ln) or ('ClassicalEconomics' in ln)]
Path(r'E:/code/new/工程/wb/ClassicalEconomics/evidence/caravan_now.txt').write_text('\n'.join(hits[:60]), encoding='utf-8')
print(len(seg), len(hits))
