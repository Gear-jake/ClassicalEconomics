# -*- coding: utf-8 -*-
"""Compose the Classical Economics workshop cover set: procedural art + typography."""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont
from scipy.ndimage import gaussian_filter
import ceart as A

OUT = A.OUT
INK = (10, 11, 22)
IVORY = (248, 244, 233)
GOLD = (244, 198, 104)

VIEW_COVER = dict(span=1.30, cx=-0.06, cy=-0.02, mx=0.26, my=0.30, sx=0.52, sy=0.44, cover=0.48,
                  nations=4, pal=[0, 1, 2, 3],
                  route=[(-0.34, -0.30), (-0.10, -0.12), (0.22, 0.06), (0.04, 0.30)],
                  cities=[(0.22, 0.02), (0.02, 0.32), (-0.30, -0.26)])
VIEW_BANNER = dict(span=2.10, cx=0.36, cy=0.0, mx=0.22, my=0.06, sx=0.60, sy=0.42, cover=0.44,
                   nations=4, pal=[1, 0, 2, 3],
                   route=[(-0.46, -0.22), (-0.08, -0.04), (0.30, 0.10), (0.04, 0.32)],
                   cities=[(0.30, 0.06), (-0.06, 0.28), (-0.44, -0.20)])
VIEW_THUMB = dict(span=0.92, cx=0.04, cy=0.08, mx=0.22, my=0.26, sx=0.48, sy=0.42, cover=0.50,
                  nations=4, pal=[0, 1, 2, 3],
                  route=[(-0.22, -0.18), (-0.02, -0.02), (0.18, 0.10), (0.02, 0.28)],
                  cities=[(0.18, 0.06), (0.00, 0.28)])


def card_center(cards):
    return (cards[0][0] + cards[0][2] / 2.0, cards[0][1] + cards[0][3] / 2.0)


def glass_cards(arr, W, H, cards, rot, blur_r=None):
    blur_r = blur_r or W / 130.0
    mask = Image.new("L", (W, H), 0)
    md = ImageDraw.Draw(mask)
    for (x, y, cw, ch, r) in cards:
        md.rounded_rectangle([x, y, x + cw, y + ch], radius=r, fill=255)
    mask = mask.rotate(rot, resample=Image.BICUBIC, center=card_center(cards))
    m = np.asarray(mask).astype(np.float32) / 255.0
    m3 = m[..., None]
    bl = gaussian_filter(arr, (blur_r, blur_r, 0))
    arr = arr * (1 - m3) + (bl * 0.62 + np.array([13.0, 17.0, 34.0]) * 0.38) * m3
    edge = np.clip(gaussian_filter(m, W / 500.0) - m, 0, 1)[..., None]
    arr = arr - edge * 22.0
    return arr, mask


