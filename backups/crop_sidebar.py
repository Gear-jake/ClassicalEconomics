from PIL import Image
im = Image.open('backups/worldbox_preview_round2_20261125.png')
box = (2400, 200, 2560, 780)
im.crop(box).resize(((box[2]-box[0])*2, (box[3]-box[1])*2), Image.Resampling.LANCZOS).save('backups/sidebar_crop.png')
print('ok')
