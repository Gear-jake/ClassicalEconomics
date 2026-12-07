# -*- coding: utf-8 -*-
"""Classical Economics - procedural low-poly map art (numpy + Pillow)."""
import math, os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont
from scipy.ndimage import gaussian_filter

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.dirname(HERE)
FONTP = "C:/Windows/Fonts/"

OCEAN_D = np.array([9, 14, 36], float)
OCEAN_S = np.array([26, 40, 80], float)
NATION = [(34, 96, 140), (74, 56, 130), (150, 106, 40), (30, 116, 96)]
GOLD = (244, 198, 104)
IVORY = (247, 243, 232)


def F(name, size, axes=None, index=0):
    f = ImageFont.truetype(FONTP + name, int(size), index=index)
    if axes is not None:
        f.set_variation_by_axes(list(axes))
    return f


def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3 - 2 * t)


class Noise(object):
    def __init__(self, seed, n=256):
        rng = np.random.default_rng(seed)
        self.g = rng.random((n, n)).astype(np.float32)
        self.n = n

    def sample(self, x, y):
        n = self.n
        x = np.asarray(x, dtype=np.float32); y = np.asarray(y, dtype=np.float32)
        xi = np.floor(x); yi = np.floor(y)
        u = (x - xi); v = (y - yi)
        u = u * u * (3 - 2 * u); v = v * v * (3 - 2 * v)
        xi = xi.astype(np.int64); yi = yi.astype(np.int64)
        x0 = np.mod(xi, n); x1 = np.mod(xi + 1, n)
        y0 = np.mod(yi, n); y1 = np.mod(yi + 1, n)
        g = self.g
        a = g[y0, x0]; b = g[y0, x1]; c = g[y1, x0]; d = g[y1, x1]
        return (a * (1 - u) + b * u) * (1 - v) + (c * (1 - u) + d * u) * v


def fbm(nz, x, y, octaves=4, lac=2.02, gain=0.5):
    tot = None; amp = 0.5; fr = 1.0; norm = 0.0
    for i in range(octaves):
        v = nz.sample(x * fr + i * 13.7, y * fr - i * 7.3) * amp
        tot = v if tot is None else tot + v
        norm += amp; amp *= gain; fr *= lac
    return tot / norm


def make_field(H, W, view, seed):
    span = view["span"]; ar = H / float(W)
    X = (np.arange(W)[None, :] / float(W) - 0.5) * span + view["cx"]
    Y = (np.arange(H)[:, None] / float(H) - 0.5) * span * ar + view["cy"]
    X = np.broadcast_to(X, (H, W)).astype(np.float32).copy()
    Y = np.broadcast_to(Y, (H, W)).astype(np.float32).copy()
    n1 = Noise(seed); n3 = Noise(seed + 202)
    warp = (fbm(n3, X * 1.9 + 7, Y * 1.9 - 3, 3) - 0.5) * 2.0
    base = fbm(n1, X * 1.35 + 0.35 * warp, Y * 1.35 + 0.35 * warp, 6)
    dome = np.exp(-((X - view["mx"]) ** 2 / (2 * view["sx"] ** 2) +
                    (Y - view["my"]) ** 2 / (2 * view["sy"] ** 2)))
    h = base * 1.05 + 0.72 * dome + 0.10 * warp - 0.48
    h = (h - h.mean()) / (h.std() + 1e-6)
    thr = float(np.quantile(h, 1.0 - view.get("cover", 0.46)))
    return X, Y, h.astype(np.float32), thr


def nation_map(X, Y, seeds, seed, soft=0.17):
    nz = Noise(seed + 55)
    nz2 = Noise(seed + 77)
    bx = fbm(nz2, X * 3.4, Y * 3.4, 4) - 0.5
    by = fbm(nz2, X * 3.4 + 19, Y * 3.4 + 7, 4) - 0.5
    wx = X + (fbm(nz, X * 1.7, Y * 1.7, 4) - 0.5) * soft * 2.0 + bx * soft * 0.75
    wy = Y + (fbm(nz, X * 1.7 + 31, Y * 1.7 + 17, 4) - 0.5) * soft * 2.0 + by * soft * 0.75
    ds = [((wx - sx) ** 2 + (wy - sy) ** 2) * w for (sx, sy, w) in seeds]
    return np.argmin(np.stack(ds, 0), 0)


