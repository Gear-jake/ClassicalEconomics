# -*- coding: utf-8 -*-
"""
P0 火器图标精细化构建（32x32 透明底，硬边像素，无渐变/无抗锯齿）
6 色：OL 轮廓 / IRON 铁 / IRON_DK 暗铁 / WOOD 木 / BRASS 黄铜(高光) / EMBER 红
侧视朝右，左上受光；用逐行像素 spec 塑造真实枪托/机构轮廓。
"""
import os
from PIL import Image, ImageDraw

OL      = (26, 21, 18, 255)
IRON    = (110, 116, 128, 255)
IRON_DK = (58, 63, 71, 255)
WOOD    = (122, 82, 48, 255)
BRASS   = (198, 158, 92, 255)
EMBER   = (168, 40, 36, 255)

OUT = os.path.dirname(os.path.abspath(__file__))


def canvas():
    img = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    return img, ImageDraw.Draw(img)


def r(d, x0, y0, x1, y1, c):
    d.rectangle([x0, y0, x1, y1], fill=c)


def px(d, x, y, c):
    d.point((x, y), fill=c)


def shape(d, spec, fill, hi_left=True, dk_right=True):
    """逐行 spec=(y,x0,x1) 画任意形状，自动包 1px OL 轮廓，填内部并加左上高光/右下暗线。"""
    ys = [s[0] for s in spec]
    ymin, ymax = min(ys), max(ys)
    top = [s for s in spec if s[0] == ymin][0]
    bot = [s for s in spec if s[0] == ymax][0]
    for y, x0, x1 in spec:
        r(d, x0 - 1, y, x1 + 1, y, OL)
    r(d, top[1] - 1, ymin - 1, top[2] + 1, ymin - 1, OL)
    r(d, bot[1] - 1, ymax + 1, bot[2] + 1, ymax + 1, OL)
    for y, x0, x1 in spec:
        r(d, x0, y, x1, y, fill)
    if hi_left:
        r(d, top[1], ymin, min(top[1] + 2, top[2]), ymin, BRASS)
    if dk_right:
        r(d, max(bot[1], bot[2] - 2), ymax, bot[2], ymax, IRON_DK)


def barrel(d, x0, x1, y, h=3, metal=IRON):
    r(d, x0 - 1, y - 1, x1 + 1, y + h, OL)
    r(d, x0, y, x1, y + h - 1, metal)
    r(d, x0, y, x1, y, BRASS)
    r(d, x0, y + h - 1, x1, y + h - 1, IRON_DK)


def muzzle(d, x, y, h, metal=IRON):
    r(d, x, y - 1, x, y + h, OL)
    r(d, x, y, x, y + h - 1, metal)
    px(d, x, y, BRASS)
    px(d, x, y + h - 1, IRON_DK)


def band(d, x, y0, y1):
    r(d, x, y0, x, y1, OL)
    r(d, x, y0 + 1, x, y1 - 1, BRASS)


# 1. 手炮（最原始）
def hand_cannon():
    img, d = canvas()
    shape(d, [(16, 3, 12), (17, 3, 12), (18, 3, 11), (19, 4, 10)], WOOD)
    r(d, 11, 11, 12, 16, OL)
    r(d, 11, 12, 12, 15, IRON_DK)
    barrel(d, 12, 25, 12, h=4)
    px(d, 14, 11, IRON_DK)
    px(d, 15, 11, IRON_DK)
    muzzle(d, 26, 12, 4)
    return img


# 2. 火绳枪
def arquebus():
    img, d = canvas()
    shape(d, [(14, 6, 11), (15, 5, 11), (16, 5, 11), (17, 5, 10), (18, 6, 9), (19, 7, 8)], WOOD)
    shape(d, [(15, 16, 26), (16, 16, 26), (17, 16, 25), (18, 17, 24)], WOOD)
    barrel(d, 9, 27, 12, h=3)
    muzzle(d, 28, 12, 3)
    for (x, y) in [(18, 9), (18, 10), (19, 11), (19, 12), (18, 13), (18, 14)]:
        px(d, x, y, IRON_DK)
    px(d, 20, 9, EMBER)
    px(d, 20, 8, BRASS)
    px(d, 21, 9, EMBER)
    return img


# 3. 长管火绳枪
def long_musket():
    img, d = canvas()
    shape(d, [(13, 5, 10), (14, 4, 10), (15, 4, 10), (16, 4, 9), (17, 5, 8), (18, 6, 7)], WOOD)
    shape(d, [(14, 11, 25), (15, 11, 25), (16, 11, 25), (17, 11, 24)], WOOD)
    barrel(d, 4, 28, 11, h=3)
    band(d, 12, 10, 15)
    band(d, 20, 10, 15)
    muzzle(d, 29, 11, 3)
    for (x, y) in [(17, 8), (17, 9), (18, 10), (18, 11), (17, 12), (17, 13)]:
        px(d, x, y, IRON_DK)
    px(d, 18, 8, EMBER)
    px(d, 19, 7, BRASS)
    r(d, 12, 18, 24, 18, IRON_DK)
    return img


