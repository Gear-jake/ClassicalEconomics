from PIL import Image
from pathlib import Path
p=Path('.')
files=[Path(f'backups/scan_icon_{i}.png') for i in range(6)]
ims=[Image.open(f) for f in files]
w,h=ims[0].size
sheet=Image.new('RGB',(w*3,h*2),(0,0,0))
for i,im in enumerate(ims):
    sheet.paste(im,((i%3)*w,(i//3)*h))
sheet.save('backups/scan_sheet.png')
print('ok')