def auto_seeds(X, Y, land, k, seed):
    ys, xs = np.nonzero(land > 0.5)
    if len(xs) == 0:
        return [(-0.2, 0.0, 1.0), (0.2, 0.0, 1.0)]
    if len(xs) > 24000:
        idx = np.random.default_rng(seed).choice(len(xs), 24000, replace=False)
        xs = xs[idx]; ys = ys[idx]
    pts = np.stack([X[ys, xs], Y[ys, xs]], 1).astype(np.float32)
    rng = np.random.default_rng(seed + 9)
    C = [pts[int(rng.integers(len(pts)))]]
    for _ in range(k - 1):
        d = np.min(((pts[:, None, :] - np.array(C)[None, :, :]) ** 2).sum(2), 1)
        C.append(pts[int(np.argmax(d))])
    C = np.array(C, np.float32)
    for _ in range(14):
        lab = np.argmin(((pts[:, None, :] - C[None, :, :]) ** 2).sum(2), 1)
        for i in range(k):
            m = lab == i
            if m.sum() > 0:
                C[i] = pts[m].mean(0)
    C = C[np.argsort(C[:, 0])]
    return [(float(C[i, 0]), float(C[i, 1]), 1.0) for i in range(k)]


def draw_facets(img, X, Y, h, thr, nid, cell, seed, view):
    H, W = h.shape
    rng = np.random.default_rng(seed + 7)
    nx = int(W / cell) + 3; ny = int(H / cell) + 3
    gx, gy = np.meshgrid((np.arange(nx) - 1) * cell, (np.arange(ny) - 1) * cell)
    VX = gx + (rng.random(gx.shape) - 0.5) * cell * 0.95
    VY = gy + (rng.random(gy.shape) - 0.5) * cell * 0.95
    span = view["span"]; ar = H / float(W)
    AX = (VX / W - 0.5) * span + view["cx"]
    AY = (VY / H - 0.5) * span * ar + view["cy"]
    x0 = float(X[0, 0]); dx = float(X[0, 1] - X[0, 0])
    y0 = float(Y[0, 0]); dy = float(Y[1, 0] - Y[0, 0])
    ix = np.clip((AX - x0) / dx, 0, W - 1).astype(np.int32)
    iy = np.clip((AY - y0) / dy, 0, H - 1).astype(np.int32)
    VH = h[iy, ix]; VN = nid[iy, ix]
    d = ImageDraw.Draw(img)
    L = np.array([-0.48, -0.72, 0.62]); L = L / np.linalg.norm(L)
    tris = []
    for j in range(ny - 1):
        for i in range(nx - 1):
            p = [(VX[j, i], VY[j, i]), (VX[j, i + 1], VY[j, i + 1]),
                 (VX[j + 1, i], VY[j + 1, i]), (VX[j + 1, i + 1], VY[j + 1, i + 1])]
            m = [(VH[j, i], VN[j, i]), (VH[j, i + 1], VN[j, i + 1]),
                 (VH[j + 1, i], VN[j + 1, i]), (VH[j + 1, i + 1], VN[j + 1, i + 1])]
            if (i + j) % 2 == 0:
                tris += [([p[0], p[1], p[2]], [m[0], m[1], m[2]]), ([p[1], p[3], p[2]], [m[1], m[3], m[2]])]
            else:
                tris += [([p[0], p[1], p[3]], [m[0], m[1], m[3]]), ([p[0], p[3], p[2]], [m[0], m[3], m[2]])]
    for pts, mv in tris:
        ax = sum(q[0] for q in pts) / 3.0; ay = sum(q[1] for q in pts) / 3.0
        hv0, hv1, hv2 = mv[0][0], mv[1][0], mv[2][0]
        hm = (hv0 + hv1 + hv2) / 3.0
        area = abs((pts[1][0] - pts[0][0]) * (pts[2][1] - pts[0][1]) - (pts[2][0] - pts[0][0]) * (pts[1][1] - pts[0][1]))
        if area < 1.0:
            continue
        ddx = ((pts[1][0] - pts[0][0]) * (hv1 - hv0) + (pts[2][0] - pts[0][0]) * (hv2 - hv0)) / (cell * cell)
        ddy = ((pts[1][1] - pts[0][1]) * (hv1 - hv0) + (pts[2][1] - pts[0][1]) * (hv2 - hv0)) / (cell * cell)
        n = np.array([-ddx * cell * 1.5, -ddy * cell * 1.5, 1.0]); n = n / np.linalg.norm(n)
        sh = max(0.0, float(np.dot(n, L)))
        shade = 0.52 + 0.80 * sh
        ix_c = int(np.clip(ax, 0, W - 1)); iy_c = int(np.clip(ay, 0, H - 1))
        nat = int(nid[iy_c, ix_c])
        if hm > thr:
            elev = float(np.clip((hm - thr) / 2.3, 0.0, 1.0))
            base = np.array(NATION[nat % len(NATION)], float)
            base = base * (0.74 + 0.34 * elev) + np.array([30.0, 24.0, 8.0]) * elev
            jit = (rng.random(3) - 0.5) * 7.0
            col = np.clip(base * shade + jit, 0, 255)
        else:
            dep = float(np.clip((thr - hm) / 2.4, 0.0, 1.0))
            base = OCEAN_D * (1.0 - 0.75 * dep) + OCEAN_S * (0.35 * (1 - dep))
            col = np.clip(base * (0.70 + 0.75 * sh), 0, 255)
        col = (np.round(col / 4.0) * 4.0).clip(0, 255).astype(np.uint8)
        d.polygon(pts, fill=(int(col[0]), int(col[1]), int(col[2])))
    return img


