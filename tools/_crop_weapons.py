import glob, os
from PIL import Image
base = r"E:/code/new/工程/wb/ClassicalEconomics/GameResources/items/weapons"
for p in sorted(glob.glob(os.path.join(base, "*", "*.png"))):
    im = Image.open(p).convert("RGBA")
    bbox = im.getbbox()
    if bbox is None: continue
    art = im.crop(bbox)
    art.save(p)
    print(os.path.basename(p), "->", art.size)