import os,glob
from PIL import Image
fs=sorted(glob.glob('art_promo/ref/covers/*'))
fs=[f for f in fs if f.lower().endswith(('.png','.jpg','.jpeg','.webp'))]
print(len(fs))
cols=4; cell=(320,320)
rows=(len(fs)+cols-1)//cols
sheet=Image.new('RGB',(cols*cell[0],rows*cell[1]),(20,20,24))
for i,f in enumerate(fs):
    im=Image.open(f).convert('RGB')
    im.thumbnail(cell, Image.LANCZOS)
    x=(i%cols)*cell[0]+(cell[0]-im.width)//2; y=(i//cols)*cell[1]+(cell[1]-im.height)//2
    sheet.paste(im,(x,y))
sheet.save('art_promo/_tools/_refsheet.png')
print('ok')