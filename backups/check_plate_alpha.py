from PIL import Image
im = Image.open('GameResources/ui/panels/kingdom_plate_v2.png').convert('RGBA')
w,h = im.size
for name,(x,y) in {'center':(w//2,h//2),'inner-tl':(60,60),'border':(20,20),'outer':(2,2)}.items():
    print(name, im.getpixel((x,y)))
