
from PIL import Image, ImageChops, ImageStat
A=Image.open(r"E:/code/new/工程/wb/ClassicalEconomics/_f1.png").convert("RGB")
B=Image.open(r"E:/code/new/工程/wb/ClassicalEconomics/_f2.png").convert("RGB")
def stat(box):
    ca=A.crop(box); cb=B.crop(box)
    d=ImageChops.difference(ca,cb).convert("L").histogram()
    tot=sum(d); ch=sum(d[13:])
    return round(100.0*ch/tot,2), round(ImageStat.Stat(ca).mean[0],1), round(ImageStat.Stat(cb).mean[0],1)
print("interior", stat((700,300,1500,760)))
print("tiles", stat((600,280,1900,330)))
print("nav", stat((520,340,660,600)))
print("outside", stat((100,100,400,600)))
