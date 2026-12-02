# -*- coding: utf-8 -*-
from pathlib import Path
src = Path('D:/Program Files (x86)/Steam/steamapps/common/worldbox/Mods/古典经济学/runtime.log')
out = Path(r'E:/code/new/工程/wb/ClassicalEconomics/evidence/runtime_excerpt.txt')
keys = ('信息栏调试', '内阁', 'ClassicalEconomics', '异常', 'Exception', '错误', '商队')
lines = src.read_text(encoding='utf-8', errors='replace').splitlines() if src.exists() else []
hit = [ln for ln in lines if any(k in ln for k in keys)]
out.parent.mkdir(parents=True, exist_ok=True)
out.write_text('\n'.join(hit[-60:]), encoding='utf-8')
print(len(hit))
