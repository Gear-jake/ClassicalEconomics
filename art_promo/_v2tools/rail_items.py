import sys
from PIL import Image
import numpy as np
im = np.array(Image.open(sys.argv[1]).convert('RGB')).astype(int)
H,W,_ = im.shape
sub = im[:, 0:180]
R,G,B = sub[:,:,0], sub[:,:,1], sub[:,:,2]
# gold border ~ (226,196,130); allow variation
gold = (abs(R-226)<40) & (abs(G-196)<40) & (abs(B-130)<45)
rows = gold.sum(axis=1)
cand = []
for y in range(H):
    if rows[y] >= 25:
        xs = np.nonzero(gold[y])[0]
        if len(xs) and (xs.max()-xs.min()) > 30:
            cand.append((y, xs.min(), xs.max()))
# group consecutive y
groups=[]
cur=[]
for c in cand:
    if cur and c[0]-cur[-1][0] <= 2: cur.append(c)
    else:
        if cur: groups.append(cur)
        cur=[c]
if cur: groups.append(cur)
for g in groups:
    y0,y1 = g[0][0], g[-1][0]
    x0 = min(c[1] for c in g); x1 = max(c[2] for c in g)
    if y1-y0 >= 15:
        print('item y=%d..%d x=%d..%d center=(%d,%d)' % (y0,y1,x0,x1,(x0+x1)//2,(y0+y1)//2))