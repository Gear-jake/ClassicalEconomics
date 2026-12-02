from PIL import Image
import numpy as np
a = np.asarray(Image.open('backups/worldbox_open_state_20261126.png').convert('RGB'), dtype=np.int16)
r,g,b = a[:,:,0],a[:,:,1],a[:,:,2]
# 铜色外框：明显的暖色
bronze = (r>90)&(r<200)&(g>60)&(g<160)&(b<110)&((r-b)>45)
ys,xs = np.nonzero(bronze)
print('bronze px', int(bronze.sum()))
if len(xs):
    print('frame x', int(xs.min()), int(xs.max()), 'y', int(ys.min()), int(ys.max()))
    print('size', int(xs.max()-xs.min()), int(ys.max()-ys.min()))
print('screen', a.shape[1], a.shape[0])
