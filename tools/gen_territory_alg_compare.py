# -*- coding: utf-8 -*-
from PIL import Image
from pathlib import Path
import math, random
ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / 'docs' / 'mockups'
W, H = 320, 190
random.seed(11)

# 造一块"国土地块"（形状模仿截图里那种多块连成一片）
CELLS = set()
blobs = [(22,16,13),(38,20,12),(54,18,10),(30,34,14),(47,33,11),(62,30,9),(20,44,9),(36,48,8),(52,45,7)]
for cx,cy,r in blobs:
    for ty in range(cy-r, cy+r+1):
        for tx in range(cx-r, cx+r+1):
            if (tx-cx)**2 + (ty-cy)**2 <= r*r and random.random() > 0.06:
                CELLS.add((tx,ty))
minX = min(c[0] for c in CELLS); maxX = max(c[0] for c in CELLS)
minY = min(c[1] for c in CELLS); maxY = max(c[1] for c in CELLS)

def build(ss, blur_passes, radius, outline):
    spanx = maxX-minX+1; spany = maxY-minY+1
    fx = (W*ss-1)/spanx; fy = (H*ss-1)/spany
    cw = max(1, math.ceil(fx)); ch = max(1, math.ceil(fy))
    w2, h2 = W*ss, H*ss
    own = [[0.0]*(w2) for _ in range(h2)]
    for (tx,ty) in CELLS:
        px = int((tx-minX)*fx); py = int((ty-minY)*fy)
        for dy in range(ch):
            for dx in range(cw):
                x, y = px+dx, py+dy
                if 0 <= x < w2 and 0 <= y < h2: own[y][x] = 1.0
    # 面积平均
    cov = [[0.0]*W for _ in range(H)]
    total = ss*ss
    for y in range(H):
        for x in range(W):
            s = 0.0
            for sy in range(ss):
                yy = min(h2-1, y*ss+sy)
                for sx in range(ss):
                    xx = min(w2-1, x*ss+sx)
                    s += own[yy][xx]
            cov[y][x] = s/total
    # 盒滤波
    for _ in range(blur_passes):
        tmp = [[0.0]*W for _ in range(H)]
        for y in range(H):
            for x in range(W):
                s = 0.0; n = 0
                for dy in range(-radius, radius+1):
                    for dx in range(-radius, radius+1):
                        xx, yy = x+dx, y+dy
                        if 0 <= xx < W and 0 <= yy < H:
                            s += cov[yy][xx]; n += 1
                tmp[y][x] = s/n if n else cov[y][x]
        cov = tmp
    def smoothstep(a,b,x):
        t = max(0.0, min(1.0, (x-a)/(b-a)))
        return t*t*(3-2*t)
    panel = (20,38,46); own_c = (198,158,92); ink = (10,18,22)
    img = Image.new('RGB',(W,H),panel)
    px = img.load()
    for y in range(H):
        for x in range(W):
            t = smoothstep(0.30,0.70,cov[y][x])
            px[x,y] = (int(panel[0]+(own_c[0]-panel[0])*t), int(panel[1]+(own_c[1]-panel[1])*t), int(panel[2]+(own_c[2]-panel[2])*t))
    if outline:
        for y in range(H):
            for x in range(W):
                c = cov[y][x]
                if c <= 0.12 or c >= 0.88: continue
                cl = cov[y][max(0,x-1)]; cr = cov[y][min(W-1,x+1)]
                cu = cov[max(0,y-1)][x]; cd = cov[min(H-1,y+1)][x]
                g = math.hypot(cr-cl, cd-cu)
                ink_a = max(0.0, min(1.0, (g-0.05)*5.5))
                if ink_a <= 0.01: continue
                r0,g0,b0 = px[x,y]
                px[x,y] = (int(r0+(ink[0]-r0)*ink_a*0.9), int(g0+(ink[1]-g0)*ink_a*0.9), int(b0+(ink[2]-b0)*ink_a*0.9))
    return img

old = build(1, 0, 1, False)                 # 旧：逐格
mid = build(4, 2, 1, True)                  # 上一版
new = build(4, 3, 2, True)                  # 现在这版
sheet = Image.new('RGB',(W*3+16, H),(16,20,18))
for i,im in enumerate((old, mid, new)):
    sheet.paste(im, (i*(W+8), 0))
sheet = sheet.resize((sheet.width*2, sheet.height*2), Image.NEAREST)
sheet.save(OUT/'territory_alg_compare.png')
print('OK')
