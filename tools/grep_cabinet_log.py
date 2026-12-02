# -*- coding: utf-8 -*-
from pathlib import Path
src = Path('D:/Program Files (x86)/Steam/steamapps/common/worldbox/Mods/古典经济学/runtime.log')
keys = ('信息栏', '内阁', 'Exception', '失败', 'NullRef')
lines = src.read_text(encoding='utf-8', errors='replace').splitlines() if src.exists() else []
hit = [ln for ln in lines if any(k in ln for k in keys)]
Path(r'E:/code/new/工程/wb/ClassicalEconomics/evidence/cabinet_log.txt').write_text('\n'.join(hit[-40:]), encoding='utf-8')
print(len(hit))
