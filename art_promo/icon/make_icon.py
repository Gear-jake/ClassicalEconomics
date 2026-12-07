"""Classical Economics (WorldBox) mod icon generator.

Pixel-art master drawn natively at 128x128 (1px grid). 256 / 512 are integer
nearest upscales so every size carries the identical design.

Design: gold balance scale with round coins heaped in both pans, a cinched
coin sack on a stepped plinth, deep indigo -> ink radial backdrop with Bayer
dithering, and a 6px gold bevel frame. Bleed build puts gold flush to the
canvas edge for workshop square crops.
"""
import math
import os
from PIL import Image, ImageDraw, ImageFilter, ImageChops

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
S = 128
AX = 64
FRAME = 6

BAYER = [[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]


def bayer(x, y):
    return BAYER[y & 3][x & 3] / 16.0


def pick(ramp, t, x, y):
    if t <= 0.0:
        return ramp[0]
    if t >= 1.0:
        return ramp[-1]
    v = t * (len(ramp) - 1)
    i = int(v)
    f = v - i
    if f <= 0.38:
        return ramp[i]
    if f >= 0.62:
        return ramp[min(i + 1, len(ramp) - 1)]
    if (f - 0.38) / 0.24 > bayer(x, y):
        i += 1
    return ramp[min(i, len(ramp) - 1)]


# ---------------------------------------------------------------- background
BG = [(58, 70, 130), (47, 57, 112), (37, 46, 94), (28, 36, 76),
      (20, 26, 58), (14, 18, 40), (9, 11, 25), (5, 6, 13)]

img = Image.new("RGB", (S, S), (6, 7, 14))
pix = img.load()
CX, CY, RAD = 63.5, 64.0, 92.0
for y in range(S):
    for x in range(S):
        dx = x - CX
        dy = (y - CY) * 1.04
        t = min(1.0, math.hypot(dx, dy) / RAD) ** 0.92
        pix[x, y] = pick(BG, t, x, y)

# -------------------------------------------------------------------- frame
FR = {
    0: [(14, 9, 4), (14, 9, 4), (14, 9, 4)],
    1: [(255, 233, 168), (232, 176, 60), (122, 78, 24)],
    2: [(240, 192, 82), (215, 154, 48), (107, 68, 16)],
    3: [(200, 137, 42), (168, 113, 28), (90, 58, 18)],
    4: [(138, 90, 22), (110, 72, 18), (74, 48, 16)],
    5: [(26, 16, 8), (26, 16, 8), (26, 16, 8)],
}
BLEED = {
    0: [(255, 236, 176), (250, 214, 124), (214, 152, 48)],
    1: [(255, 233, 168), (232, 176, 60), (122, 78, 24)],
    2: [(240, 192, 82), (196, 136, 38), (96, 62, 16)],
    3: [(196, 134, 40), (150, 100, 26), (80, 52, 16)],
    4: [(120, 78, 20), (98, 64, 16), (66, 44, 14)],
    5: [(26, 16, 8), (26, 16, 8), (26, 16, 8)],
}


def draw_frame(table):
    for y in range(S):
        for x in range(S):
            r = min(x, y, S - 1 - x, S - 1 - y)
            if r > FRAME - 1:
                continue
            lit = (1 if y == r else 0) + (1 if x == r else 0)
            drk = (1 if y == S - 1 - r else 0) + (1 if x == S - 1 - r else 0)
            k = 0 if lit > drk else (2 if drk > lit else 1)
            pix[x, y] = table[r][k]


draw_frame(FR)

# ----------------------------------------------------------------- subject
G0 = (88, 54, 16, 255)
G1 = (124, 80, 24, 255)
G2 = (166, 106, 34, 255)
G3 = (206, 140, 46, 255)
G4 = (238, 180, 68, 255)
G5 = (255, 216, 124, 255)
G6 = (255, 244, 204, 255)

sub = Image.new("RGBA", (S, S), (0, 0, 0, 0))
d = ImageDraw.Draw(sub)


def put(x, y, c):
    sub.putpixel((x, y), c)


def coin(cx, cy, r=5.5):
    for dy in range(-6, 7):
        hw = int(round(math.sqrt(max(0.0, r * r - dy * dy))))
        for dx in range(-hw, hw + 1):
            d2 = dx * dx + dy * dy
            if d2 > (r - 0.85) ** 2:
                c = G2
            elif dx + dy <= -3:
                c = G5
            elif dx + dy >= 4:
                c = G1
            else:
                c = G4
            put(cx + dx, cy + dy, c)


# plinth -------------------------------------------------------------
for y in range(112, 120):
    t = (y - 112) / 7.0
    hw = int(round(36 + 6 * t))
    if y == 112:
        c = G5
    elif y == 113:
        c = G4
    elif y <= 115:
        c = G3
    elif y <= 117:
        c = G2
    else:
        c = G1
    for x in range(AX - hw, AX + hw):
        put(x, y, c)

# column -------------------------------------------------------------
for y in range(38, 71):
    if y <= 43:
        x0, x1 = AX - 7, AX + 6
    else:
        x0, x1 = AX - 3, AX + 3
    for x in range(x0, x1 + 1):
        if y == 38:
            c = G4
        elif y == 44:
            c = G2
        elif x <= x0 + 1:
            c = G5
        elif x >= x1 - 1:
            c = G1
        else:
            c = G3
        put(x, y, c)

# beam ---------------------------------------------------------------
for y in range(27, 33):
    for x in range(20, 108):
        if y == 27:
            c = G6
        elif y == 28:
            c = G5
        elif y in (29, 30):
            c = G3
        elif y == 31:
            c = G2
        else:
            c = G1
        put(x, y, c)

# end knobs ----------------------------------------------------------
for kx in (24, 103):
    d.ellipse([kx - 5, 24, kx + 5, 34], fill=G2)
    d.ellipse([kx - 4, 25, kx + 2, 30], fill=G4)

# hanging chains -----------------------------------------------------
def chain(x0, y0, x1, y1):
    steps = max(abs(x1 - x0), abs(y1 - y0))
    for i in range(steps + 1):
        t = i / float(steps)
        px_ = int(round(x0 + (x1 - x0) * t))
        py_ = int(round(y0 + (y1 - y0) * t))
        for ox in (0, 1, 2):
            c = G4 if (i // 4) % 2 == 0 and ox == 0 else (G2 if ox < 2 else G1)
            put(px_ + ox, py_, c)
        put(px_, py_ + 1, G2)


for ax, flip in ((26, 1), (101, -1)):
    chain(ax, 32, ax - 13 * flip, 54)
    chain(ax, 32, ax + 13 * flip, 54)

# pans ---------------------------------------------------------------
PAN_ROWS = [(54, 17), (55, 17), (56, 16), (57, 14), (58, 11),
            (59, 8), (60, 5), (61, 2)]
for cx in (26, 101):
    for y, hw in PAN_ROWS:
        for x in range(cx - hw, cx + hw):
            if y == 54:
                c = G6
            elif y == 55:
                c = G5
            elif y == 56:
                c = G4
            elif y == 57:
                c = G3
            elif y == 58:
                c = G2
            elif y == 59:
                c = G2
            elif y == 60:
                c = G1
            else:
                c = G1
            put(x, y, c)

# coin heaps in the pans ---------------------------------------------
for cx in (26, 101):
    coin(cx - 6, 42)
    coin(cx + 6, 42)
    coin(cx - 10, 48)
    coin(cx, 48)
    coin(cx + 10, 48)

# hub ----------------------------------------------------------------
d.ellipse([AX - 10, 20, AX + 9, 39], fill=G2)
d.ellipse([AX - 8, 21, AX + 7, 36], fill=G4)
d.ellipse([AX - 4, 25, AX + 3, 32], fill=G5)
d.ellipse([AX - 2, 27, AX + 1, 30], fill=G6)

# finial ring --------------------------------------------------------
d.ellipse([AX - 7, 10, AX + 6, 23], fill=G2)
d.ellipse([AX - 6, 11, AX + 5, 22], fill=G4)
d.ellipse([AX - 3, 14, AX + 2, 19], fill=(0, 0, 0, 0))

# bag ----------------------------------------------------------------
PROF = {68: 6, 69: 8, 70: 10, 71: 11, 72: 11, 73: 10, 74: 8,
        75: 6, 76: 6, 77: 6, 78: 7, 79: 9, 80: 12, 81: 15, 82: 18, 83: 20,
        84: 22, 85: 23, 86: 24, 87: 25}
for y in range(88, 107):
    PROF[y] = 26
PROF.update({107: 25, 108: 24, 109: 22, 110: 19, 111: 14})

for y in sorted(PROF):
    hw = PROF[y]
    for x in range(AX - hw, AX + hw):
        if y <= 74:
            t = 0.22 + 0.55 * (1.0 - abs(x - AX) / float(max(1, hw)))
            c = pick([G2, G3, G4, G5], t, x, y)
        elif y <= 78:
            c = G2
        else:
            nx = (x - AX) / 26.0
            ny = (y - 96) / 16.0
            l = 0.05 - 0.55 * nx - 0.68 * ny
            t = (l + 0.42) / 1.30
            c = pick([G1, G2, G3, G4, G5], t, x, y)
            if y >= 107:
                c = pick([G1, G2, G2, G3], t, x, y)
        put(x, y, c)

# rim light on the upper-left contour of the sack
for y in range(80, 92):
    hw = PROF.get(y, 26)
    put(AX - hw, y, G5)

# rope around the cinch ----------------------------------------------
for y in (75, 76, 77):
    for x in range(AX - 7, AX + 8):
        if (x + y) % 4 in (0, 1):
            put(x, y, G4 if y == 76 else G2)
        else:
            put(x, y, G0)


# knot at the cinch --------------------------------------------------
d.ellipse([AX - 3, 74, AX + 2, 79], fill=G2)
d.ellipse([AX - 2, 75, AX + 1, 78], fill=G4)

# ------------------------------------------------------- outline + output
alpha = sub.split()[3]
ring = ImageChops.subtract(alpha.filter(ImageFilter.MaxFilter(3)), alpha)
ink = Image.new("RGBA", (S, S), (22, 14, 8, 255))


def compose(bleed=False):
    base = img.copy()
    if bleed:
        for y in range(S):
            for x in range(S):
                r = min(x, y, S - 1 - x, S - 1 - y)
                if r > FRAME - 1:
                    continue
                lit = (1 if y == r else 0) + (1 if x == r else 0)
                drk = (1 if y == S - 1 - r else 0) + (1 if x == S - 1 - r else 0)
                k = 0 if lit > drk else (2 if drk > lit else 1)
                base.putpixel((x, y), BLEED[r][k])
    base.paste(ink, (0, 0), ring)
    base.paste(sub, (0, 0), sub)
    return base


master = compose(False)
bleed = compose(True)

bb = alpha.getbbox()
print("subject bbox", bb, "%.1f%% x %.1f%%" % (100.0 * (bb[2] - bb[0]) / S, 100.0 * (bb[3] - bb[1]) / S))
print("unique colors", len(master.getcolors(S * S) or []), "mode", master.mode)
mp = master.load()
gold = sum(1 for yy in range(S) for xx in range(S) if mp[xx, yy][0] > 90 and mp[xx, yy][0] > mp[xx, yy][2] + 25)
print("gold share %.1f%%" % (100.0 * gold / (S * S)))

master.save(os.path.join(HERE, "icon_128.png"))
master.save(os.path.join(HERE, "icon_128_new.png"))
master.resize((256, 256), Image.NEAREST).save(os.path.join(HERE, "icon_256.png"))
master.resize((512, 512), Image.NEAREST).save(os.path.join(HERE, "icon_512.png"))
bleed.resize((512, 512), Image.NEAREST).save(os.path.join(HERE, "icon_512_bleed.png"))

old = Image.open(os.path.join(ROOT, "icon.png")).convert("RGBA").resize((256, 256), Image.NEAREST)
plate = Image.new("RGBA", (256, 256), (12, 11, 16, 255))
plate.alpha_composite(old)
cmp_img = Image.new("RGB", (512, 256), (18, 16, 14))
cmp_img.paste(plate.convert("RGB"), (0, 0))
cmp_img.paste(master.resize((256, 256), Image.NEAREST), (256, 0))
ImageDraw.Draw(cmp_img).line([(255, 0), (255, 255)], fill=(52, 44, 32))
cmp_img.save(os.path.join(HERE, "icon_compare.png"))
print("done")