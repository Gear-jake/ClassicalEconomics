from PIL import Image, ImageDraw, ImageFilter
from pathlib import Path
import math, random

OUT = Path(__file__).resolve().parents[1] / 'GameResources' / 'ui' / 'panels'
S, K = 512, 3
W = S * K
random.seed(20261127)
img = Image.new('RGBA', (W, W), (0, 0, 0, 0))
d = ImageDraw.Draw(img, 'RGBA')

# 1) 外缘：更深的暗边 → 明显提亮，形成厚铜框
for inset, col in [(2, (8, 11, 9, 255)), (6, (38, 45, 35, 255)), (10, (74, 84, 64, 255)),
                   (14, (108, 118, 86, 255)), (18, (132, 142, 104, 255))]:
    d.rounded_rectangle([inset*K, inset*K, W-1-inset*K, W-1-inset*K], radius=max(4, (30-inset))*K//2, fill=col)

# 2) 内板：明显上亮下暗
pin = 34
plate = Image.new('RGBA', (W, W), (0,0,0,0))
pp = plate.load()
for y in range(W):
    ty = y / (W - 1)
    base = 88 - 56 * ty                # 88 → 32：上下对比拉大
    for x in range(0, W, 2):
        tx = x / (W - 1)
        k = -10 * abs(tx - 0.5)
        c = (int(max(0, base*0.84 + k*0.6)), int(max(0, base + k)), int(max(0, base*0.80 + k*0.4)), 255)
        for i in range(2):
            if x+i < W: pp[x+i, y] = c
mask = Image.new('L', (W, W), 0)
ImageDraw.Draw(mask).rounded_rectangle([pin*K, pin*K, W-1-pin*K, W-1-pin*K], radius=8*K, fill=255)
img.paste(plate, (0,0), mask)

d = ImageDraw.Draw(img, 'RGBA')
# 3) 石纹
for _ in range(11000):
    x = random.randrange(pin*K+4, W-pin*K-4); y = random.randrange(pin*K+4, W-pin*K-4)
    a = random.randint(8, 26)
    c = (226, 230, 205, a) if random.random() < 0.42 else (6, 9, 8, a+10)
    d.point((x, y), fill=c)

# 4) 上/左受光，下/右压暗（倒角）
band = 30*K
be = Image.new('RGBA', (W, W), (0,0,0,0)); bd = ImageDraw.Draw(be)
for i in range(band):
    a = int(120 * (1 - i/float(band)))
    bd.rectangle([pin*K+i, pin*K+i, W-1-pin*K-i, W-1-pin*K-i], outline=(255,255,238,a), width=1)
be = be.filter(ImageFilter.GaussianBlur(1.4*K)); img = Image.alpha_composite(img, be)
dk = Image.new('RGBA', (W, W), (0,0,0,0)); dd = ImageDraw.Draw(dk)
for i in range(band):
    a = int(150 * (1 - i/float(band)))
    dd.line([(pin*K+i, W-1-pin*K-i), (W-1-pin*K-i, W-1-pin*K-i)], fill=(0,0,0,a), width=1)
    dd.line([(W-1-pin*K-i, pin*K+i), (W-1-pin*K-i, W-1-pin*K-i)], fill=(0,0,0,a), width=1)
dk = dk.filter(ImageFilter.GaussianBlur(1.6*K)); img = Image.alpha_composite(img, dk)

# 5) 三层线框：亮金 / 暗缝 / 细金
d = ImageDraw.Draw(img, 'RGBA')
d.rounded_rectangle([8*K, 8*K, W-1-8*K, W-1-8*K], radius=18*K, outline=(238, 232, 186, 235), width=2*K)
d.rounded_rectangle([12*K, 12*K, W-1-12*K, W-1-12*K], radius=15*K, outline=(10, 13, 10, 245), width=3*K)
d.rounded_rectangle([17*K, 17*K, W-1-17*K, W-1-17*K], radius=12*K, outline=(206, 190, 128, 200), width=K)
d.rounded_rectangle([pin*K, pin*K, W-1-pin*K, W-1-pin*K], radius=8*K, outline=(6, 9, 7, 220), width=K)

# 6) 四角护角 + 铆钉
for sx, sy in [(1,1), (-1,1), (1,-1), (-1,-1)]:
    ox = (20 if sx > 0 else S-20) * K
    oy = (20 if sy > 0 else S-20) * K
    L = 30 * K
    d.line([(ox, oy), (ox + sx*L, oy)], fill=(255, 246, 198, 245), width=2*K)
    d.line([(ox, oy), (ox, oy + sy*L)], fill=(255, 246, 198, 245), width=2*K)
    d.line([(ox + sx*4*K, oy + sy*4*K), (ox + sx*(L-5*K), oy + sy*4*K)], fill=(12, 16, 12, 235), width=K)
def rivet(cx, cy, r):
    d.ellipse([cx-r, cy-r, cx+r, cy+r], fill=(14, 18, 14, 255), outline=(234, 224, 170, 250), width=max(1, K))
    d.ellipse([cx-r*0.5, cy-r*0.5, cx+r*0.5, cy+r*0.5], fill=(246, 236, 186, 255))
for cx, cy in [(24*K, 24*K), (W-24*K, 24*K), (24*K, W-24*K), (W-24*K, W-24*K)]:
    rivet(cx, cy, 6*K)

# 7) 晕影
vig = Image.new('RGBA', (W, W), (0,0,0,0)); vp = vig.load()
for y in range(0, W, 3):
    for x in range(0, W, 3):
        dx = (x - W/2)/(W/2); dy = (y - W/2)/(W/2)
        r = min(1.0, math.sqrt(dx*dx+dy*dy)/1.2)
        a = int(95 * (r ** 2.0))
        for j in range(3):
            for i in range(3):
                if x+i < W and y+j < W: vp[x+i, y+j] = (0,0,0,a)
vig = vig.filter(ImageFilter.GaussianBlur(2.6*K)); img = Image.alpha_composite(img, vig)

img = img.resize((S, S), Image.Resampling.LANCZOS)
img.save(OUT / 'kingdom_plate_v2.png', optimize=True)
print('PLATE2_OK', (OUT / 'kingdom_plate_v2.png').stat().st_size)
