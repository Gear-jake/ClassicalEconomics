# -*- coding: utf-8 -*-
from pathlib import Path
import io, sys
p = Path('D:/Program Files (x86)/Steam/steamapps/common/worldbox/Mods/古典经济学/runtime.log')
lines = p.read_text(encoding='utf-8', errors='replace').splitlines() if p.exists() else []
tail = lines[-80:]
out = io.StringIO()
for ln in tail:
    out.write(ln.replace('\r','') + '\n')
sys.stdout.write(out.getvalue())
