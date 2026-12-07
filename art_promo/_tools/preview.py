# -*- coding: utf-8 -*-
import sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np
from PIL import Image
import ceart as A

COVER = dict(span=1.02, cx=0.0, cy=0.0, mx=0.30, my=0.26, sx=0.46, sy=0.40, cover=0.50,
             seeds=[(-0.02, 0.02, 1.0), (0.34, 0.30, 1.0), (0.05, 0.42, 1.15), (-0.26, 0.30, 1.3)],
             route=[(-0.12, -0.12), (0.08, 0.06), (0.32, 0.20), (0.16, 0.42)],
             cities=[(0.30, 0.18), (-0.06, -0.02), (0.16, 0.40)])
BANNER = dict(span=1.95, cx=0.14, cy=0.0, mx=0.34, my=0.10, sx=0.55, sy=0.34, cover=0.42,
              seeds=[(-0.05, -0.05, 1.0), (0.42, 0.05, 1.0), (0.18, 0.30, 1.1), (-0.30, 0.16, 1.25)],
              route=[(-0.30, -0.14), (0.02, 0.04), (0.34, 0.12), (0.14, 0.30)],
              cities=[(0.36, 0.10), (-0.26, -0.10), (0.12, 0.26)])
THUMB = dict(COVER); THUMB.update(span=0.66, cx=0.20, cy=0.16, cities=[(0.30, 0.18), (0.16, 0.40)])

def scene(W, H, view, seed, vscale=1.0):
    arr, X, Y, h, thr, land, nid, path = A.render_scene(W, H, view, seed)
    arr = A.draw_cities(arr, X, Y, land, view, seed)
    return A.finish(arr, W, H, seed)

if __name__ == "__main__":
    seed = 20251207
    c = scene(760, 760, COVER, seed)
    b = scene(1000, 563, BANNER, seed + 3)
    t = scene(420, 420, THUMB, seed)
    sheet = Image.new("RGB", (760 + 1000 + 20, 800), (6, 8, 20))
    sheet.paste(c, (0, 20)); sheet.paste(b, (760, 20)); sheet.paste(t, (760 + 260, 610))
    sheet.save(os.path.join(A.HERE, "_prev.png"))
    print("ok")
