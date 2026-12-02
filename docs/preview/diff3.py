
from PIL import Image, ImageChops, ImageStat
A=Image.open(r"E:/code/new/工程/wb/ClassicalEconomics/_w1.png").convert("RGB")
B=Image.open(r"E:/code/new/工程/wb/ClassicalEconomics/_w2.png").convert("RGB")
print("size",A.size,B.size)
def d(box):
    ca=A.crop(box); cb=B.crop(box)
    h=ImageChops.difference(ca,cb).convert("L").histogram()
    return round(100.0*sum(h[13:])/sum(h),2)
w,h=A.size
print("full", d((0,0,w,h)))
print("panel", d((int(w*0.24),int(h*0.18),int(w*0.99),int(h*0.9))))
print("mean", round(ImageStat.Stat(A).mean[0],1), round(ImageStat.Stat(B).mean[0],1))
