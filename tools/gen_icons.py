#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
【W6.2 · 2026-10-18】侧栏图标生成器（可复现）

为什么自己画：现有 Icons/ 只有 10 个图标（bell/coin/collect/crown/flame/ledger/nation/
phase_boom/shield/trash），侧栏 v2 要图标化大按钮，缺 内阁/城市/王国/重置/设置/箭头 六个。
风格对齐现有图标（128×128、透明底、金橙配色 #FFAA55 主色 + #FFFFAA 高光 + 深色描边）。

用法：python tools/gen_icons.py [输出目录]     默认输出到 <repo>/Icons
生成后由 tools/Test-SideBarIcons.ps1 校验存在性与尺寸。
"""
import os
import sys

from PIL import Image, ImageDraw

SS = 4                      # 超采样倍数（512 → 128，边缘更干净）
SIZE = 128
BIG = SIZE * SS

GOLD = (255, 170, 85, 255)          # 主色（对齐 crown.png）
GOLD_HI = (255, 255, 170, 255)      # 高光（对齐 ledger.png）
DARK = (0, 0, 0, 230)               # 描边
OUTLINE = 3 * SS                    # 描边宽度


def new_canvas():
    im = Image.new("RGBA", (BIG, BIG), (0, 0, 0, 0))
    return im, ImageDraw.Draw(im)


def save(im, out_dir, name):
    im = im.resize((SIZE, SIZE), Image.LANCZOS)
    path = os.path.join(out_dir, name + ".png")
    im.save(path, "PNG")
    return path


def icon_cabinet(d):
    """内阁：卷轴 + 印玺（政府文书感）。"""
    d.rounded_rectangle([30 * SS, 24 * SS, 98 * SS, 104 * SS], radius=8 * SS,
                        fill=GOLD, outline=DARK, width=OUTLINE)
    for y in (44, 60, 76):
        d.line([44 * SS, y * SS, 84 * SS, y * SS], fill=GOLD_HI, width=5 * SS)
    d.ellipse([70 * SS, 74 * SS, 100 * SS, 104 * SS], fill=GOLD_HI, outline=DARK, width=OUTLINE)
    d.ellipse([78 * SS, 82 * SS, 92 * SS, 96 * SS], fill=GOLD, outline=DARK, width=2 * SS)


def icon_city(d):
    """城市面板：三座塔楼 + 城垛。"""
    d.rectangle([24 * SS, 62 * SS, 52 * SS, 106 * SS], fill=GOLD, outline=DARK, width=OUTLINE)
    d.rectangle([52 * SS, 40 * SS, 78 * SS, 106 * SS], fill=GOLD_HI, outline=DARK, width=OUTLINE)
    d.rectangle([78 * SS, 72 * SS, 104 * SS, 106 * SS], fill=GOLD, outline=DARK, width=OUTLINE)
    for x in (30, 42):                       # 左塔窗
        d.rectangle([x * SS, 74 * SS, (x + 7) * SS, 84 * SS], fill=DARK)
    for x in (58, 68):                       # 中塔窗
        d.rectangle([x * SS, 52 * SS, (x + 8) * SS, 62 * SS], fill=DARK)
    d.rectangle([62 * SS, 84 * SS, 72 * SS, 106 * SS], fill=DARK)   # 中塔门
    for x in (84, 94):                       # 右塔窗
        d.rectangle([x * SS, 82 * SS, (x + 6) * SS, 90 * SS], fill=DARK)


def icon_kingdom(d):
    """王国面板：旗杆 + 三角旗。"""
    d.rectangle([30 * SS, 22 * SS, 38 * SS, 108 * SS], fill=GOLD, outline=DARK, width=OUTLINE)
    d.polygon([(38 * SS, 26 * SS), (100 * SS, 44 * SS), (38 * SS, 66 * SS)],
              fill=GOLD_HI, outline=DARK)
    d.ellipse([22 * SS, 100 * SS, 46 * SS, 114 * SS], fill=GOLD, outline=DARK, width=OUTLINE)


def icon_reset(d):
    """重置布局：环形箭头。"""
    d.arc([28 * SS, 28 * SS, 100 * SS, 100 * SS], start=40, end=320,
          fill=GOLD, width=12 * SS)
    d.polygon([(96 * SS, 20 * SS), (118 * SS, 46 * SS), (84 * SS, 48 * SS)], fill=GOLD_HI, outline=DARK)


def icon_settings(d):
    """设置：齿轮。"""
    cx, cy, r = 64 * SS, 64 * SS, 30 * SS
    import math
    for i in range(8):
        a = math.radians(i * 45)
        x0 = cx + math.cos(a) * (r + 12 * SS)
        y0 = cy + math.sin(a) * (r + 12 * SS)
        d.line([cx + math.cos(a) * (r - 6 * SS), cy + math.sin(a) * (r - 6 * SS), x0, y0],
               fill=GOLD, width=14 * SS)
    d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=GOLD, outline=DARK, width=OUTLINE)
    d.ellipse([cx - 12 * SS, cy - 12 * SS, cx + 12 * SS, cy + 12 * SS],
              fill=(0, 0, 0, 0), outline=GOLD_HI, width=7 * SS)


def icon_chevron(d):
    """折叠箭头（指向左：收起方向）。"""
    d.polygon([(84 * SS, 24 * SS), (84 * SS, 104 * SS), (36 * SS, 64 * SS)],
              fill=GOLD, outline=DARK)


def icon_chevron_right(d):
    """展开箭头（指向右：展开方向）。"""
    d.polygon([(44 * SS, 24 * SS), (44 * SS, 104 * SS), (92 * SS, 64 * SS)],
              fill=GOLD, outline=DARK)


def icon_controlmap(d):
    """控制力地图：地图底板 + 三段控制力色带（低红/中黄/高绿）。

    色带用的就是 UI/ControlMapOverlay.ColorFor 的三档色，保证"图标=图例=地图"一致。
    """
    # 地图底板（圆角方块 + 描边）
    d.rounded_rectangle([16 * SS, 20 * SS, 112 * SS, 96 * SS], radius=10 * SS,
                        fill=(40, 44, 60, 255), outline=DARK, width=OUTLINE)
    # 地形网格线（示意"地图"）
    for i in range(1, 3):
        x = 16 * SS + i * 32 * SS
        d.line([x, 20 * SS, x, 96 * SS], fill=(90, 96, 118, 255), width=2 * SS)
    y = 20 * SS + 38 * SS
    d.line([16 * SS, y, 112 * SS, y], fill=(90, 96, 118, 255), width=2 * SS)
    # 三段控制力色带
    bands = [((230, 64, 51, 255), 24 * SS, 50 * SS),
             ((242, 199, 64, 255), 50 * SS, 76 * SS),
             ((89, 217, 107, 255), 76 * SS, 108 * SS)]
    for color, x0, x1 in bands:
        d.rectangle([x0, 30 * SS, x1, 46 * SS], fill=color, outline=DARK, width=2 * SS)
    # 金色边框强调（对齐其它图标的主色）
    d.rounded_rectangle([16 * SS, 20 * SS, 112 * SS, 96 * SS], radius=10 * SS,
                        outline=GOLD, width=4 * SS)

ICONS = {
    "cabinet": icon_cabinet,
    "city": icon_city,
    "kingdom": icon_kingdom,
    "reset": icon_reset,
    "settings": icon_settings,
    "chevron": icon_chevron,
    "chevron_right": icon_chevron_right,
    "controlmap": icon_controlmap,
}


def main():
    out_dir = sys.argv[1] if len(sys.argv) > 1 else os.path.join(
        os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "Icons")
    os.makedirs(out_dir, exist_ok=True)
    for name, fn in ICONS.items():
        im, d = new_canvas()
        fn(d)
        p = save(im, out_dir, name)
        print("生成 %s  (%d 字节)" % (p, os.path.getsize(p)))


if __name__ == "__main__":
    main()
