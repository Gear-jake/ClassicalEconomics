# -*- coding: utf-8 -*-
"""B 手持层检查图：放大 8 倍 contact sheet，并打印实际颜色集合。"""
import os
from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
BASE = os.path.join(ROOT, "items", "weapons")
FONT = ImageFont.truetype(r"C:\Windows\Fonts\simhei.ttf", 14)

IDS = [
    ("tech_hand_cannon", "手炮"),
    ("tech_arquebus", "火绳枪"),
    ("tech_long_musket", "长管"),
    ("tech_pistol", "手枪"),
    ("tech_flintlock", "燧发枪"),
    ("tech_carbine", "卡宾枪"),
    ("tech_rifle", "线膛枪"),
]
BG = (38, 45, 41, 255)
CELL_BG = (47, 56, 51, 255)
SCALE = 8
CELL_W, CELL_H = 130, 78
LABH = 24
PAD = 18
COLS = 2
rows = 4
W = COLS * CELL_W + (COLS + 1) * PAD
H = rows * (CELL_H + LABH) + (rows + 1) * PAD + 34
sheet = Image.new("RGBA", (W, H), BG)
d = ImageDraw.Draw(sheet)
d.text((PAD, 10), "B 手持层 · 放大 8 倍（游戏内握持效果检查）", font=FONT, fill=(226, 196, 130, 255))

for i, (wid, label) in enumerate(IDS):
    path = os.path.join(BASE, "w_" + wid, wid + ".png")
    im = Image.open(path).convert("RGBA")
    cols = {im.load()[x, y] for y in range(im.height) for x in range(im.width)}
    print(wid, im.size, sorted(cols))
    rr, cc = divmod(i, COLS)
    x0 = PAD + cc * (CELL_W + PAD)
    y0 = 40 + PAD + rr * (CELL_H + LABH + PAD)
    d.rectangle([x0 - 4, y0 - 4, x0 + CELL_W + 4, y0 + CELL_H + LABH + 4], fill=CELL_BG)
    spr = im.resize((im.width * SCALE, im.height * SCALE), Image.Resampling.NEAREST)
    ox = x0 + (CELL_W - spr.width) // 2
    oy = y0 + (CELL_H - spr.height) // 2
    sheet.alpha_composite(spr, (ox, oy))
    d.text((x0, y0 + CELL_H + 4), label, font=FONT, fill=(232, 224, 204, 255))

out = os.path.join(HERE, "check_handheld.png")
sheet.convert("RGB").save(out)
print(out, sheet.size)
