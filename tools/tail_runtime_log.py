# -*- coding: utf-8 -*-
from pathlib import Path
p = Path('D:/Program Files (x86)/Steam/steamapps/common/worldbox/Mods/古典经济学/runtime.log')
out = []
if p.exists():
    data = p.read_text(encoding='utf-8', errors='replace').splitlines()
    out = data[-40:]
print('\n'.join(out))
