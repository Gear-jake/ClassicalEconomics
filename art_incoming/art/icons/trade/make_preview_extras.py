# -*- coding: utf-8 -*-
"""P1/P2 检查图：5 张小贴图整数倍放大 contact sheet。"""
import os
from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
FONT = ImageFont.truetype(r"C:\Windows\Fonts\simhei.ttf", 15)

ITEMS = [
    (os.path.join(ROOT, "art", "markers", "caravan_marker.png"), 20, 5, "陆商标记"),
    (os.path.join(ROOT, "art", "markers", "caravan_marker_sea.png"), 20, 5, "海商标记"),
    (os.path.join(ROOT, "art", "icons", "industry", "icon_arsenal_workshop.png"), 32, 4, "火器坊"),
    (os.path.join(ROOT, "art", "icons", "trade", "section_route.png"), 24, 5, "商路"),
    (os.path.join(ROOT, "art", "icons", "trade", "section_sea.png"), 24, 5, "海运"),
]
BG = (38, 45, 41, 255)
CELL_BG = (47, 56, 51, 255)
CELL = 132
LABH = 28
PAD, GAP = 20, 18
COLS = 3
rows = 2
W = COLS * CELL + (COLS + 1) * PAD
H = rows * (CELL + LABH) + (rows + 1) * PAD + 36

sheet = Image.new("RGBA", (W, H), BG)
d = ImageDraw.Draw(sheet)
d.text((PAD, 10), "P1/P2 小贴图 · 整数倍放大逐像素检查", font=FONT, fill=(226, 196, 130, 255))

for i, (path, n, scale, label) in enumerate(ITEMS):
    rr, cc = divmod(i, COLS)
    x0 = PAD + cc * (CELL + PAD)
    y0 = 40 + PAD + rr * (CELL + LABH + PAD)
    d.rectangle([x0 - 4, y0 - 4, x0 + CELL + 4, y0 + CELL + LABH + 4], fill=CELL_BG)
    spr = Image.open(path).convert("RGBA").resize((n * scale, n * scale), Image.Resampling.NEAREST)
    ox = x0 + (CELL - spr.width) // 2
    oy = y0 + (CELL - spr.height) // 2
    sheet.alpha_composite(spr, (ox, oy))
    d.text((x0, y0 + CELL + 6), label, font=FONT, fill=(232, 224, 204, 255))

out = os.path.join(HERE, "check_extras.png")
sheet.convert("RGB").save(out)
print(out, sheet.size)
