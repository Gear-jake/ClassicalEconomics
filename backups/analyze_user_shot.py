from PIL import Image
import numpy as np
p=".dsh-uploads/session-2e73f15e-0a3d-4371-b383-510bebee8f06/a331a39680419285-QQ_2026-11-24_00-20-25.png"
a=np.asarray(Image.open(p).convert("RGB"),dtype=np.int16)
h,w,_=a.shape
r,g,b=a[:,:,0],a[:,:,1],a[:,:,2]
bronze=(r>110)&(g>70)&(b<140)&((r-b)>45)&((r-g)>15)&((g-b)>10)
print("size",w,h,"bronze_total",int(bronze.sum()))
ys,xs=np.nonzero(bronze)
if len(xs): print("bronze bbox",int(xs.min()),int(xs.max()),int(ys.min()),int(ys.max()))
teal=(r>=10)&(r<=34)&(g>=28)&(g<=58)&(b>=34)&(b<=66)
colsum=teal.sum(0); rowsum=teal.sum(1)
print("teal col peaks", sorted(enumerate(colsum.tolist()),key=lambda t:-t[1])[:4])
print("teal row peaks", sorted(enumerate(rowsum.tolist()),key=lambda t:-t[1])[:4])
midy=h//2
prof=a[midy]
print("hprofile", [(int(x),tuple(int(v) for v in prof[x])) for x in range(0,w,max(1,w//32))])
