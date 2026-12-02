from PIL import Image
im=Image.open('backups/worldbox_powers_open_20261124.png')
print('size',im.size)
im.crop((260,1130,1660,1320)).save('backups/powers_strip.png')
