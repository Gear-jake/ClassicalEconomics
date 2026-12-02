# -*- coding: utf-8 -*-
"""火器 P0 检查图：4x 放大 contact sheet + 16px 可辨检查。"""
import os
from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
FONT = ImageFont.truetype(r"C:\Windows\Fonts\simhei.ttf", 15)
FONT_S = ImageFont.truetype(r"C:\Windows\Fonts\simhei.ttf", 12)

NAMES = [
    ("icon_tech_hand_cannon", "手炮"),
    ("icon_tech_arquebus", "火绳枪"),
    ("icon_tech_long_musket", "长管火绳枪"),
    ("icon_tech_pistol", "燧发手枪"),
    ("icon_tech_flintlock", "燧发枪"),
    ("icon_tech_carbine", "卡宾枪"),
    ("icon_tech_rifle", "线膛枪"),
    ("icon_tech_branch", "军械科技线"),
]
BG = (38, 45, 41, 255)
CELL_BG = (47, 56, 51, 255)


def load(fname):
    return Image.open(os.path.join(HERE, fname + ".png")).convert("RGBA")


def sheet(scale, src_size, title, out):
    pad, gap, labh = 18, 16, 26
    cell = src_size * scale
    cols = 4
    rows = 2
    W = cols * cell + (cols + 1) * pad
    H = rows * (cell + labh) + (rows + 1) * pad + 34
    img = Image.new("RGBA", (W, H), BG)
    d = ImageDraw.Draw(img)
    d.text((pad, 10), title, font=FONT, fill=(226, 196, 130, 255))
    for i, (fname, label) in enumerate(NAMES):
        r_, c_ = divmod(i, cols)
        x0 = pad + c_ * (cell + pad)
        y0 = 34 + pad + r_ * (cell + labh + pad)
        d.rectangle([x0 - 4, y0 - 4, x0 + cell + 4, y0 + cell + labh + 4], fill=CELL_BG)
        spr = load(fname).resize((src_size, src_size), Image.Resampling.NEAREST)
        spr = spr.resize((cell, cell), Image.Resampling.NEAREST)
        img.alpha_composite(spr, (x0, y0))
        d.text((x0, y0 + cell + 5), label, font=FONT, fill=(232, 224, 204, 255))
    img.convert("RGB").save(os.path.join(HERE, out))
    print(out, img.size)


# 32 源放大 4 倍（看精细像素）
sheet(4, 32, "P0 火器 · 32px 源图放大 4 倍（逐像素检查）", "check_firearms_4x.png")
# 先缩到 16 再放大 4 倍（验证 16px 可辨）
imgs16 = []
for fname, label in NAMES:
    im = load(fname).resize((16, 16), Image.Resampling.NEAREST)
    im.save(os.path.join(HERE, "tmp16_" + fname + ".png"))
sheet(4, 16, "P0 火器 · 缩到 16px 再放大 4 倍（验证小尺寸可辨）", "check_firearms_16px.png")
