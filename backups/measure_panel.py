from PIL import Image
import numpy as np
im = Image.open('backups/worldbox_panel_v3_20261125.png').convert('RGB')
a = np.asarray(im, dtype=np.int16)
r,g,b = a[:,:,0],a[:,:,1],a[:,:,2]
teal = (r>=18)&(r<=45)&(g>=35)&(g<=70)&(b>=42)&(b<=80)
brown = (r>=55)&(r<=110)&(g>=35)&(g<=80)&(b>=18)&(b<=55)&((r-b)>28)
def bbox(mask,name):
    ys,xs = np.nonzero(mask)
    if len(xs)==0: print(name,'none'); return
    print(name,'x',int(xs.min()),int(xs.max()),'y',int(ys.min()),int(ys.max()),'count',int(mask.sum()))
bbox(teal,'teal')
bbox(brown,'brown')
# row profile of brown width
rows = brown.sum(1)
top = [ (int(y),int(rows[y])) for y in range(0,420,20) ]
print('brown rows', top)