def draw_card(img, cards, rot, W, H, scale=1.0):
    lay = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(lay)
    x, y, cw, ch, r = cards[0]
    lw = max(2, int(round(2.2 * scale)))
    d.rounded_rectangle([x, y, x + cw, y + ch], radius=r, outline=(250, 216, 140, 220), width=lw)
    pad = int(cw * 0.075)
    # coin emblem, top right
    cc = int(ch * 0.13)
    cx = x + cw - cc - pad
    cy = y + pad + cc
    d.ellipse([cx - cc, cy - cc, cx + cc, cy + cc], outline=(252, 224, 156, 240), width=lw)
    d.ellipse([cx - cc * 0.30, cy - cc * 0.30, cx + cc * 0.30, cy + cc * 0.30], fill=(250, 210, 124, 215))
    # header underline
    hy = y + int(ch * 0.30)
    d.rectangle([x + pad, hy, x + cw - pad, hy + max(1, int(1.6 * scale))], fill=(240, 206, 128, 130))
    # rows: label bar left, amount bar right
    rows = 4
    top = hy + int(ch * 0.09)
    step = int(ch * 0.135)
    for i in range(rows):
        yy = top + i * step
        d.rounded_rectangle([x + pad, yy, x + pad + int(cw * 0.20), yy + int(ch * 0.045)],
                            radius=2, fill=(214, 200, 168, 105))
        bw = int(cw * (0.22 + 0.10 * ((i * 3 + 1) % 3)))
        d.rounded_rectangle([x + cw - pad - bw, yy, x + cw - pad, yy + int(ch * 0.045)],
                            radius=2, fill=(244, 202, 112, 225))
    # total row
    ty = y + ch - pad - int(ch * 0.055)
    d.rounded_rectangle([x + pad, ty, x + cw - pad, ty + int(ch * 0.055)], radius=2, fill=(250, 216, 132, 240))
    lay = lay.rotate(rot, resample=Image.BICUBIC, center=card_center(cards))
    sh = lay.split()[3].filter(ImageFilter.GaussianBlur(6 * scale)).point(lambda v: int(v * 0.55))
    out = img.convert("RGBA")
    base = Image.new("RGBA", (W, H), (0, 0, 0, 255))
    base.paste((6, 7, 16, 255), (0, 0, W, H))
    out = Image.composite(base, out, sh)
    return Image.alpha_composite(out, lay).convert("RGB")


def build(W, H, view, seed, card=None, rot=-5.0):
    arr, X, Y, h, thr, land, nid, path = A.render_scene(W, H, view, seed)
    arr = A.draw_cities(arr, X, Y, land, view, seed)
    cards = None
    if card:
        cards = [(int(W * a), int(H * b), int(W * c), int(W * d), int(W * e)) for (a, b, c, d, e) in card]
        arr, _ = glass_cards(arr, W, H, cards, rot)
    img = A.finish(arr, W, H, seed)
    if card:
        img = draw_card(img, cards, rot, W, H, W / 512.0)
    return img


# ---------------- typography ----------------
def tf(size, wght=700, wdth=90):
    return A.F("bahnschrift.ttf", size, axes=[wght, wdth])


def zf(size, bold=True):
    return A.F("msyhbd.ttc" if bold else "msyh.ttc", size, index=0)


def track_w(font, s, tr):
    return sum(font.getlength(c) for c in s) + tr * max(0, len(s) - 1)


def stamped(img, xy, s, font, tr, fill, sw, ink=INK, sh_r=6, sh_dy=3, sh_a=0.6):
    W, H = img.size
    mask = Image.new("L", (W, H), 0)
    md = ImageDraw.Draw(mask)
    x, y = xy
    for c in s:
        md.text((x, y), c, font=font, fill=255, anchor="ls")
        x += font.getlength(c) + tr
    sh = np.roll(np.asarray(mask.filter(ImageFilter.GaussianBlur(sh_r))).astype(np.float32) / 255.0, sh_dy, 0) * sh_a
    base = np.asarray(img).astype(np.float32)
    base = base * (1 - sh[..., None]) + np.array(ink, float) * sh[..., None]
    img = Image.fromarray(np.clip(base, 0, 255).astype(np.uint8), "RGB")
    d = ImageDraw.Draw(img)
    x, y = xy
    for c in s:
        d.text((x, y), c, font=font, fill=fill, anchor="ls", stroke_width=int(round(sw)), stroke_fill=ink)
        x += font.getlength(c) + tr
    return img


def scrim(img, spec):
    W, H = img.size
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    acc = np.zeros((H, W), np.float32)
    for (cx, cy, rx, ry, st) in spec:
        d2 = ((xx / W - cx) / rx) ** 2 + ((yy / H - cy) / ry) ** 2
        acc = np.maximum(acc, np.clip(1.0 - d2, 0, 1) ** 1.25 * st)
    acc = np.clip(gaussian_filter(acc, W / 60.0) * 1.05, 0, 1)
    arr = np.asarray(img).astype(np.float32)
    arr = arr * (1 - acc[..., None] * 0.94) + np.array([5.0, 7.0, 16.0]) * (acc[..., None] * 0.94)
    return Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8), "RGB")


