from PIL import Image
im=Image.open('backups/worldbox_powers2_20261124.png')
im.crop((260,1120,1660,1310)).save('backups/powers_strip2.png')
print('ok')
