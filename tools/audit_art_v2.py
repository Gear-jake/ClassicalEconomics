# -*- coding: utf-8 -*-
from PIL import Image
from pathlib import Path
import json

ROOT = Path(__file__).resolve().parents[1]
IN = ROOT / 'art_incoming'
OUT = ROOT / 'docs' / 'mockups'
OUT.mkdir(parents=True, exist_ok=True)

PANELS = {  # rel: (w,h,border,allow_colors)
 'ui/panels/kingdom_plate_v2.png': (512,512,40,64),
 'ui/panels/panel_9slice.png': (256,256,16,64),
 'ui/panels/paper_9slice.png': (512,512,16,24),
 'ui/panels/paper_button_9slice.png': (256,96,16,32),
 'ui/panels/button_9slice.png': (192,64,16,32),
 'ui/panels/tab_on.png': (128,48,16,40),
 'ui/panels/tab_off.png': (128,48,16,40),
}
ICONS = {  # rel: (w,h,allow_colors)
 'art/placeholders/cargo_beer_64.png': (64,64,10),
 'art/placeholders/cargo_pottery_64.png': (64,64,10),
 'art/placeholders/cargo_ironware_64.png': (64,64,10),
 'art/placeholders/cargo_textile_64.png': (64,64,10),
 'art/placeholders/cargo_honey_64.png': (64,64,10),
 'art/placeholders/cargo_herbs_64.png': (64,64,10),
 'art/placeholders/cargo_fur_64.png': (64,64,10),
 'art/placeholders/cargo_spice_64.png': (64,64,10),
 'art/placeholders/cargo_generic_64.png': (64,64,10),
 'art/placeholders/panel_emblem_128.png': (128,128,14),
 'art/placeholders/portrait_frame_72.png': (72,72,14),
 'art/placeholders/route_marker_48.png': (48,48,10),
 'art/placeholders/caravan_badge_32.png': (32,32,10),
 'art/placeholders/minimap_dot_8.png': (8,8,6),
 'art/placeholders/stamp_cargo_96.png': (96,96,10),
 'art/placeholders/nav_overview_32.png': (32,32,10),
 'art/placeholders/nav_econ_32.png': (32,32,10),
 'art/placeholders/nav_city_32.png': (32,32,10),
 'art/placeholders/nav_pop_32.png': (32,32,10),
 'art/placeholders/nav_policy_32.png': (32,32,10),
 'art/placeholders/nav_military_32.png': (32,32,10),
 'art/placeholders/nav_diplo_32.png': (32,32,10),
 'art/placeholders/section_caravan_24.png': (24,24,10),
 'art/placeholders/section_market_24.png': (24,24,10),
 'art/placeholders/section_treasury_24.png': (24,24,10),
 'art/placeholders/section_specialty_24.png': (24,24,10),
 'art/placeholders/section_route_24.png': (24,24,10),
 'art/placeholders/section_cargo_24.png': (24,24,10),
 'art/placeholders/iconEraFlourish.png': (32,32,10),
 'art/placeholders/iconEraGolden.png': (32,32,10),
 'art/placeholders/iconEraRevival.png': (32,32,10),
 'art/placeholders/iconEraCollapse.png': (32,32,10),
 'art/placeholders/iconIncite.png': (32,32,10),
 'art/placeholders/iconSuppress.png': (32,32,10),
 'ui/panels/icon_badge.png': (64,64,10),
 'ui/panels/kingdom_corner_sprig.png': (64,64,10),
}

