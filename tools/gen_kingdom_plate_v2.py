from PIL import Image, ImageDraw, ImageFilter
from pathlib import Path
import math, random

OUT = Path(__file__).resolve().parents[1] / 'GameResources' / 'ui' / 'panels'
S, B, K = 512, 40, 3
W = S * K
random.seed(77)
img = Image.new('RGBA', (W, W), (0, 0, 0, 0))
d = ImageDraw.Draw(img, 'RGBA')

# 1) 外缘：由外到内四层，做出厚铜边
for inset, col in [(2, (16, 20, 17, 255)), (7, (52, 60, 48, 255)), (12, (86, 96, 74, 255)), (17, (120, 128, 96, 255))]:
    d.rounded_rectangle([inset*K, inset*K, W-1-inset*K, W-1-inset*K], radius=(26-inset)*K//2, fill=col)

# 2) 内板：上亮下暗 + 左右轻微渐变
pin = 30
plate = Image.new('RGBA', (W, W), (0,0,0,0))
pp = plate.load()
for y in range(W):
    for x in range(0, W, 4):
        ty = y / (W - 1); tx = x / (W - 1)
        base = 74 - 30*ty - 8*abs(tx-0.5)
        c = (int(base*0.86), int(base), int(base*0.84), 255)
        for k in range(4):
            if x+k < W: pp[x+k, y] = c
mask = Image.new('L', (W, W), 0)
ImageDraw.Draw(mask).rounded_rectangle([pin*K, pin*K, W-1-pin*K, W-1-pin*K], radius=8*K, fill=255)
img.paste(plate, (0,0), mask)

d = ImageDraw.Draw(img, 'RGBA')
# 3) 明显的石纹颗粒（可见但不脏）
for _ in range(9000):
    x = random.randrange(pin*K+4, W-pin*K-4); y = random.randrange(pin*K+4, W-pin*K-4)
    a = random.randint(6, 22)
    c = (210, 216, 190, a) if random.random() < 0.45 else (10, 14, 12, a+8)
    d.point((x, y), fill=c)
# 4) 斜向细纹
for i in range(-W, W, 26*K):
    d.line([(i, 0), (i+W, W)], fill=(200, 208, 182, 5), width=max(1, K//2))

# 5) 上/左受光，下/右压暗
be = Image.new('RGBA', (W, W), (0,0,0,0))
bd = ImageDraw.Draw(be)
band = 26*K
for i in range(band):
    a = int(90 * (1 - i/float(band)))
    bd.rectangle([pin*K+i, pin*K+i, W-1-pin*K-i, W-1-pin*K-i], outline=(255,255,235,a), width=1)
be = be.filter(ImageFilter.GaussianBlur(1.6*K))
img = Image.alpha_composite(img, be)
dk = Image.new('RGBA', (W, W), (0,0,0,0))
dd = ImageDraw.Draw(dk)
for i in range(band):
    a = int(110 * (1 - i/float(band)))
    dd.line([(pin*K+i, W-1-pin*K-i), (W-1-pin*K-i, W-1-pin*K-i)], fill=(0,0,0,a), width=1)
    dd.line([(W-1-pin*K-i, pin*K+i), (W-1-pin*K-i, W-1-pin*K-i)], fill=(0,0,0,a), width=1)
dk = dk.filter(ImageFilter.GaussianBlur(1.8*K))
img = Image.alpha_composite(img, dk)

# 6) 双线框（金 + 暗），再加一条内暗缝
d = ImageDraw.Draw(img, 'RGBA')
d.rounded_rectangle([9*K, 9*K, W-1-9*K, W-1-9*K], radius=18*K, outline=(196, 200, 160, 210), width=2*K)
d.rounded_rectangle([13*K, 13*K, W-1-13*K, W-1-13*K], radius=15*K, outline=(18, 22, 18, 235), width=2*K)
d.rounded_rectangle([17*K, 17*K, W-1-17*K, W-1-17*K], radius=12*K, outline=(150, 158, 120, 170), width=K)
d.rounded_rectangle([pin*K, pin*K, W-1-pin*K, W-1-pin*K], radius=8*K, outline=(8, 12, 10, 200), width=K)

# 7) 四角护角 + 铆钉（固定在 9-slice 角内）
def bracket(sx, sy):
    ox = (18 if sx > 0 else S-18) * K
    oy = (18 if sy > 0 else S-18) * K
    L = 26 * K
    d.line([(ox, oy), (ox + sx*L, oy)], fill=(226, 224, 176, 230), width=2*K)
    d.line([(ox, oy), (ox, oy + sy*L)], fill=(226, 224, 176, 230), width=2*K)
    d.line([(ox + sx*3*K, oy + sy*3*K), (ox + sx*(L-4*K), oy + sy*3*K)], fill=(20, 24, 20, 220), width=K)
for sx, sy in [(1,1), (-1,1), (1,-1), (-1,-1)]:
    bracket(sx, sy)
def rivet(cx, cy, r):
    d.ellipse([cx-r, cy-r, cx+r, cy+r], fill=(22, 26, 22, 255), outline=(206, 202, 158, 240), width=max(1, K//2))
    d.ellipse([cx-r*0.5, cy-r*0.5, cx+r*0.5, cy+r*0.5], fill=(228, 220, 170, 255))
    d.arc([cx-r, cy-r, cx+r, cy+r], 195, 345, fill=(255, 252, 214, 200), width=max(1, K//2))
for cx, cy in [(22*K, 22*K), (W-22*K, 22*K), (22*K, W-22*K), (W-22*K, W-22*K)]:
    rivet(cx, cy, 6*K)

# 8) 晕影：四角压暗，中心略提亮
vig = Image.new('RGBA', (W, W), (0,0,0,0))
vp = vig.load()
for y in range(0, W, 3):
    for x in range(0, W, 3):
        dx = (x - W/2) / (W/2); dy = (y - W/2) / (W/2)
        r = min(1.0, math.sqrt(dx*dx + dy*dy) / 1.25)
        a = int(70 * (r ** 2.2))
        for j in range(3):
            for i in range(3):
                if x+i < W and y+j < W: vp[x+i, y+j] = (0, 0, 0, a)
vig = vig.filter(ImageFilter.GaussianBlur(3*K))
img = Image.alpha_composite(img, vig)

img = img.resize((S, S), Image.Resampling.LANCZOS)
img.save(OUT / 'kingdom_plate_v2.png', optimize=True)
print('PLATE_OK', (OUT / 'kingdom_plate_v2.png').stat().st_size, S, 'border', B)
