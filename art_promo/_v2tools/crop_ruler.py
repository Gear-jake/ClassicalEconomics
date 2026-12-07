import sys
from PIL import Image, ImageDraw, ImageFont
src,dst,x0,y0,x1,y1,scale = sys.argv[1],sys.argv[2],int(sys.argv[3]),int(sys.argv[4]),int(sys.argv[5]),int(sys.argv[6]),float(sys.argv[7])
im = Image.open(src).convert('RGB').crop((x0,y0,x1,y1))
w,h = im.size
im = im.resize((int(w*scale), int(h*scale)), Image.NEAREST)
d = ImageDraw.Draw(im)
f = ImageFont.load_default()
for y in range(y0, y1, 10):
    yy = (y-y0)*scale
    d.line([(0,yy),(im.size[0],yy)], fill=(0,255,255) if y%50 else (255,0,0), width=1)
    if y % 20 == 0:
        d.text((1, yy+1), str(y), fill=(255,255,0), font=f)
im.save(dst)
print('ok', im.size)