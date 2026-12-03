import os, glob
from PIL import Image
base = r"E:/code/new/工程/wb/ClassicalEconomics/GameResources/items/weapons"
for p in sorted(glob.glob(os.path.join(base, "*", "*.png"))):
    im = Image.open(p).convert("RGBA")
    bbox = im.getbbox()
    if bbox is None:
        print("EMPTY", p); continue
    art = im.crop(bbox)
    w, h = art.size
    # 画布宽 = 2w，art 放在右半：握把（art 左缘）落在画布中心，枪口朝右
    canvas = Image.new("RGBA", (w * 2, h), (0, 0, 0, 0))
    canvas.paste(art, (w, 0))
    canvas.save(p)
    print(os.path.basename(p), "->", canvas.size)