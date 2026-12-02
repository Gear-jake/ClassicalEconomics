# -*- coding: utf-8 -*-
from PIL import Image, ImageDraw, ImageFilter
from pathlib import Path
import math, random
ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / 'docs' / 'mockups'
W, H = 1024, 640
random.seed(3)

# 造一块"国土"形状：几个圆 + 海岸噪声
def owned(tx, ty):
    cx, cy = 60, 40
    d1 = math.hypot(tx-22, ty-18) < 16
    d2 = math.hypot(tx-40, ty-26) < 14
    d3 = math.hypot(tx-55, ty-16) < 11
    d4 = (abs(tx-38) < 4 and ty < 40)
    return d1 or d2 or d3 or d4

minX, maxX, minY, maxY = 0, 78, 0, 56
def render(ss, smooth_border):
    w2, h2 = W, H
    fx = (w2-1)/(maxX-minX+1); fy = (h2-1)/(maxY-minY+1)
    cellW = max(1, int(round(fx))); cellH = max(1, int(round(fy)))
    own = Image.new('L', (w2, h2), 0)
    d = ImageDraw.Draw(own)
    for ty in range(minY, maxY+1):
        for tx in range(minX, maxX+1):
            if not owned(tx, ty): continue
            px = int((tx-minX)*fx); py = int((ty-minY)*fy)
            d.rectangle([px, py, px+cellW-1, py+cellH-1], fill=255)
    if ss > 1:
        own = own.resize((w2//ss, h2//ss), Image.BOX).resize((w2, h2), Image.BILINEAR)
    # 地形底
    base = Image.new('RGBA', (w2,h2), (20,38,46,255))
    bd = ImageDraw.Draw(base)
    for _ in range(600):
        x = random.randrange(w2); y = random.randrange(h2)
        c = (34+random.randrange(0,26), 52+random.randrange(0,26), 48+random.randrange(0,20), 255)
        bd.point((x,y), fill=c)
    col = Image.new('RGBA', (w2,h2), (198,158,92,255))
    base = Image.composite(col, base, own)
    if smooth_border:
        edge = own.filter(ImageFilter.GaussianBlur(1.2))
        ink = Image.new('RGBA',(w2,h2),(10,18,22,255))
        m = edge.point(lambda v: 255 if 60 < v < 200 else 0)
        base = Image.composite(ink, base, m)
    return base

a = render(1, False)
b = render(4, True)
d = ImageDraw.Draw(b)
d.text((16,12), '新：4× 超采样 + 过渡带描边（平滑边界）', fill=(240,232,196,255))
d2 = ImageDraw.Draw(a)
d2.text((16,12), '旧：逐格填充（方块台阶）', fill=(240,232,196,255))
out = Image.new('RGBA', (W, H*2+8), (16,20,18,255))
out.paste(a, (0,0)); out.paste(b, (0,H+8))
out.save(OUT/'territory_smooth_compare.png')
print('OK')
