from PIL import Image, ImageDraw
from pathlib import Path
import math
OUT = Path(__file__).resolve().parents[1] / 'GameResources' / 'ui' / 'panels'
S = 64
im = Image.new('RGBA', (S, S), (0, 0, 0, 0))
d = ImageDraw.Draw(im, 'RGBA')
DARK, BRONZE, GOLD, LIGHT, CORE = (38, 29, 18, 255), (140, 102, 54, 255), (212, 174, 102, 255), (240, 218, 172, 255), (28, 50, 56, 255)
cx = cy = 31
d.ellipse([cx-13, cy-13, cx+13, cy+13], fill=DARK)
d.ellipse([cx-12, cy-12, cx+12, cy+12], outline=BRONZE, width=2)
d.ellipse([cx-9, cy-9, cx+9, cy+9], outline=GOLD, width=1)
d.ellipse([cx-8, cy-8, cx+8, cy+8], fill=CORE, outline=(72, 110, 108, 255), width=1)
# eight-point star: fully symmetric, reads the same in every corner
for i in range(8):
    a = math.radians(i * 45)
    x1, y1 = cx + math.cos(a) * 3.0, cy + math.sin(a) * 3.0
    x2, y2 = cx + math.cos(a) * 7.2, cy + math.sin(a) * 7.2
    d.line([(x1, y1), (x2, y2)], fill=GOLD, width=1)
    px, py2 = -math.sin(a), math.cos(a)
    d.polygon([(x2 + px*1.2, y2 + py2*1.2), (cx + math.cos(a)*8.6, cy + math.sin(a)*8.6), (x2 - px*1.2, y2 - py2*1.2)], fill=LIGHT)
d.ellipse([cx-2, cy-2, cx+2, cy+2], fill=GOLD)
d.ellipse([cx-1, cy-1, cx+1, cy+1], fill=LIGHT)
im.save(OUT / 'kingdom_corner_sprig.png', optimize=True)
im.resize((256, 256), Image.Resampling.NEAREST).save(OUT.parent.parent.parent / 'backups' / 'corner_rosette_4x.png')
print('ok', (OUT / 'kingdom_corner_sprig.png').stat().st_size)