def rule(d, x, y, w, h=3, col=GOLD):
    d.rectangle([x, y, x + w, y + h], fill=col)


def band(img, x0, x1, y_top, y_bot, peak=0.7, feather=16.0, soft=8.0):
    """Vertical gradient dark bar: peak alpha at top, 0 at bottom, feathered sides."""
    W, H = img.size
    x0 = max(0, int(x0)); x1 = min(W, int(x1))
    y0 = max(0, int(y_top)); y1 = min(H, int(y_bot))
    if x1 <= x0 or y1 <= y0:
        return img
    yy, xx = np.mgrid[y0:y1, x0:x1].astype(np.float32)
    ty = (yy - y0) / max(1.0, (y1 - y0 - 1))
    a = peak * np.clip(1.0 - ty, 0, 1) ** 0.85
    a = a * np.clip((yy - y0) / soft, 0, 1)
    fx = np.clip(np.minimum(xx - x0, x1 - 1 - xx) / feather, 0, 1)
    a = a * (fx ** 0.75)
    arr = np.asarray(img).astype(np.float32)
    sub = arr[y0:y1, x0:x1]
    arr[y0:y1, x0:x1] = sub * (1 - a[..., None]) + np.array([5.0, 7.0, 16.0]) * a[..., None]
    return Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8), "RGB")


def rel_lum(rgb):
    c = np.clip(np.asarray(rgb, dtype=np.float32) / 255.0, 0, 1)
    c = np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)
    return 0.2126 * c[..., 0] + 0.7152 * c[..., 1] + 0.0722 * c[..., 2]


def text_mask(W, H, s, font, tr, xy):
    m = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(m)
    x, y = xy
    for c in s:
        d.text((x, y), c, font=font, fill=255, anchor="ls")
        x += font.getlength(c) + tr
    return np.asarray(m).astype(np.float32) / 255.0


def measure(bg, mask, fill):
    sel = mask > 0.85
    if int(sel.sum()) == 0:
        return None
    lb = rel_lum(bg[sel][:, :3])
    lt = float(rel_lum(np.array(fill, dtype=np.float32)))
    ratio = lambda a, b: round(float((max(a, b) + 0.05) / (min(a, b) + 0.05)), 2)
    return {"mean": ratio(lt, float(lb.mean())), "worst": ratio(lt, float(np.percentile(lb, 99.0)))}


COVER_CARD = [(0.520, 0.530, 0.340, 0.212, 0.018)]
BANNER_CARD = [(0.660, 0.585, 0.285, 0.175, 0.014)]


def badge(img, s, font, tr, x_right, y_base, pad_x, pad_y, alpha=0.62, scale=1.0):
    W, H = img.size
    w = track_w(font, s, tr)
    asc, desc = font.getmetrics()
    x0 = x_right - w - pad_x * 2
    y0 = y_base - asc - pad_y
    box = [x0, y0, x_right, y_base + desc + pad_y]
    ov = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(ov)
    d.rounded_rectangle(box, radius=(box[3] - box[1]) / 2.0, fill=(11, 13, 26, int(255 * alpha)),
                        outline=(246, 208, 126, 205), width=max(1, int(round(1.4 * scale))))
    img = Image.alpha_composite(img.convert("RGBA"), ov).convert("RGB")
    return stamped(img, (x0 + pad_x, y_base), s, font, tr, (246, 214, 152), max(0.9, 1.1 * scale), sh_a=0.35, sh_r=3 * scale)


