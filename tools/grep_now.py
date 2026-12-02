# -*- coding: utf-8 -*-
from pathlib import Path
src = Path('D:/Program Files (x86)/Steam/steamapps/common/worldbox/Mods/古典经济学/runtime.log')
lines = src.read_text(encoding='utf-8', errors='replace').splitlines() if src.exists() else []
start = 0
for i, ln in enumerate(lines):
    if '=== 启动' in ln:
        start = i
seg = lines[start:]
exc = [i for i, ln in enumerate(seg) if 'Exception' in ln]
car = [ln for ln in seg if '[商队]' in ln]
out = []
if exc:
    out = seg[exc[0]: exc[0]+14]
Path(r'E:/code/new/工程/wb/ClassicalEconomics/evidence/err_now.txt').write_text('\n'.join(out), encoding='utf-8')
Path(r'E:/code/new/工程/wb/ClassicalEconomics/evidence/car_now.txt').write_text('\n'.join(car[-14:]), encoding='utf-8')
print('seg', len(seg), 'exc', len(exc), 'car', len(car))
