from PIL import Image, ImageDraw
from pathlib import Path
import math, random

W, H, SCALE = 384, 256, 2
BORDER = 24
SW, SH = W * SCALE, H * SCALE
random.seed(20261123)

def s(v): return int(round(v * SCALE))
def octagon(inset=0, cut=18):
    x0, y0, x1, y1 = inset, inset, W - 1 - inset, H - 1 - inset
    c = max(2, cut - inset // 2)
    return [(x0+c,y0),(x1-c,y0),(x1,y0+c),(x1,y1-c),(x1-c,y1),(x0+c,y1),(x0,y1-c),(x0,y0+c)]
def spoly(points): return [(s(x),s(y)) for x,y in points]

im = Image.new('RGBA', (SW, SH), (0,0,0,0))
d = ImageDraw.Draw(im, 'RGBA')
# Eight-sided tablet silhouette with a dark cut edge and multiple bronze bevels.
d.polygon(spoly(octagon(1,20)), fill=(12,18,20,255))
d.polygon(spoly(octagon(3,20)), fill=(53,39,25,255))
d.polygon(spoly(octagon(5,20)), fill=(139,98,47,255))
d.polygon(spoly(octagon(7,19)), fill=(205,158,81,255))
d.polygon(spoly(octagon(9,18)), fill=(82,61,36,255))
d.polygon(spoly(octagon(12,17)), fill=(23,39,44,255))

# Original ink-stone face: quiet blue-green strata, low contrast for text readability.
inner = Image.new('RGBA', (SW, SH), (0,0,0,0))
px = inner.load()
for yy in range(s(BORDER), SH-s(BORDER)):
    for xx in range(s(BORDER), SW-s(BORDER)):
        u, v = xx/float(SW-1), yy/float(SH-1)
        glow = max(0.0, 1.0 - math.sqrt(((u-0.48)*1.25)**2 + ((v-0.32)*1.15)**2))
        grain = random.randint(-2,2)
        px[xx,yy] = (16+int(8*glow)+grain, 34+int(12*glow)+grain, 41+int(13*glow)+grain, 255)
mask = Image.new('L',(SW,SH),0)
ImageDraw.Draw(mask).polygon(spoly(octagon(BORDER-2,7)),fill=255)
im.alpha_composite(Image.composite(inner,Image.new('RGBA',(SW,SH),(0,0,0,0)),mask))
d=ImageDraw.Draw(im,'RGBA')

# Beveled inside lip and hairline engraving.
d.polygon(spoly(octagon(13,17)), outline=(54,84,82,255), width=s(1))
d.polygon(spoly(octagon(15,15)), outline=(11,23,27,230), width=s(1))
d.polygon(spoly(octagon(18,12)), outline=(39,65,70,230), width=s(1))
# Subtle stone grain and a few mineral veins; they disappear behind content rather than compete with it.
for _ in range(520):
    x=random.randrange(s(BORDER+5),s(W-BORDER-5)); y=random.randrange(s(BORDER+5),s(H-BORDER-5))
    if random.random()<0.42:
        c=random.choice([(121,153,145,12),(180,157,109,10),(89,129,132,14)])
        d.point((x,y),fill=c)
veins=[[(48,73),(82,65),(111,72),(142,66),(174,75)],[(217,181),(246,172),(274,178),(309,168),(337,173)],[(65,205),(91,194),(117,200),(143,191)]]
for pts in veins:
    d.line(spoly(pts),fill=(105,155,150,20),width=s(1),joint='curve')

# Fluted side pilasters: vertical strokes remain crisp under 9-slice height stretch.
for x in (7,10,13,16,W-17,W-14,W-11,W-8):
    col=(224,190,119,155) if x in (10,W-11) else (76,57,34,210)
    d.line((s(x),s(34),s(x),s(H-34)),fill=col,width=s(1))
# Fine upper/lower rails; no centered crest that would stretch with the 9-slice middle.
for y,col in ((6,(29,24,19,255)),(8,(230,196,124,220)),(10,(92,66,36,255)),(14,(46,38,27,255)),(H-15,(45,36,25,255)),(H-11,(217,180,106,190))):
    d.line((s(32),s(y),s(W-33),s(y)),fill=col,width=s(1))

# Bespoke corner medallions: an eight-point coin and three olive leaves, contained in the fixed corners.
def leaf(cx,cy,dx,dy,length=4.2,width=1.7):
    norm=max(0.01,math.sqrt(dx*dx+dy*dy)); ux,uy=dx/norm,dy/norm; px_,py_=-uy,ux
    tip=(cx+ux*length,cy+uy*length); base=(cx-ux*length*0.25,cy-uy*length*0.25)
    pts=[(base[0]+px_*width,base[1]+py_*width),tip,(base[0]-px_*width,base[1]-py_*width)]
    d.polygon(spoly(pts),fill=(204,166,96,235))
def medallion(cx,cy,sx,sy):
    d.ellipse((s(cx-7),s(cy-7),s(cx+7),s(cy+7)),fill=(20,34,36,255),outline=(225,190,116,255),width=s(1))
    d.ellipse((s(cx-4),s(cy-4),s(cx+4),s(cy+4)),fill=(95,70,38,255),outline=(239,212,154,255),width=s(1))
    d.polygon(spoly([(cx,cy-3),(cx+3,cy),(cx,cy+3),(cx-3,cy)]),fill=(33,58,59,255),outline=(211,174,102,230))
    # short olive sprig branching toward the interior of the panel
    bx,by=cx+sx*7,cy+sy*7; ex,ey=cx+sx*11,cy+sy*11
    d.line((s(bx),s(by),s(ex),s(ey)),fill=(211,174,102,225),width=s(1))
    leaf(cx+sx*7,cy+sy*7,sx,-sy)
    leaf(cx+sx*9,cy+sy*9,-sx,sy)
for cx,cy,sx,sy in [(12,12,1,1),(W-13,12,-1,1),(12,H-13,1,-1),(W-13,H-13,-1,-1)]:
    medallion(cx,cy,sx,sy)

# A final narrow highlight follows the tablet's octagonal silhouette.
d.polygon(spoly(octagon(5,20)),outline=(240,210,148,135),width=s(1))
# Supersample-down for clean edges while retaining sharp pixel-art-like engraving.
im=im.resize((W,H),Image.Resampling.LANCZOS)
out=Path(__file__).resolve().parents[1]/'GameResources'/'ui'/'panels'/'kingdom_classical_frame.png'
out.parent.mkdir(parents=True,exist_ok=True)
im.save(out,optimize=True)
print(f'FRAME_OK: {out} {W}x{H} border={BORDER}px unique classical tablet')
