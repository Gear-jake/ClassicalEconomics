
from PIL import Image, ImageChops
a=Image.open(r"E:/code/new/工程/wb/ClassicalEconomics/_f1.png").convert("RGB")
b=Image.open(r"E:/code/new/工程/wb/ClassicalEconomics/_f2.png").convert("RGB")
box=(500,200,2000,1000)
ca=a.crop(box); cb=b.crop(box)
d=ImageChops.difference(ca,cb)
hist=d.convert("L").histogram()
tot=sum(hist); changed=sum(hist[13:])
print("PANEL_DIFF", changed, "/", tot, "=", round(100.0*changed/tot,2), "%")
