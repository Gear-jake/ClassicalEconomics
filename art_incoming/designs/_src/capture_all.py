# -*- coding: utf-8 -*-
import subprocess, time
from pathlib import Path
from PIL import Image

EDGE = r'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe'
SRC = Path(r'E:\code\new\工程\wb\ClassicalEconomics\art_incoming\designs\_src')
OUT = Path(r'E:\code\new\工程\wb\ClassicalEconomics\art_incoming\designs')

pages = [('qian', 'cabinet_御前'), ('zhengce', 'cabinet_政策'),
         ('faling', 'cabinet_法令'), ('waijiao', 'cabinet_外交'),
         ('jingji', 'cabinet_经济线')]


def shoot(html, query, target, w=1440, h=900):
    url = (SRC / html).as_uri() + query
    cmd = [EDGE, '--headless', '--disable-gpu', '--force-device-scale-factor=1',
           '--hide-scrollbars', f'--window-size={w},{h}', f'--screenshot={target}', url]
    subprocess.run(cmd, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    for _ in range(20):
        if target.exists():
            break
        time.sleep(0.5)
    time.sleep(1)


for html, base in pages:
    a = OUT / (base + '.png')
    b = OUT / (base + '_b.png')
    shoot(html + '.html', '', a)
    shoot(html + '.html', '?t=b', b)
    print(base, Image.open(a).size, Image.open(b).size)
print('ALL DONE')
