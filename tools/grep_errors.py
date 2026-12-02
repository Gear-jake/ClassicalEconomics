# -*- coding: utf-8 -*-
from pathlib import Path
src = Path('D:/Program Files (x86)/Steam/steamapps/common/worldbox/Mods/古典经济学/runtime.log')
lines = src.read_text(encoding='utf-8', errors='replace').splitlines() if src.exists() else []
wall = [ln for ln in lines if ln.startswith('[Unity:') or '信息栏' in ln or '[商队]' in ln or '失败' in ln]
Path(r'E:/code/new/工程/wb/ClassicalEconomics/evidence/errors_excerpt.txt').write_text('\n'.join(wall[-40:]), encoding='utf-8')
print(len(wall))
