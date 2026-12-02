from PIL import Image
im = Image.open('backups/worldbox_panel_v3_20261125.png').convert('RGB')
px = im.load()
print('vertical x=1300')
for y in range(240, 440, 10):
    print(y, px[1300, y])
print('horizontal y=300')
for x in range(600, 2000, 100):
    print(x, px[x, 300])
print('horizontal y=700')
for x in range(600, 2000, 100):
    print(x, px[x, 700])
