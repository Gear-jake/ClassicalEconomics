from PIL import Image, ImageDraw
from pathlib import Path
OUT = Path(__file__).resolve().parents[1] / 'GameResources' / 'ui' / 'panels'
W, H = 32, 128
im = Image.new('RGBA', (W, H), (0, 0, 0, 255))
d = ImageDraw.Draw(im, 'RGBA')
for y in range(H):
    t = y / float(H - 1)
    d.line([(0, y), (W, y)], fill=(int(34 - 12 * t), int(60 - 18 * t), int(68 - 18 * t), 255))
for i in range(18):
    a = int(26 * (1 - i / 18.0))
    d.line([(0, i), (W, i)], fill=(150, 196, 190, a))
for y in (int(H * 0.34), int(H * 0.68)):
    d.line([(0, y), (W, y)], fill=(150, 190, 184, 10))
im.save(OUT / 'kingdom_panel_plate.png', optimize=True)
print('plate', (OUT / 'kingdom_panel_plate.png').stat().st_size)
