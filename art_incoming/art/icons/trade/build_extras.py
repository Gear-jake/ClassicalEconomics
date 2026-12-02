# -*- coding: utf-8 -*-
"""
P1/P2 小贴图程序化构建：
  P1 markers 20x20：陆商 caravan_marker / 海商 caravan_marker_sea
  P2 industry 32x32：火器坊 icon_arsenal_workshop
  P2 trade 24x24：商路 section_route / 海运 section_sea
硬边像素、透明底、左上受光、每图颜色数 <=6、四边 >=1px 全透明。
"""
import os
from PIL import Image, ImageDraw

OL      = (26, 21, 18, 255)
IRON    = (110, 116, 128, 255)
IRON_DK = (58, 63, 71, 255)
WOOD    = (122, 82, 48, 255)
BRASS   = (198, 158, 92, 255)
CREAM   = (232, 224, 200, 255)
STONE   = (122, 120, 112, 255)
EMBER   = (168, 40, 36, 255)
LANE    = (96, 112, 184, 255)

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", ".."))
MARKERS = os.path.join(ROOT, "art", "markers")
INDUSTRY = os.path.join(ROOT, "art", "icons", "industry")
TRADE = os.path.join(ROOT, "art", "icons", "trade")


def canvas(n):
    img = Image.new("RGBA", (n, n), (0, 0, 0, 0))
    return img, ImageDraw.Draw(img)


def r(d, x0, y0, x1, y1, c):
    d.rectangle([x0, y0, x1, y1], fill=c)


def px(d, x, y, c):
    d.point((x, y), fill=c)


def wheel(d, x0, y0):
    """4x4 暗铁环轮，左上高光。"""
    r(d, x0, y0, x0 + 3, y0, OL)
    r(d, x0, y0 + 3, x0 + 3, y0 + 3, OL)
    r(d, x0, y0, x0, y0 + 3, OL)
    r(d, x0 + 3, y0, x0 + 3, y0 + 3, OL)
    r(d, x0 + 1, y0, x0 + 2, y0, IRON)
    r(d, x0 + 1, y0 + 3, x0 + 2, y0 + 3, IRON_DK)
    px(d, x0 + 1, y0 + 1, IRON_DK)


# ---------- P1.1 陆商标记（20） ----------
def caravan_marker():
    img, d = canvas(20)
    wheel(d, 4, 12)
    wheel(d, 12, 12)
    r(d, 3, 8, 16, 12, OL)
    r(d, 4, 9, 15, 11, WOOD)
    r(d, 4, 9, 15, 9, BRASS)
    # 桶
    r(d, 4, 4, 8, 9, OL)
    r(d, 5, 5, 7, 8, WOOD)
    r(d, 5, 5, 7, 5, BRASS)
    px(d, 6, 5, IRON_DK)
    r(d, 5, 7, 7, 7, IRON_DK)
    # 麻袋
    r(d, 9, 5, 14, 9, OL)
    r(d, 11, 5, 12, 5, CREAM)
    r(d, 10, 6, 13, 8, CREAM)
    px(d, 11, 6, IRON_DK)
    return img


# ---------- P1.2 海商标记（20） ----------
def caravan_marker_sea():
    img, d = canvas(20)
    hull = [(12, 5, 14), (13, 4, 15), (14, 5, 14), (15, 7, 12)]
    for y, x0, x1 in hull:
        r(d, x0 - 1, y, x1 + 1, y, OL)
    r(d, 4, 11, 15, 12, OL)
    r(d, 6, 16, 13, 16, OL)
    for y, x0, x1 in hull:
        r(d, x0, y, x1, y, WOOD)
    r(d, 7, 15, 12, 15, IRON_DK)
    r(d, 5, 12, 14, 12, BRASS)
    # 桅杆
    r(d, 9, 4, 9, 12, OL)
    r(d, 9, 5, 9, 11, IRON_DK)
    # 帆
    sail = [(5, 10, 13), (6, 10, 14), (7, 10, 14), (8, 10, 13), (9, 10, 12), (10, 10, 11)]
    for y, x0, x1 in sail:
        r(d, x0 - 1, y, x1 + 1, y, OL)
    for y, x0, x1 in sail:
        r(d, x0, y, x1, y, CREAM)
    px(d, 13, 6, IRON_DK)
    px(d, 13, 7, IRON_DK)
    px(d, 12, 8, IRON_DK)
    px(d, 12, 7, BRASS)
    # 顶旗
    r(d, 10, 4, 12, 5, OL)
    r(d, 10, 4, 11, 4, EMBER)
    px(d, 10, 5, EMBER)
    return img