def make_cover(zh=False, final=512):
    S = 3
    art = build(final * S, final * S, VIEW_COVER, 20251207, COVER_CARD, -5.0)
    art = art.resize((final, final), Image.LANCZOS)
    art = scrim(art, [(0.10, 0.02, 0.72, 0.62, 1.0), (0.02, 0.28, 0.55, 0.55, 0.6)])
    img = art
    k = final / 512.0
    M = 34 * k
    img = stamped(img, (M, 44 * k), "WORLDBOX MOD", tf(11.6 * k, 600, 92), 3.4 * k, (238, 196, 112), 1.2 * k, sh_a=0.5, sh_r=3 * k)
    ft = tf(70 * k, 700, 90)
    img = stamped(img, (M, 116 * k), "CLASSICAL", ft, 2.4 * k, IVORY, 3.6 * k, sh_r=8 * k, sh_dy=4 * k, sh_a=0.7)
    img = stamped(img, (M, 184 * k), "ECONOMICS", ft, 2.4 * k, IVORY, 3.6 * k, sh_r=8 * k, sh_dy=4 * k, sh_a=0.7)
    d = ImageDraw.Draw(img)
    rule(d, M, 208 * k, 92 * k, 3 * k)
    info = {}
    if zh:
        fsub = zf(20 * k); sub = "\u7ed9 WorldBox \u4e00\u672c\u771f\u8d26"; sub_tr = 1.2 * k
        fz = zf(12.5 * k); tag = "\u8ba4\u9886\u56fd\u5bb6 \u00b7 \u5f81\u7a0e \u00b7 \u8dd1\u5546 \u00b7 \u5bf9\u8d26"; tag_tr = 1.6 * k
    else:
        fsub = tf(19 * k, 430, 98); sub = "A real ledger for WorldBox"; sub_tr = 0.6 * k
    asc, desc = fsub.getmetrics()
    sub_y = 244 * k
    img = band(img, M - 14 * k, M + track_w(fsub, sub, sub_tr) + 14 * k,
               sub_y - asc - 16 * k, sub_y + desc + 22 * k, 0.70, 14 * k)
    tx = None
    if zh:
        asc2, desc2 = fz.getmetrics()
        tx = final - M - track_w(fz, tag, tag_tr)
        img = band(img, tx - 14 * k, final - M + 14 * k,
                   448 * k - asc2 - 12 * k, 448 * k + desc2 + 18 * k, 0.72, 14 * k)
    bg = np.asarray(img).astype(np.float32)
    m1 = text_mask(final, final, sub, fsub, sub_tr, (M, sub_y))
    img = stamped(img, (M, sub_y), sub, fsub, sub_tr, (250, 246, 236), 2.2 * k, sh_r=4 * k)
    info["sub"] = measure(bg, m1, (250, 246, 236))
    if zh:
        m2 = text_mask(final, final, tag, fz, tag_tr, (tx, 448 * k))
        img = stamped(img, (tx, 448 * k), tag, fz, tag_tr, (238, 206, 140), 1.3 * k, sh_a=0.5)
        info["tag"] = measure(bg, m2, (238, 206, 140))
    print("contrast", "zh" if zh else "en", info)
    if zh:
        fb = zf(11.5 * k)
        img = badge(img, "兼容六大模组", fb, 0.8 * k, final - M, 474 * k, 7 * k, 4 * k, 0.62, k)
    else:
        fb = tf(9.6 * k, 560, 96)
        img = badge(img, "SIX MAJOR MODS COMPATIBLE", fb, 2.0 * k, final - M, 474 * k, 8 * k, 4.5 * k, 0.62, k)
    fsig = tf(10.5 * k, 400, 96)
    img = stamped(img, (final - M - track_w(fsig, "Jake", 1.6 * k), 498 * k), "Jake", fsig, 1.6 * k,
                  (208, 202, 190), 1.0 * k, sh_a=0.4)
    p = os.path.join(OUT, "cover_512_zh.png" if zh else "cover_512.png")
    img.save(p)
    return p


