# -*- coding: utf-8 -*-
"""火器批次统一审计：扫描 P0/P1/P2 与 B 手持层全部产物，输出尺寸/色数/边距/alpha。"""
import os
from PIL import Image

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", ".."))

GROUPS = {
    "P0 火器图标 32": [os.path.join("art", "icons", "firearms", f) for f in os.listdir(os.path.join(ROOT, "art", "icons", "firearms")) if f.startswith("icon_") and f.endswith(".png")],
    "P1 商队标记 20": [os.path.join("art", "markers", f) for f in os.listdir(os.path.join(ROOT, "art", "markers")) if f.endswith(".png")],
    "P2 建筑/贸易": [os.path.join("art", "icons", "industry", "icon_arsenal_workshop.png"),
                  os.path.join("art", "icons", "trade", "section_route.png"),
                  os.path.join("art", "icons", "trade", "section_sea.png")],
}
# B 手持层
hb = []
wdir = os.path.join(ROOT, "items", "weapons")
for f in sorted(os.listdir(wdir)):
    p = os.path.join(wdir, f, f.replace("w_", "") + ".png")
    if os.path.exists(os.path.join(ROOT, p)):
        hb.append(p)
GROUPS["B 手持层"] = hb


def audit(rel):
    im = Image.open(os.path.join(ROOT, rel)).convert("RGBA")
    w, h = im.size
    px = im.load()
    op = {px[x, y] for y in range(h) for x in range(w) if px[x, y][3] != 0}
    alpha_disc = {px[x, y][3] for y in range(h) for x in range(w)}
    hard = alpha_disc <= {0, 255}
    edge = all(px[x, 0][3] == 0 and px[x, h - 1][3] == 0 for x in range(w)) and \
           all(px[0, y][3] == 0 and px[w - 1, y][3] == 0 for y in range(h))
    return w, h, len(op), edge, hard


total = 0
all_ok = True
for g, files in GROUPS.items():
    check_edge = not g.startswith("B")
    print(f"\n== {g} ==")
    for rel in sorted(files):
        w, h, nc, edge, hard = audit(rel)
        ok = nc <= 6 and hard and (edge if check_edge else True)
        total += 1
        all_ok = all_ok and ok
        edge_txt = f"边透={edge}" if check_edge else "紧凑画布(无边)"
        print(f"{rel:52s} {w}x{h:<3} 色={nc:2d} {edge_txt} 硬alpha={hard} {'PASS' if ok else 'FAIL'}")
print(f"\n合计 {total} 张；{'ALL PASS' if all_ok else 'HAS FAIL'}")