# ---------- P2.1 火器坊（32） ----------
def arsenal_workshop():
    img, d = canvas(32)
    # 屋顶
    roof = [(10, 11, 20), (11, 10, 21), (12, 9, 22), (13, 8, 23), (14, 7, 24)]
    for y, x0, x1 in roof:
        r(d, x0 - 1, y, x1 + 1, y, OL)
    r(d, 10, 9, 21, 9, OL)
    r(d, 6, 15, 25, 15, OL)
    for y, x0, x1 in roof:
        r(d, x0, y, x1, y, IRON_DK)
    r(d, 11, 10, 13, 10, BRASS)
    # 烟囱
    r(d, 19, 7, 23, 13, OL)
    r(d, 20, 8, 22, 13, WOOD)
    r(d, 20, 8, 22, 8, BRASS)
    px(d, 21, 6, STONE)
    px(d, 22, 6, STONE)
    px(d, 22, 5, STONE)
    # 木墙
    r(d, 6, 14, 25, 24, OL)
    r(d, 7, 15, 24, 23, WOOD)
    r(d, 7, 15, 24, 15, BRASS)
    for x in (10, 14, 22):
        px(d, x, 19, IRON_DK)
    # 石基
    r(d, 5, 23, 26, 29, OL)
    r(d, 6, 24, 25, 28, STONE)
    r(d, 6, 24, 25, 24, BRASS)
    r(d, 10, 26, 10, 28, IRON_DK)
    r(d, 16, 25, 16, 28, IRON_DK)
    r(d, 21, 26, 21, 28, IRON_DK)
    r(d, 6, 28, 25, 28, IRON_DK)
    # 窗
    r(d, 8, 16, 13, 21, OL)
    r(d, 9, 17, 12, 20, IRON_DK)
    px(d, 10, 18, EMBER)
    px(d, 11, 18, EMBER)
    px(d, 10, 17, OL)
    px(d, 10, 20, OL)
    # 门
    r(d, 15, 19, 20, 24, OL)
    r(d, 16, 20, 19, 23, IRON_DK)
    px(d, 18, 22, BRASS)
    # 铁砧招牌
    r(d, 14, 15, 21, 18, OL)
    r(d, 16, 16, 19, 16, BRASS)
    r(d, 15, 17, 20, 17, BRASS)
    px(d, 17, 16, IRON_DK)
    return img


# ---------- P2.2 商路（24） ----------
def section_route():
    img, d = canvas(24)
    # 小车
    r(d, 2, 17, 7, 21, OL)
    r(d, 4, 18, 5, 18, WOOD)
    r(d, 3, 19, 6, 19, WOOD)
    px(d, 3, 20, IRON_DK)
    px(d, 6, 20, IRON_DK)
    # 金币
    r(d, 17, 3, 20, 6, OL)
    r(d, 18, 4, 19, 5, BRASS)
    px(d, 18, 4, CREAM)
    # 虚线 2x2
    for sx, sy in [(5, 17), (9, 13), (13, 9)]:
        r(d, sx, sy, sx + 1, sy + 1, BRASS)
    return img


# ---------- P2.3 海运（24） ----------
def section_sea():
    img, d = canvas(24)
    # 船身
    r(d, 3, 16, 10, 20, OL)
    r(d, 4, 17, 9, 18, IRON_DK)
    r(d, 5, 19, 8, 19, IRON_DK)
    r(d, 6, 12, 6, 17, OL)
    # 帆
    sail = [(12, 7, 9), (13, 7, 10), (14, 7, 10), (15, 7, 9), (16, 7, 8)]
    for y, x0, x1 in sail:
        r(d, x0 - 1, y, x1 + 1, y, OL)
    for y, x0, x1 in sail:
        r(d, x0, y, x1, y, CREAM)
    px(d, 9, 13, IRON_DK)
    px(d, 9, 14, IRON_DK)
    # 蓝紫虚线 2x2
    for sx, sy in [(11, 15), (14, 13), (17, 10), (20, 7)]:
        r(d, sx, sy, sx + 1, sy + 1, LANE)
    return img


def audit(img, n, name):
    p = img.load()
    colors = {p[x, y] for y in range(n) for x in range(n) if p[x, y][3] != 0}
    edge = all(p[x, 0][3] == 0 and p[x, n - 1][3] == 0 for x in range(n)) and \
           all(p[0, y][3] == 0 and p[n - 1, y][3] == 0 for y in range(n))
    ok = len(colors) <= 6 and edge
    print(f"{name:24s} {n}x{n} 颜色数={len(colors):2d} 四边透明={edge} {'PASS' if ok else 'FAIL'}")
    return ok


def main():
    jobs = [
        (caravan_marker, 20, MARKERS, "caravan_marker"),
        (caravan_marker_sea, 20, MARKERS, "caravan_marker_sea"),
        (arsenal_workshop, 32, INDUSTRY, "icon_arsenal_workshop"),
        (section_route, 24, TRADE, "section_route"),
        (section_sea, 24, TRADE, "section_sea"),
    ]
    all_ok = True
    for fn, n, folder, name in jobs:
        img = fn()
        all_ok = audit(img, n, name) and all_ok
        os.makedirs(folder, exist_ok=True)
        img.save(os.path.join(folder, name + ".png"))
    print("ALL PASS" if all_ok else "AUDIT FAIL")


if __name__ == "__main__":
    main()
