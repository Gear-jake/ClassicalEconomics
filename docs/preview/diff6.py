
from PIL import Image, ImageChops, ImageStat
A=Image.open(r"C:/Users/Public/_pr1.png").convert("RGB")
B=Image.open(r"C:/Users/Public/_pr2.png").convert("RGB")
w,h=A.size
def d(box):
    ca=A.crop(box); cb=B.crop(box)
    hh=ImageChops.difference(ca,cb).convert("L").histogram()
    return round(100.0*sum(hh[16:])/sum(hh),2)
print("size",w,h)
print("panel", d((int(w*0.3),int(h*0.12),int(w*0.98),int(h*0.92))))
print("mean", round(ImageStat.Stat(A).mean[0],1), round(ImageStat.Stat(B).mean[0],1))
A.save(r"C:/Users/Public/_prv.png")
