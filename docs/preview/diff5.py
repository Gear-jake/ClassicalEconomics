
from PIL import Image, ImageChops, ImageStat
A=Image.open(r"E:/code/new/工程/wb/ClassicalEconomics/_p1.png").convert("RGB")
B=Image.open(r"E:/code/new/工程/wb/ClassicalEconomics/_p2.png").convert("RGB")
w,h=A.size
def d(box):
    ca=A.crop(box); cb=B.crop(box)
    hh=ImageChops.difference(ca,cb).convert("L").histogram()
    return round(100.0*sum(hh[16:])/sum(hh),2)
print("panel_region", d((int(w*0.25),int(h*0.1),int(w*0.99),int(h*0.95))))
print("mean", round(ImageStat.Stat(A).mean[0],1), round(ImageStat.Stat(B).mean[0],1))
