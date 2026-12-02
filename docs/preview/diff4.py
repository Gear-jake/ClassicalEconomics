
from PIL import Image, ImageChops, ImageStat
A=Image.open(r"E:/code/new/工程/wb/ClassicalEconomics/_w1.png").convert("RGB")
B=Image.open(r"E:/code/new/工程/wb/ClassicalEconomics/_w2.png").convert("RGB")
w,h=A.size
def d(box):
    ca=A.crop(box); cb=B.crop(box)
    hh=ImageChops.difference(ca,cb).convert("L").histogram()
    return round(100.0*sum(hh[16:])/sum(hh),2)
print("full",d((0,0,w,h)),"panel",d((int(w*0.25),int(h*0.15),int(w*0.98),int(h*0.85))))
print("mean",round(ImageStat.Stat(A).mean[0],1),round(ImageStat.Stat(B).mean[0],1))
A.save("_w1s.png")
