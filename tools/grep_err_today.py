# -*- coding: utf-8 -*-
from pathlib import Path
src = Path('D:/Program Files (x86)/Steam/steamapps/common/worldbox/Mods/古典经济学/runtime.log')
lines = src.read_text(encoding='utf-8', errors='replace').splitlines() if src.exists() else []
start = 0
for i, ln in enumerate(lines):
    if '=== 启动' in ln:
        start = i
seg = lines[start:]
# 找第一条异常前后 30 行
idx = None
for i, ln in enumerate(seg):
    if '[Unity:Exception]' in ln or '[Unity:Error]' in ln:
        idx = i; break
out = seg[idx: idx+30] if idx is not None else seg[-30:]
Path(r'E:/code/new/工程/wb/ClassicalEconomics/evidence/err_today.txt').write_text('\n'.join(out), encoding='utf-8')
print('seg', len(seg), 'idx', idx)