# 4. 燧发手枪（握把下垂）
def pistol():
    img, d = canvas()
    barrel(d, 14, 24, 10, h=3)
    muzzle(d, 25, 10, 3)
    shape(d, [(13, 15, 20), (14, 15, 20), (15, 15, 19)], BRASS, hi_left=False, dk_right=False)
    px(d, 16, 12, IRON_DK)
    px(d, 19, 12, IRON_DK)
    shape(d, [(15, 11, 15), (16, 11, 15), (17, 10, 15), (18, 10, 14), (19, 10, 13), (20, 11, 12)], WOOD)
    r(d, 10, 18, 10, 20, OL)
    r(d, 10, 19, 10, 19, BRASS)
    r(d, 15, 16, 16, 18, OL)
    r(d, 16, 17, 16, 17, BRASS)
    px(d, 15, 16, IRON_DK)
    return img


# 5. 燧发枪
def flintlock():
    img, d = canvas()
    shape(d, [(13, 6, 13), (14, 5, 13), (15, 5, 13), (16, 5, 12), (17, 5, 11), (18, 6, 10), (19, 7, 9)], WOOD)
    r(d, 5, 13, 5, 18, OL)
    r(d, 5, 14, 5, 17, IRON_DK)
    shape(d, [(14, 14, 23), (15, 14, 23), (16, 14, 23), (17, 14, 22)], WOOD)
    barrel(d, 10, 27, 11, h=3)
    band(d, 23, 10, 15)
    muzzle(d, 28, 11, 3)
    shape(d, [(12, 16, 22), (13, 16, 22), (14, 16, 22), (15, 16, 21), (16, 16, 20)], BRASS, hi_left=False, dk_right=False)
    px(d, 17, 11, IRON_DK)
    px(d, 18, 11, IRON_DK)
    px(d, 21, 11, IRON_DK)
    px(d, 19, 16, IRON_DK)
    r(d, 15, 17, 17, 19, OL)
    r(d, 16, 18, 16, 18, BRASS)
    px(d, 15, 17, IRON_DK)
    return img


# 6. 卡宾枪（短粗）
def carbine():
    img, d = canvas()
    shape(d, [(14, 6, 12), (15, 6, 12), (16, 6, 12), (17, 6, 11), (18, 7, 10), (19, 8, 9), (20, 8, 9)], WOOD)
    r(d, 7, 12, 8, 13, OL)
    r(d, 8, 12, 8, 12, BRASS)
    shape(d, [(15, 13, 20), (16, 13, 20), (17, 13, 19), (18, 13, 18)], WOOD)
    barrel(d, 10, 25, 12, h=3)
    band(d, 20, 11, 16)
    muzzle(d, 26, 12, 3)
    shape(d, [(13, 15, 18), (14, 15, 18), (15, 15, 18), (16, 15, 17)], BRASS, hi_left=False, dk_right=False)
    px(d, 16, 12, IRON_DK)
    return img


# 7. 线膛枪（最精致纤细）
def rifle():
    img, d = canvas()
    shape(d, [(12, 5, 10), (13, 4, 10), (14, 4, 10), (15, 4, 9), (16, 4, 8), (17, 5, 7), (18, 6, 7), (19, 7, 7)], WOOD)
    shape(d, [(13, 11, 23), (14, 11, 23), (15, 11, 23), (16, 11, 22)], WOOD)
    barrel(d, 8, 28, 10, h=3)
    r(d, 10, 8, 12, 8, OL)
    r(d, 11, 8, 11, 8, IRON_DK)
    r(d, 26, 8, 26, 8, OL)
    r(d, 26, 8, 26, 8, IRON_DK)
    band(d, 24, 9, 14)
    band(d, 16, 9, 14)
    muzzle(d, 29, 10, 3)
    px(d, 19, 14, IRON_DK)
    px(d, 21, 15, IRON_DK)
    return img


# 8. 军械科技线（交叉 X）
def branch():
    img, d = canvas()
    for i in range(19):
        x, y = 6 + i, 25 - i
        c = WOOD if i < 8 else IRON
        if i >= 17:
            c = BRASS
        px(d, x, y, c)
        px(d, x + 1, y, c)
    for i in range(19):
        x, y = 6 + i, 7 + i
        c = IRON if i < 9 else WOOD
        if i >= 17:
            c = IRON_DK
        px(d, x, y, c)
        px(d, x, y + 1, c)
    return img


def audit(img, name):
    p = img.load()
    colors = {p[x, y] for y in range(32) for x in range(32) if p[x, y][3] != 0}
    edge = all(p[x, 0][3] == 0 and p[x, 31][3] == 0 for x in range(32)) and \
           all(p[0, y][3] == 0 and p[31, y][3] == 0 for y in range(32))
    print(f"{name:20s} 颜色数={len(colors):2d}  四边透明={edge}")
    return len(colors) <= 6 and edge


def main():
    jobs = [
        ("icon_tech_hand_cannon", hand_cannon),
        ("icon_tech_arquebus", arquebus),
        ("icon_tech_long_musket", long_musket),
        ("icon_tech_pistol", pistol),
        ("icon_tech_flintlock", flintlock),
        ("icon_tech_carbine", carbine),
        ("icon_tech_rifle", rifle),
        ("icon_tech_branch", branch),
    ]
    all_ok = True
    for name, fn in jobs:
        img = fn()
        all_ok = audit(img, name) and all_ok
        img.save(os.path.join(OUT, name + ".png"))
    print("ALL PASS" if all_ok else "AUDIT FAIL")


if __name__ == "__main__":
    main()
