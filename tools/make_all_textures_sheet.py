# -*- coding: utf-8 -*-
from PIL import Image, ImageDraw, ImageFont
from pathlib import Path
import os

ROOT = Path(__file__).resolve().parents[1]
GR = ROOT / 'GameResources'
OUT = ROOT / 'docs' / 'mockups'

def font(sz):
    for p in ('C:/Windows/Fonts/msyh.ttc','C:/Windows/Fonts/simhei.ttf'):
        if os.path.exists(p):
            try: return ImageFont.truetype(p, sz)
            except Exception: pass
    return ImageFont.load_default()

groups = [
 ('面板 · 九宫与纸底', sorted((GR/'ui'/'panels').glob('*.png'))),
 ('图标 · 时代与倾向', sorted((GR/'ui'/'Icons').glob('*.png'))),
 ('单位 · 商队（8 方向）', sorted((GR/'art'/'units'/'ce_caravan').glob('*.png'))),
 ('单位 · 商船（8 方向）', sorted((GR/'art'/'units'/'ce_ship').glob('*.png'))),
 ('图标 · 导航/分节/货物/徽记', sorted((GR/'art'/'placeholders').glob('*.png'))),
]
CELL_W, CELL_H, PAD, PER_ROW, TITLE_H = 200, 190, 18, 6, 36
total_h = 20
for t, fs in groups:
    if fs: total_h += TITLE_H + ((len(fs)+PER_ROW-1)//PER_ROW)*CELL_H + 16
W = PER_ROW*CELL_W + PAD*2
sheet = Image.new('RGBA', (W, total_h), (24,28,26,255))
d = ImageDraw.Draw(sheet, 'RGBA')

y = 18
for title, files in groups:
    if not files: continue
    d.text((PAD, y), '%s  (%d 张)' % (title, len(files)), font=font(17), fill=(226,196,130,255))
    y += TITLE_H
    for i, p in enumerate(files):
        cx = PAD + (i % PER_ROW)*CELL_W
        cy = y + (i // PER_ROW)*CELL_H
        d.rounded_rectangle([cx+4, cy+4, cx+CELL_W-4, cy+CELL_H-30], radius=4,
                            fill=(34,40,36,255), outline=(88,98,84,255), width=1)
        try:
            im = Image.open(p).convert('RGBA')
        except Exception:
            continue
        box_w, box_h = CELL_W-30, CELL_H-62
        ratio = min(box_w/float(im.width), box_h/float(im.height), 6.0)
        nw, nh = max(1,int(im.width*ratio)), max(1,int(im.height*ratio))
        im2 = im.resize((nw, nh), Image.NEAREST)
        sheet.alpha_composite(im2, (cx + (CELL_W-nw)//2, cy + 6 + (box_h-nh)//2))
        name = p.stem
        f11, f10 = font(11), font(10)
        tw = d.textlength(name, font=f11)
        d.text((cx + (CELL_W-tw)/2, cy + CELL_H - 44), name, font=f11, fill=(202,210,194,255))
        sz = '%dx%d' % (im.width, im.height)
        d.text((cx + (CELL_W-d.textlength(sz, font=f10))/2, cy + CELL_H - 28), sz, font=f10, fill=(138,148,134,255))
    y += ((len(files)+PER_ROW-1)//PER_ROW)*CELL_H + 16

sheet.save(OUT/'all_textures_sheet.png')
print('OK', sheet.size)
