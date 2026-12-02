# -*- coding: utf-8 -*-
from PIL import Image
from pathlib import Path
import json, collections

ROOT = Path(__file__).resolve().parents[1]
IN = ROOT / 'art_incoming'
EXPECT = {
 'ui/panels/kingdom_plate_v2.png': (512,512,40),
 'ui/panels/panel_9slice.png': (256,256,24),
 'ui/panels/paper_9slice.png': (512,512,32),
 'ui/panels/paper_button_9slice.png': (256,96,20),
 'ui/panels/button_9slice.png': (192,64,18),
 'ui/panels/tab_on.png': (128,48,16),
 'ui/panels/tab_off.png': (128,48,16),
 'ui/panels/icon_badge.png': (64,64,0),
 'ui/panels/kingdom_corner_sprig.png': (64,64,0),
 'ui/panels/kingdom_panel_plate.png': (0,0,0),
 'ui/panels/kingdom_classical_frame.png': (0,0,0),
 'art/placeholders/cargo_beer_64.png': (64,64,0),
 'art/placeholders/cargo_pottery_64.png': (64,64,0),
 'art/placeholders/cargo_ironware_64.png': (64,64,0),
 'art/placeholders/cargo_textile_64.png': (64,64,0),
 'art/placeholders/cargo_honey_64.png': (64,64,0),
 'art/placeholders/cargo_herbs_64.png': (64,64,0),
 'art/placeholders/cargo_fur_64.png': (64,64,0),
 'art/placeholders/cargo_spice_64.png': (64,64,0),
 'art/placeholders/cargo_generic_64.png': (64,64,0),
 'art/placeholders/panel_emblem_128.png': (128,128,0),
 'art/placeholders/portrait_frame_72.png': (72,72,0),
 'art/placeholders/route_marker_48.png': (48,48,0),
 'art/placeholders/caravan_badge_32.png': (32,32,0),
 'art/placeholders/minimap_dot_8.png': (8,8,0),
 'art/placeholders/stamp_cargo_96.png': (96,96,0),
 'art/placeholders/nav_overview_32.png': (32,32,0),
 'art/placeholders/nav_econ_32.png': (32,32,0),
 'art/placeholders/nav_city_32.png': (32,32,0),
 'art/placeholders/nav_pop_32.png': (32,32,0),
 'art/placeholders/nav_policy_32.png': (32,32,0),
 'art/placeholders/nav_military_32.png': (32,32,0),
 'art/placeholders/nav_diplo_32.png': (32,32,0),
 'art/placeholders/section_caravan_24.png': (24,24,0),
 'art/placeholders/section_market_24.png': (24,24,0),
 'art/placeholders/section_treasury_24.png': (24,24,0),
 'art/placeholders/section_specialty_24.png': (24,24,0),
 'art/placeholders/section_route_24.png': (24,24,0),
 'art/placeholders/section_cargo_24.png': (24,24,0),
 'art/placeholders/iconEraFlourish.png': (32,32,0),
 'art/placeholders/iconEraGolden.png': (32,32,0),
 'art/placeholders/iconEraRevival.png': (32,32,0),
 'art/placeholders/iconEraCollapse.png': (32,32,0),
 'art/placeholders/iconIncite.png': (32,32,0),
 'art/placeholders/iconSuppress.png': (32,32,0),
 'art/placeholders/unit_caravan_walk_8dir.png': (128,256,0),
 'art/placeholders/unit_caravan_idle_8dir.png': (64,256,0),
 'art/placeholders/unit_caravan_attack_8dir.png': (96,256,0),
 'art/placeholders/unit_caravan_swim_8dir.png': (128,256,0),
 'art/placeholders/unit_caravan_die_8dir.png': (96,256,0),
 'art/placeholders/unit_caravan_sit_8dir.png': (64,256,0),
 'art/placeholders/unit_ship_walk_8dir.png': (128,256,0),
 'art/placeholders/unit_ship_idle_8dir.png': (64,256,0),
 'art/placeholders/unit_ship_sail_8dir.png': (128,256,0),
}

rows = []
for p in sorted(IN.rglob('*.png')):
    rel = str(p.relative_to(IN)).replace('\\','/')
    im = Image.open(p).convert('RGBA')
    w,h = im.size
    px = list(im.getdata())
    opaque = sum(1 for c in px if c[3] > 8)
    colors = len({c for c in px if c[3] > 8})
    exp = EXPECT.get(rel)
    size_ok = (exp is None) or (exp[0]==0) or (w==exp[0] and h==exp[1])
    corner_ok = None
    if exp and exp[2] > 0:
        b = exp[2]
        tl = im.crop((0,0,b,b)).tobytes()
        tr = im.crop((w-b,0,w,b)).transpose(Image.FLIP_LEFT_RIGHT).tobytes()
        bl = im.crop((0,h-b,b,h)).transpose(Image.FLIP_TOP_BOTTOM).tobytes()
        br = im.crop((w-b,h-b,w,h)).transpose(Image.ROTATE_180).tobytes()
        corner_ok = (tl==tr==bl==br)
    rows.append(dict(file=rel, size='%dx%d'%(w,h), expect=('=' if exp is None else '%dx%d'%(exp[0],exp[1])),
                     size_ok=size_ok, colors=colors, coverage=round(opaque/float(w*h),3), corner_ok=corner_ok))

print(json.dumps(rows, ensure_ascii=False))
