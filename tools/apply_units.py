# -*- coding: utf-8 -*-
from pathlib import Path
import shutil, json
ROOT = Path(__file__).resolve().parents[1]
IN = ROOT / 'art_incoming' / 'art' / 'placeholders'
GR = ROOT / 'GameResources'
BK = ROOT / 'backups' / 'art_original' / '20261128' / 'units'
UNIT = GR / 'art' / 'units' / 'ce_caravan'
SHIP = GR / 'art' / 'units' / 'ce_ship'
UNIT.mkdir(parents=True, exist_ok=True)
SHIP.mkdir(parents=True, exist_ok=True)
BK.mkdir(parents=True, exist_ok=True)

MAP = {
 'unit_caravan_walk_8dir.png':  UNIT / 'walk_8dir.png',
 'unit_caravan_idle_8dir.png':  UNIT / 'idle_8dir.png',
 'unit_caravan_attack_8dir.png':UNIT / 'attack_8dir.png',
 'unit_caravan_swim_8dir.png':  UNIT / 'swim_8dir.png',
 'unit_caravan_die_8dir.png':   UNIT / 'die_8dir.png',
 'unit_caravan_sit_8dir.png':   UNIT / 'sit_8dir.png',
 'unit_ship_walk_8dir.png':     SHIP / 'walk_8dir.png',
 'unit_ship_idle_8dir.png':     SHIP / 'idle_8dir.png',
 'unit_ship_sail_8dir.png':     SHIP / 'sail_8dir.png',
}
done, missing = [], []
for src_name, dst in MAP.items():
    s = IN / src_name
    if not s.exists():
        missing.append(src_name); continue
    if dst.exists():
        shutil.copy2(dst, BK / dst.name)
    shutil.copy2(s, dst)
    done.append(str(dst.relative_to(GR)).replace('\\','/'))
print(json.dumps(dict(done=done, missing=missing), ensure_ascii=False))