def make_banner():
    W, H = 1920, 1080
    img = build(W, H, VIEW_BANNER, 20251211, BANNER_CARD, -6.0)
    img = scrim(img, [(0.06, 0.34, 0.58, 0.86, 1.0), (0.11, 0.605, 0.50, 0.135, 0.92), (0.02, 0.90, 0.40, 0.26, 0.8)])
    M = 112
    img = stamped(img, (M, 156), "WORLDBOX MOD \u00b7 ECONOMY & STATE LAYER", tf(21, 600, 92), 6.2, (238, 196, 112), 1.6, sh_r=6, sh_a=0.55)
    ft = tf(132, 700, 90)
    img = stamped(img, (M, 300), "CLASSICAL", ft, 4.2, IVORY, 6.0, sh_r=15, sh_dy=8, sh_a=0.72)
    img = stamped(img, (M, 448), "ECONOMICS", ft, 4.2, IVORY, 6.0, sh_r=15, sh_dy=8, sh_a=0.72)
    d = ImageDraw.Draw(img)
    rule(d, M, 492, 170, 5)
    img = stamped(img, (M, 560), "A real ledger for WorldBox", tf(36, 430, 98), 1.2, (250, 246, 236), 3.2, sh_r=8, sh_a=0.6)
    items = ["FIVE BOOKS", "PER-CITY TAXES", "VISIBLE CARAVANS", "SMOOTH BORDERS"]
    f = tf(20, 540, 96)
    x = M
    for i, it in enumerate(items):
        img = stamped(img, (x, 668), it, f, 2.4, (246, 220, 158), 1.6, sh_a=0.6, sh_r=5)
        x += track_w(f, it, 2.4) + 22
        if i < len(items) - 1:
            d = ImageDraw.Draw(img)
            d.ellipse([x, 654, x + 6, 660], fill=(206, 168, 92))
            x += 24
    img = badge(img, "SIX MAJOR MODS COMPATIBLE", tf(15, 560, 96), 3.2, W - M, 150, 13, 7, 0.60, 1.0)
    img = stamped(img, (M, 1000), "Jake", tf(19, 400, 96), 2.4, (210, 204, 192), 1.2, sh_a=0.45)
    p = os.path.join(OUT, "banner_16x9.png")
    img.save(p)
    return p


def make_thumb(final=128):
    S = 6
    art = build(final * S, final * S, VIEW_THUMB, 20251207, None)
    art = art.resize((final, final), Image.LANCZOS)
    art = scrim(art, [(0.10, 0.02, 0.86, 0.60, 1.0)])
    img = art
    M = int(round(final * 0.072))
    ft = tf(19.5, 700, 90)
    img = stamped(img, (M, 35), "CLASSICAL", ft, 0.6, IVORY, 1.8, sh_r=3, sh_dy=1, sh_a=0.8)
    img = stamped(img, (M, 56), "ECONOMICS", ft, 0.6, IVORY, 1.8, sh_r=3, sh_dy=1, sh_a=0.8)
    d = ImageDraw.Draw(img)
    rule(d, M, 65, 24, 2)
    p = os.path.join(OUT, "thumb_128.png")
    img.save(p)
    return p


def make_source(size=1024):
    art = build(size, size, VIEW_COVER, 20251207, COVER_CARD, -5.0)
    p = os.path.join(OUT, "cover_source.png")
    art.save(p)
    return p


if __name__ == "__main__":
    what = sys.argv[1] if len(sys.argv) > 1 else "all"
    chk = os.path.join(A.HERE, "_check")
    os.makedirs(chk, exist_ok=True)
    if what in ("all", "source"):
        print("made", make_source())
    if what in ("all", "cover"):
        print("made", make_cover(False))
        print("made", make_cover(True))
        Image.open(os.path.join(OUT, "cover_512.png")).resize((128, 128), Image.LANCZOS).save(os.path.join(chk, "cover512_at128.png"))
    if what in ("all", "banner"):
        print("made", make_banner())
    if what in ("all", "thumb"):
        print("made", make_thumb())
    print("done")
