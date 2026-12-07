import sys
from PIL import Image
import numpy as np
im = np.array(Image.open(sys.argv[1]).convert('RGB')).astype(int)
sub = im[:, 0:220]
R,G,B = sub[:,:,0], sub[:,:,1], sub[:,:,2]
gold = (R>170) & (R<255) & (G>140) & (G<225) & (B>80) & (B<160) & (R>G) & (G>B)
ys,xs = np.nonzero(gold)
print('gold px', len(xs), 'y range', ys.min() if len(ys) else None, ys.max() if len(ys) else None, 'x range', xs.min() if len(xs) else None, xs.max() if len(xs) else None)
# row profile: count gold per row
rows = gold.sum(axis=1)
runs=[]
inrun=False
for y in range(len(rows)):
    if rows[y]>2 and not inrun: start=y; inrun=True
    elif rows[y]<=2 and inrun: runs.append((start,y-1)); inrun=False
if inrun: runs.append((start,len(rows)-1))
for a,b in runs:
    if b-a>2:
        cols = gold[a:b+1].sum(axis=0)
        nz = np.nonzero(cols>1)[0]
        print('row-run y=%d..%d h=%d  x=%d..%d' % (a,b,b-a+1, nz.min() if len(nz) else -1, nz.max() if len(nz) else -1))