def edge_uniform(im, border, edge, tol=2):
    """middle part of an edge should be uniform (so stretching leaves no seam)"""
    w,h = im.size
    px = im.load()
    if edge == 'top':
        cols = [px[x, border//2] for x in range(border, w-border)]
    elif edge == 'bottom':
        cols = [px[x, h-1-border//2] for x in range(border, w-border)]
    elif edge == 'left':
        cols = [px[border//2, y] for y in range(border, h-border)]
    else:
        cols = [px[w-1-border//2, y] for y in range(border, h-border)]
    if not cols: return 1.0
    base = cols[len(cols)//2]
    diff = sum(1 for c in cols if max(abs(c[i]-base[i]) for i in range(4)) > tol)
    return 1.0 - diff/len(cols)

def center_flat(im, border):
    w,h = im.size
    cx0, cy0, cx1, cy1 = border, border, w-border, h-border
    if cx1-cx0 < 4 or cy1-cy0 < 4: return 1.0
    crop = im.crop((cx0,cy0,cx1,cy1))
    colors = crop.getcolors(maxcolors=100000) or []
    if not colors: return 1.0
    total = sum(c for c,_ in colors)
    top = max(c for c,_ in colors)
    return top/total

rows = []
for rel,(ew,eh,border,allow) in PANELS.items():
    p = IN/rel
    if not p.exists():
        rows.append(dict(file=rel, status='MISSING')); continue
    im = Image.open(p).convert('RGBA')
    w,h = im.size
    colors = len({c for c in im.getdata() if c[3]>8})
    edges = [edge_uniform(im,border,e) for e in ('top','bottom','left','right')]
    flat = center_flat(im,border)
    ok = (w==ew and h==eh) and colors<=allow and min(edges)>=0.98 and flat>=0.55
    rows.append(dict(file=rel, kind='panel', size='%dx%d'%(w,h), expect='%dx%d'%(ew,eh),
                     size_ok=(w==ew and h==eh), colors=colors, allow=allow,
                     edge_min=round(min(edges),3), center_dominant=round(flat,3), pass_=ok))

for rel,(ew,eh,allow) in ICONS.items():
    p = IN/rel
    if not p.exists():
        rows.append(dict(file=rel, status='MISSING')); continue
    im = Image.open(p).convert('RGBA')
    w,h = im.size
    px = list(im.getdata())
    opaque = [c for c in px if c[3]>8]
    colors = len(set(opaque))
    cov = len(opaque)/float(w*h)
    # icon must have transparent margin: border ring should be (almost) fully transparent
    ring = 0; total_ring = 0
    for x in range(w):
        for y in (0, h-1):
            total_ring += 1
            if im.getpixel((x,y))[3] <= 8: ring += 1
    for y in range(h):
        for x in (0, w-1):
            total_ring += 1
            if im.getpixel((x,y))[3] <= 8: ring += 1
    margin = ring/float(max(1,total_ring))
    ok = (w==ew and h==eh) and colors<=allow and 0.05 <= cov <= 0.95 and margin >= 0.5
    rows.append(dict(file=rel, kind='icon', size='%dx%d'%(w,h), expect='%dx%d'%(ew,eh),
                     size_ok=(w==ew and h==eh), colors=colors, allow=allow,
                     coverage=round(cov,3), margin=round(margin,3), pass_=ok))

# contact sheets
icons = [(rel, IN/rel) for rel in ICONS if (IN/rel).exists()]
cw, ch = 96, 96
cols = 8
rowsn = (len(icons)+cols-1)//cols
sheet = Image.new('RGBA', (cols*cw, rowsn*ch), (26,30,28,255))
for i,(rel,p) in enumerate(icons):
    im = Image.open(p).convert('RGBA')
    scale = max(1, min(cw//max(1,im.width), ch//max(1,im.height)))
    im2 = im.resize((im.width*scale, im.height*scale), Image.NEAREST)
    x = (i%cols)*cw + (cw-im2.width)//2
    y = (i//cols)*ch + (ch-im2.height)//2
    sheet.alpha_composite(im2, (x,y))
sheet.save(OUT/'incoming_icons_sheet.png')

panels = [(rel, IN/rel) for rel in PANELS if (IN/rel).exists()]
pw = 420
ph = 300
psheet = Image.new('RGBA', (pw*2, ph*4), (26,30,28,255))
for i,(rel,p) in enumerate(panels):
    im = Image.open(p).convert('RGBA')
    im2 = im.copy()
    im2.thumbnail((pw-16, ph-16), Image.NEAREST)
    x = (i%2)*pw + (pw-im2.width)//2
    y = (i//2)*ph + (ph-im2.height)//2
    psheet.alpha_composite(im2, (x,y))
psheet.save(OUT/'incoming_panels_sheet.png')

print(json.dumps(dict(rows=rows, icons=len(icons), panels=len(panels)), ensure_ascii=False))