def catmull(pts, n=900):
    P = [pts[0]] + list(pts) + [pts[-1]]
    out = []
    seg = max(8, n // max(1, len(P) - 3))
    for i in range(len(P) - 3):
        p0, p1, p2, p3 = P[i], P[i + 1], P[i + 2], P[i + 3]
        for t in np.linspace(0, 1, seg):
            t2 = t * t; t3 = t2 * t
            x = 0.5 * ((2 * p1[0]) + (-p0[0] + p2[0]) * t + (2 * p0[0] - 5 * p1[0] + 4 * p2[0] - p3[0]) * t2 + (-p0[0] + 3 * p1[0] - 3 * p2[0] + p3[0]) * t3)
            y = 0.5 * ((2 * p1[1]) + (-p0[1] + p2[1]) * t + (2 * p0[1] - 5 * p1[1] + 4 * p2[1] - p3[1]) * t2 + (-p0[1] + 3 * p1[1] - 3 * p2[1] + p3[1]) * t3)
            out.append((x, y))
    return out


def w2p(pt, X, Y):
    return ((pt[0] - float(X[0, 0])) / float(X[0, 1] - X[0, 0]),
            (pt[1] - float(Y[0, 0])) / float(Y[1, 0] - Y[0, 0]))


def render_scene(W, H, view, seed, with_route=True):
    X, Y, h, thr = make_field(H, W, view, seed)
    land = smoothstep(thr - 0.045, thr + 0.045, h)
    if view.get("autoseeds", True):
        seeds = auto_seeds(X, Y, land, view.get("nations", 4), seed)
    else:
        seeds = view["seeds"]
    nid = nation_map(X, Y, seeds, seed)
    if "pal" in view:
        lut = np.array(view["pal"], np.int64)
        nid = lut[nid % len(lut)]
    img = Image.new("RGB", (W, H), (int(OCEAN_D[0]), int(OCEAN_D[1]), int(OCEAN_D[2])))
    img = draw_facets(img, X, Y, h, thr, nid, view.get("cell", W / 58.0), seed, view)
    arr = np.asarray(img).astype(np.float32)
    la = land[..., None]

    # crisp coastline: bright water band just outside the shore
    bl = gaussian_filter(land, W / 260.0)
    out_band = np.clip((bl - land) * 3.4, 0, 1) * (1 - la[..., 0])
    in_band = np.clip((land - gaussian_filter(land, W / 420.0)) * 5.0, 0, 1)
    arr = arr + out_band[..., None] * np.array([30.0, 50.0, 70.0])
    arr = arr + in_band[..., None] * np.array([26.0, 26.0, 20.0])
    shore = np.clip((land - gaussian_filter(land, W / 300.0)) * 4.2, 0, 1)[..., None]
    arr = arr + shore * np.array([64.0, 80.0, 86.0])

    # nation borders: dark ink stroke + thin light core
    b = np.zeros((H, W), np.float32)
    b[:-1, :] += (nid[:-1, :] != nid[1:, :])
    b[:, :-1] += (nid[:, :-1] != nid[:, 1:])
    b = np.clip(b, 0, 1) * np.clip(land * 1.4, 0, 1)
    dark = np.clip(gaussian_filter(b, W / 620.0) * 1.30, 0, 1)[..., None]
    core = np.clip(gaussian_filter(b, W / 1800.0) * 2.05, 0, 1)[..., None]
    warm = np.clip(gaussian_filter(b, W / 360.0) * 0.66, 0, 1)[..., None]
    arr = arr * (1 - 0.62 * dark)
    arr = arr + core * np.array([226.0, 208.0, 170.0])
    arr = arr + warm * np.array([16.0, 11.0, 3.0])
    arr = np.clip(arr, 0, 255)

    path = None
    if with_route and "route" in view:
        arr, path = draw_route(arr, X, Y, land, view, seed)
        arr = draw_caravan(arr, X, Y, land, path, view)
    return arr, X, Y, h, thr, land, nid, path


def draw_route(arr, X, Y, land, view, seed):
    H, W = land.shape
    path = catmull(view["route"], 1600)
    lay = np.zeros((H, W), np.float32)
    step = max(5, int(W / 95.0))
    r = max(1.6, W / 420.0)
    for i, p in enumerate(path):
        if (i // step) % 3 != 0:
            continue
        px, py = w2p(p, X, Y)
        ix, iy = int(px), int(py)
        if not (0 <= ix < W and 0 <= iy < H):
            continue
        if land[iy, ix] < 0.42:
            continue
        ry0 = max(0, int(iy - r - 1)); ry1 = min(H, int(iy + r + 2))
        rx0 = max(0, int(ix - r - 1)); rx1 = min(W, int(ix + r + 2))
        yy, xx = np.mgrid[ry0:ry1, rx0:rx1]
        dd = np.sqrt((xx - px) ** 2 + (yy - py) ** 2)
        lay[ry0:ry1, rx0:rx1] = np.maximum(lay[ry0:ry1, rx0:rx1], np.clip((r - dd) / 1.2, 0, 1))
    gl = gaussian_filter(lay, W / 300.0)[..., None]
    cg = gaussian_filter(lay, W / 1100.0)[..., None]
    arr = arr + cg * np.array([40.0, 26.0, 3.0])
    arr = arr + gl * np.array([70.0, 50.0, 9.0])
    arr = arr + lay[..., None] * np.array([128.0, 100.0, 34.0])
    return np.clip(arr, 0, 255), path


def draw_cities(arr, X, Y, land, view, seed):
    H, W = land.shape
    lay = np.zeros((H, W), np.float32); ring = np.zeros((H, W), np.float32)
    r = max(2.0, W / 260.0)
    for c in view.get("cities", []):
        px, py = w2p(c, X, Y)
        ix, iy = int(px), int(py)
        if not (0 <= ix < W and 0 <= iy < H) or land[iy, ix] < 0.4:
            continue
        y0 = max(0, int(iy - r * 4)); y1 = min(H, int(iy + r * 4))
        x0 = max(0, int(ix - r * 4)); x1 = min(W, int(ix + r * 4))
        yy, xx = np.mgrid[y0:y1, x0:x1]
        dd = np.sqrt((xx - px) ** 2 + (yy - py) ** 2)
        lay[y0:y1, x0:x1] = np.maximum(lay[y0:y1, x0:x1], np.clip((r - dd) / 1.2, 0, 1))
        ring[y0:y1, x0:x1] = np.maximum(ring[y0:y1, x0:x1], np.clip((1.0 - np.abs(dd - r * 2.4) / (r * 0.42)), 0, 1))
    halo = gaussian_filter(ring + lay, W / 120.0)[..., None]
    arr = arr + halo * np.array([70.0, 50.0, 8.0])
    arr = arr + (ring * 0.85)[..., None] * np.array([230.0, 198.0, 130.0])
    arr = arr + lay[..., None] * np.array([120.0, 90.0, 30.0])
    return np.clip(arr, 0, 255)


def draw_caravan(arr, X, Y, land, path, view):
    H, W = land.shape
    best = None
    for frac in view.get("caravan_at", [0.52, 0.46, 0.58, 0.40]):
        p = path[int(len(path) * frac) % len(path)]
        px, py = w2p(p, X, Y)
        ix, iy = int(px), int(py)
        if 0 <= ix < W and 0 <= iy < H and land[iy, ix] > 0.9:
            ok = True
            for k in (-6, 6):
                if not (0 <= ix + k < W) or land[iy, ix + k] < 0.5:
                    ok = False
            if ok:
                best = (px, py); break
    if best is None:
        best = w2p(path[int(len(path) * 0.5)], X, Y)
    px, py = best
    s = W / 420.0
    lay = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(lay)
    # shadow
    sh = Image.new("L", (W, H), 0)
    ds = ImageDraw.Draw(sh)
    ds.ellipse([px - 14 * s, py + 2 * s, px + 20 * s, py + 7 * s], fill=150)
    sh = sh.filter(ImageFilter.GaussianBlur(s * 1.6))
    arr = arr * (1 - np.asarray(sh).astype(np.float32)[..., None] / 255.0 * 0.55)
    for k in range(2):
        ox = px + (k - 0.5) * 11 * s; oy = py
        d.ellipse([ox - 4.0 * s, oy - 1.9 * s, ox + 4.0 * s, oy + 1.9 * s], fill=255)
        d.rectangle([ox - 3.4 * s, oy + 1.2 * s, ox - 2.4 * s, oy + 4.6 * s], fill=255)
        d.rectangle([ox + 2.4 * s, oy + 1.2 * s, ox + 3.4 * s, oy + 4.6 * s], fill=255)
        d.ellipse([ox + 2.6 * s, oy - 3.4 * s, ox + 5.4 * s, oy - 0.8 * s], fill=255)
        d.polygon([(ox - 3.4 * s, oy - 1.6 * s), (ox - 5.0 * s, oy - 3.2 * s), (ox - 3.0 * s, oy - 3.0 * s)], fill=255)
    cx = px + 11 * s
    d.rectangle([cx - 3.6 * s, py - 4.0 * s, cx + 3.6 * s, py + 0.4 * s], fill=255)
    d.ellipse([cx - 3.0 * s, py + 0.2 * s, cx - 0.2 * s, py + 3.4 * s], fill=255)
    d.ellipse([cx + 0.2 * s, py + 0.2 * s, cx + 3.0 * s, py + 3.4 * s], fill=255)
    m = np.asarray(lay).astype(np.float32) / 255.0
    halo = gaussian_filter(m, W / 900.0)[..., None]
    arr = arr + halo * np.array([90.0, 64.0, 10.0])
    arr = arr - m[..., None] * 150.0
    return np.clip(arr, 0, 255)


def bloom(arr, W, amount=0.55):
    lum = arr.mean(2)
    m = np.clip((lum - 138) / 105.0, 0, 1)[..., None]
    g = gaussian_filter(arr * m, W / 110.0)
    return np.clip(arr + g * amount, 0, 255)


def vignette(arr, W, H, strength=0.62):
    ar = H / float(W)
    yy, xx = np.mgrid[0:H, 0:W]
    nx = (xx / W - 0.5) * 2.0; ny = (yy / H - 0.5) * 2.0 / max(ar, 1e-6)
    r = np.sqrt(nx * nx + ny * ny * 0.7)
    v = np.clip(1.0 - strength * np.clip((r - 0.42) / 0.85, 0, 1) ** 1.6, 0.0, 1.0)[..., None]
    return arr * v


def grain(arr, seed, amt=2.2):
    rng = np.random.default_rng(seed)
    return np.clip(arr + rng.normal(0, amt, arr.shape[:2])[..., None], 0, 255)


def grade(arr, contrast=1.10, sat=1.16):
    x = arr / 255.0
    x = np.clip((x - 0.5) * contrast + 0.5, 0, 1)
    lum = x.mean(2, keepdims=True)
    x = np.clip(lum + (x - lum) * sat, 0, 1)
    return x * 255.0


def finish(arr, W, H, seed, bloom_amt=0.55):
    arr = grade(arr)
    arr = bloom(arr, W, bloom_amt)
    arr = vignette(arr, W, H)
    arr = grain(arr, seed)
    return Image.fromarray(arr.astype(np.uint8), "RGB")
