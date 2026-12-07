import sys
from PIL import Image, ImageDraw, ImageFont
src, dst = sys.argv[1], sys.argv[2]
im = Image.open(src).convert('RGB')
d = ImageDraw.Draw(im)
try:
    f = ImageFont.truetype('arial.ttf', 18)
except Exception:
    f = ImageFont.load_default()
W,H = im.size
for x in range(0, W, 100):
    c = (255,80,80) if x % 500 == 0 else (0,200,255)
    d.line([(x,0),(x,H)], fill=c, width=1)
    if x % 200 == 0:
        d.text((x+2, 2), str(x), fill=(255,255,0), font=f)
for y in range(0, H, 100):
    c = (255,80,80) if y % 500 == 0 else (0,200,255)
    d.line([(0,y),(W,y)], fill=c, width=1)
    if y % 200 == 0:
        d.text((2, y+1), str(y), fill=(255,255,0), font=f)
im.save(dst)
print('ok', W, H)