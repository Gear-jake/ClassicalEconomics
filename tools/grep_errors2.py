# -*- coding: utf-8 -*-
from pathlib import Path
src = Path('D:/Program Files (x86)/Steam/steamapps/common/worldbox/Mods/古典经济学/runtime.log')
lines = src.read_text(encoding='utf-8', errors='replace').splitlines() if src.exists() else []
hits = [ln for ln in lines if ('[Unity:' in ln) or ('Exception' in ln) or ('失败' in ln) or ('错误' in ln)]
Path(r'E:/code/new/工程/wb/ClassicalEconomics/evidence/errors2.txt').write_text('\n'.join(hits[-50:]), encoding='utf-8')
print(len(hits))
