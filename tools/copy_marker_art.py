# -*- coding: utf-8 -*-
from pathlib import Path
import shutil
ROOT = Path(__file__).resolve().parents[1]
GR = ROOT / 'GameResources'
s = GR / 'art' / 'placeholders' / 'path_icon_32.png'
d = GR / 'ui' / 'panels' / 'caravan_marker.png'
if s.exists():
    shutil.copy2(s, d)
    print('copied')
else:
    print('missing', s)
