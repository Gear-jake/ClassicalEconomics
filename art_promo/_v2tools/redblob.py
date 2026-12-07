import sys
from PIL import Image
import numpy as np
src = sys.argv[1]
im = np.array(Image.open(src).convert('RGB')).astype(int)
R,G,B = im[:,:,0], im[:,:,1], im[:,:,2]
mask = (R>170) & (G<90) & (B<90)
ys,xs = np.nonzero(mask)
print('redpx', len(xs))
# simple row/col clustering by projecting
if len(xs)==0:
    sys.exit(0)
# find connected components via coarse grid flood (cell 8px)
from collections import deque
h,w = mask.shape
visited = np.zeros_like(mask, dtype=bool)
comps=[]
step=3
for y,x in zip(ys[::step], xs[::step]):
    if visited[y,x]: continue
    q=deque([(y,x)]); visited[y,x]=True
    minx=maxx=x; miny=maxy=y; n=0
    while q:
        cy,cx=q.popleft(); n+=1
        if cx<minx: minx=cx
        if cx>maxx: maxx=cx
        if cy<miny: miny=cy
        if cy>maxy: maxy=cy
        for dy in (-1,0,1):
            for dx in (-1,0,1):
                ny,nx2=cy+dy,cx+dx
                if 0<=ny<h and 0<=nx2<w and mask[ny,nx2] and not visited[ny,nx2]:
                    visited[ny,nx2]=True; q.append((ny,nx2))
    if n>200: comps.append((n,minx,miny,maxx,maxy))
comps.sort(reverse=True)
for n,minx,miny,maxx,maxy in comps[:6]:
    print('comp px=%d box=(%d,%d)-(%d,%d) center=(%d,%d) size=%dx%d' % (n,minx,miny,maxx,maxy,(minx+maxx)//2,(miny+maxy)//2,maxx-minx,maxy-miny))