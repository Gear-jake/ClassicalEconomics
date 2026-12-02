# -*- coding: utf-8 -*-
"""
B 手持层：由 32px A 层 Nearest 缩到长边 9~11，归并到 轮廓+木+铁+暗铁 4 色阶，
去孤立噪点，枪口补 1px 黄铜亮边，输出紧凑画布到 items/weapons/w_tech_<id>/<id>.png。
"""
import os
from PIL import Image

OL      = (26, 21, 18, 255)
IRON    = (110, 116, 128, 255)
IRON_DK = (58, 63, 71, 255)
WOOD    = (122, 82, 48, 255)
BRASS   = (198, 158, 92, 255)

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
OUTBASE = os.path.join(ROOT, "items", "weapons")

# 缩并映射：黄铜并入铁、余烬并入暗铁
MERGE = {
    OL: OL, WOOD: WOOD, IRON: IRON, IRON_DK: IRON_DK,
    (198, 158, 92, 255): IRON,
    (168, 40, 36, 255): IRON_DK,
}

# id -> 目标宽（长边）
TARGETS = {
    "tech_hand_cannon": 11,
    "tech_arquebus": 11,
    "tech_long_musket": 12,
    "tech_pistol": 9,
    "tech_flintlock": 11,
    "tech_carbine": 10,
    "tech_rifle": 12,
}


def downsample(wid):
    src = Image.open(os.path.join(HERE, "icon_" + wid + ".png")).convert("RGBA")
    bbox = src.getbbox()
    src = src.crop(bbox)
    tw = TARGETS[wid]
    th = max(1, round(src.height * tw / src.width))
    small = src.resize((tw, th), Image.Resampling.NEAREST)
    p = small.load()
    # 色阶归并
    for y in range(th):
        for x in range(tw):
            c = p[x, y]
            if c[3] != 0:
                p[x, y] = MERGE.get(c, c)
    # 去孤立点（迭代两次）
    for _ in range(2):
        kill = []
        for y in range(th):
            for x in range(tw):
                if p[x, y][3] == 0:
                    continue
                has_n = False
                for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                    nx, ny = x + dx, y + dy
                    if 0 <= nx < tw and 0 <= ny < th and p[nx, ny][3] != 0:
                        has_n = True
                        break
                if not has_n:
                    kill.append((x, y))
        for x, y in kill:
            p[x, y] = (0, 0, 0, 0)
    # 枪口亮边：最右非透明列中的金属像素设黄铜
    for x in range(tw - 1, -1, -1):
        col = [y for y in range(th) if p[x, y][3] != 0]
        if col:
            for y in col:
                if p[x, y] in (IRON, IRON_DK):
                    p[x, y] = BRASS
            break
    # 裁掉可能新出现的空列/空行，得到紧凑画布
    final = small.crop(small.getbbox())
    return final


def main():
    results = {}
    for wid in TARGETS:
        img = downsample(wid)
        folder = os.path.join(OUTBASE, "w_" + wid)
        os.makedirs(folder, exist_ok=True)
        img.save(os.path.join(folder, wid + ".png"))
        colors = {img.load()[x, y] for y in range(img.height) for x in range(img.width)}
        results[wid] = (img.size, len(colors))
        print(f"w_{wid:18s} 尺寸={img.size} 色数={len(colors)}")
    return results


if __name__ == "__main__":
    main()
