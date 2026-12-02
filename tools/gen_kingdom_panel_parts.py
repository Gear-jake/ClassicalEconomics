from PIL import Image, ImageDraw
from pathlib import Path
import math, random
OUT = Path(__file__).resolve().parents[1] / 'GameResources' / 'ui' / 'panels'
OUT.mkdir(parents=True, exist_ok=True)
random.seed(20261124)

# ---------- 1. reading plate: quiet vertical gradient with a soft top glow ----------
W, H = 64, 256
plate = Image.new('RGBA', (W, H), (16, 33, 40, 255))
d = ImageDraw.Draw(plate, 'RGBA')
for y in range(H):
    t = y / float(H - 1)
    r = int(24 - 9 * t); g = int(46 - 14 * t); b = int(54 - 14 * t)
    d.line([(0, y), (W, y)], fill=(r, g, b, 255))
for cx, cy, rad, alpha in ((W * 0.5, H * 0.22, 46, 16), (W * 0.5, H * 0.5, 70, 8)):
    glow = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    gd = ImageDraw.Draw(glow)
    for i in range(rad, 0, -2):
        a = int(alpha * (1 - i / float(rad)))
        gd.ellipse([cx - i, cy - i * 0.55, cx + i, cy + i * 0.55], fill=(96, 148, 148, a))
    plate = Image.alpha_composite(plate, glow)
d = ImageDraw.Draw(plate, 'RGBA')
for _ in range(420):
    x = random.randrange(W); y = random.randrange(H)
    if random.random() < 0.35:
        d.point((x, y), fill=(150, 176, 168, random.randint(4, 12)))
plate.save(OUT / 'kingdom_panel_plate.png', optimize=True)

# ---------- 2. corner medallion: bronze ring, diamond core, two olive leaves ----------
S, K = 64, 4
corner = Image.new('RGBA', (S * K, S * K), (0, 0, 0, 0))
cd = ImageDraw.Draw(corner, 'RGBA')
def k(*pts): return [(p[0] * K, p[1] * K) for p in pts]
cx = cy = 18.0
for radius, col, width in ((11.5, (32, 24, 16, 255), 3), (11.0, (144, 104, 54, 255), 2), (9.2, (222, 188, 118, 235), 1)):
    cd.ellipse([(cx - radius) * K, (cy - radius) * K, (cx + radius) * K, (cy + radius) * K], outline=col, width=width * K // 2)
cd.ellipse([(cx - 6.2) * K, (cy - 6.2) * K, (cx + 6.2) * K, (cy + 6.2) * K], fill=(26, 45, 50, 255), outline=(196, 158, 92, 255), width=K // 2 or 1)
cd.polygon(k((cx, cy - 4.4), (cx + 4.4, cy), (cx, cy + 4.4), (cx - 4.4, cy)), fill=(214, 176, 104, 255))
cd.polygon(k((cx, cy - 2.4), (cx + 2.4, cy), (cx, cy + 2.4), (cx - 2.4, cy)), fill=(38, 66, 62, 255))
def leafv(bx, by, tx, ty, half):
    nx, ny = tx - bx, ty - by
    ln = max(0.01, math.hypot(nx, ny)); ux, uy = nx / ln, ny / ln
    px, py = -uy, ux
    cd.polygon(k((bx + px * half, by + py * half), (tx, ty), (bx - px * half, by - py * half)), fill=(206, 168, 96, 240))
cd.line(k((cx + 8, cy + 8), (cx + 26, cy + 26)), fill=(178, 140, 76, 220), width=K // 2 or 1)
leafv(cx + 13, cy + 13, cx + 24, cy + 16, 3.0)
leafv(cx + 16, cy + 16, cx + 18, cy + 27, 3.0)
leafv(cx + 21, cy + 21, cx + 33, cy + 24, 2.4)
corner = corner.resize((S, S), Image.Resampling.LANCZOS)
corner.save(OUT / 'kingdom_corner_sprig.png', optimize=True)

for name in ('kingdom_panel_plate.png', 'kingdom_corner_sprig.png'):
    print(name, (OUT / name).stat().st_size, 'bytes')
