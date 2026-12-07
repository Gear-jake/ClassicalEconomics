# -*- coding: utf-8 -*-
"""Classical Economics - workshop overview board: what this mod actually does.

All type is composited with Pillow from system fonts; no image model is involved.
Re-run:  python make_overview.py     (from this directory)
"""
import os
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
ART = os.path.dirname(HERE)
ROOT = os.path.dirname(ART)
SHOTS = os.path.join(ART, "shots")
SRC_BG = os.path.join(ART, "cover_source.png")
SRC_ICON = os.path.join(ROOT, "icon.png")
FONT = "C:/Windows/Fonts/"

INK = (13, 27, 46)
INK_SOFT = (18, 33, 54)
GOLD = (215, 169, 74)
GOLD_HI = (244, 208, 138)
IVORY = (242, 232, 213)
BODY = (198, 187, 166)


def F(name, size, index=0):
    return ImageFont.truetype(FONT + name, int(round(size)), index=index)


def bf(size, wght=700, wdth=92):
    f = F("bahnschrift.ttf", size)
    try:
        f.set_variation_by_axes([float(wght), float(wdth)])
    except Exception:
        pass
    return f


def zf(size, bold=True):
    return F("msyhbd.ttc" if bold else "msyh.ttc", size, 0)


def af(size):
    return F("arial.ttf", size)


def tw(font, s, tr=0.0):
    if not s:
        return 0.0
    w = 0.0
    for ch in s:
        w += font.getlength(ch)
    return w + tr * (len(s) - 1)


def draw_tr(d, x, y, s, font, tr, fill, anchor="lm", stroke=0, stroke_fill=None):
    for ch in s:
        d.text((x, y), ch, font=font, fill=fill, anchor=anchor,
               stroke_width=int(stroke), stroke_fill=stroke_fill)
        x += font.getlength(ch) + tr
    return x


def wrap(font, s, maxw, tr=0.0):
    words = s.split(" ")
    lines = []
    cur = ""
    for wd in words:
        cand = wd if not cur else cur + " " + wd
        if tw(font, cand, tr) <= maxw or not cur:
            cur = cand
        else:
            lines.append(cur)
            cur = wd
    if cur:
        lines.append(cur)
    return lines


def cover_fit(img, W, H):
    w, h = img.size
    s = max(W / float(w), H / float(h))
    nw = int(round(w * s))
    nh = int(round(h * s))
    img = img.resize((nw, nh), Image.LANCZOS)
    lf = (nw - W) // 2
    tp = (nh - H) // 2
    return img.crop((lf, tp, lf + W, tp + H))


def plate(W, H):
    src = Image.open(SRC_BG).convert("RGB")
    src = cover_fit(src, W, H).filter(ImageFilter.GaussianBlur(10))
    a = np.asarray(src).astype(np.float32)
    a = a * 0.40 + np.array(INK, np.float32) * 0.60
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    nx = (xx / float(W) - 0.5) * 2.0
    ny = (yy / float(H) - 0.5) * 2.0
    r = np.sqrt(nx * nx * 0.88 + ny * ny)
    vig = 1.0 - 0.40 * np.clip(r - 0.52, 0, 1.6) ** 1.35
    a = a * np.clip(vig, 0.42, 1.0)[..., None]
    glow = np.exp(-((yy / float(H) - 0.03) ** 2) / 0.006)
    a = a + glow[..., None] * np.array(GOLD, np.float32) * 0.085
    return Image.fromarray(np.clip(a, 0, 255).astype(np.uint8), "RGB").convert("RGBA")


def top_mask(w, h, radius, corners=(True, True, False, False)):
    m = Image.new("L", (w, h), 0)
    ImageDraw.Draw(m).rounded_rectangle([0, 0, w - 1, h - 1], radius=radius,
                                       fill=255, corners=corners)
    return m


def card_base(canvas, rect, radius=16):
    x, y, w, h = rect
    sh = Image.new("RGBA", canvas.size, (0, 0, 0, 0))
    ImageDraw.Draw(sh).rounded_rectangle([x + 2, y + 12, x + w - 2, y + h + 12],
                                         radius=radius, fill=(0, 0, 0, 165))
    canvas.alpha_composite(sh.filter(ImageFilter.GaussianBlur(15)))
    lay = Image.new("RGBA", canvas.size, (0, 0, 0, 0))
    ImageDraw.Draw(lay).rounded_rectangle([x, y, x + w, y + h], radius=radius,
                                          fill=INK_SOFT + (206,))
    return lay


def photo(lay, rect, src, box, radius=16, fade=96, corners=(True, True, False, False), tone=0.88):
    x, y, w, h = rect
    im = Image.open(src).convert("RGB")
    im = im.crop((box[0], box[1], box[0] + box[2], box[1] + box[3]))
    im = cover_fit(im, w, h)
    a = np.asarray(im).astype(np.float32)
    a = a * tone + np.array(INK, np.float32) * (1.0 - tone)
    ramp = np.clip((np.arange(h) - (h - fade)) / float(fade - 1), 0.0, 1.0) ** 1.4
    a = a * (1.0 - ramp[:, None, None]) + np.array(INK_SOFT, np.float32) * ramp[:, None, None]
    im = Image.fromarray(np.clip(a, 0, 255).astype(np.uint8), "RGB")
    lay.paste(im, (x, y), top_mask(w, h, radius, corners))


def compat_art(lay, rect, radius=16):
    x, y, w, h = rect
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    base = np.array([16, 31, 51], np.float32)
    g = np.exp(-(((xx - w * 0.5) / (w * 0.30)) ** 2 + ((yy - h * 0.5) / (h * 0.34)) ** 2))
    arr = base[None, None, :] * np.ones((h, w, 1), np.float32)
    arr = arr * (1.0 - (g * 0.17)[..., None]) + np.array(GOLD, np.float32) * (g * 0.17)[..., None]
    im = Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8), "RGB").convert("RGBA")
    d = ImageDraw.Draw(im)
    n = 6
    cols = 6 if w >= 420 else 3
    rows = (n + cols - 1) // cols
    s = 46.0 if cols == 6 else 40.0
    gp = 22.0 if cols == 6 else 15.0
    tw_all = cols * s + (cols - 1) * gp
    th_all = rows * s + (rows - 1) * gp
    x0 = (w - tw_all) / 2.0
    y0 = (h - th_all) / 2.0
    for i in range(n):
        bx = x0 + (i % cols) * (s + gp)
        by = y0 + (i // cols) * (s + gp)
        cxx = bx + s / 2.0
        cyy = by + s / 2.0
        d.rounded_rectangle([bx, by, bx + s, by + s], radius=10,
                            fill=(13, 27, 46, 235), outline=GOLD + (185,), width=2)
        d.line([cxx - 9, cyy + 1, cxx - 2, cyy + 8, cxx + 10, cyy - 8],
               fill=GOLD_HI + (240,), width=3, joint="curve")
    lay.paste(im, (x, y), top_mask(w, h, radius))


def border(lay, rect, radius=16, alpha=95, width=2):
    x, y, w, h = rect
    ImageDraw.Draw(lay).rounded_rectangle([x, y, x + w, y + h], radius=radius,
                                          outline=GOLD + (alpha,), width=width)


def vlabel(im, cx, bottom, text, font):
    tw_ = int(tw(font, text, 0.0)) + 6
    th_ = int(font.getbbox("Hg")[3] - font.getbbox("Hg")[1]) + 8
    t = Image.new("RGBA", (max(tw_, 1), max(th_, 1)), (0, 0, 0, 0))
    ImageDraw.Draw(t).text((3, th_ / 2.0), text, font=font, fill=IVORY, anchor="lm")
    t = t.rotate(90, expand=True)
    im.alpha_composite(t, (int(cx - t.size[0] / 2.0), int(bottom - t.size[1])))


def tabs_art(lay, rect, radius=16):
    x, y, w, h = rect
    im = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    labels = ["OVERVIEW", "ECONOMY", "CITIES", "POPULATION", "POLICY", "ARMY", "DIPLOMACY"]
    n = len(labels)
    pad = 26 if w >= 420 else 16
    gap = 8 if w >= 420 else 6
    cw = (w - 2 * pad - (n - 1) * gap) / float(n)
    base = h - (32 if w >= 420 else 26)
    tall_ = [96, 108, 100, 118, 104, 92, 112]
    narrow = w < 420
    head = 76 if narrow else 22
    k = max(0.4, (base - head) / 118.0)
    for i, lb in enumerate(labels):
        bx = pad + i * (cw + gap)
        bh = tall_[i] * k
        a = 118 + 24 * (i % 3)
        d.rounded_rectangle([bx, base - bh, bx + cw, base], radius=4, fill=GOLD + (a,))
        d.rounded_rectangle([bx, base - bh, bx + cw, base - bh + 3], radius=2, fill=GOLD_HI + (150,))
        if narrow:
            vlabel(im, bx + cw / 2.0, base - bh - 8, lb, bf(8.4, 620, 100))
        else:
            f = bf(9.4, 620, 100)
            ww = tw(f, lb, 0.3)
            if ww > cw - 6:
                f = bf(9.4 * (cw - 6) / ww, 620, 100)
                ww = tw(f, lb, 0.3)
            draw_tr(d, bx + (cw - ww) / 2.0, base - bh - 13, lb, f, 0.3, IVORY)
    d.rounded_rectangle([pad, h - 18, w - pad, h - 13], radius=3, fill=GOLD + (60,))
    d.rounded_rectangle([pad, h - 18, pad + (w - 2 * pad) * 0.84, h - 13], radius=3,
                        fill=GOLD_HI + (225,))
    lay.paste(im, (x, y), top_mask(w, h, radius))


def tax_art(lay, rect, radius=16):
    x, y, w, h = rect
    im = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    pct = [5, 8, 15, 20]
    names = ["NOBLES", "SOLDIERS", "CITIZENS", "COMMONERS"]
    cy = [0.42, 0.26, 0.48, 0.32]
    th = [3, 4, 5, 7]
    for i in range(4):
        cxx = w * (0.155 + 0.232 * i)
        f = af(max(13, min(int(h * 0.17), int(w * 0.062))))
        d.text((cxx, h * cy[i]), str(pct[i]) + "%", font=f, fill=GOLD_HI, anchor="mm")
        bw = min(w * (0.09 + 0.008 * pct[i]), w * 0.20)
        by = h * cy[i] + h * 0.15
        d.rounded_rectangle([cxx - bw / 2.0, by, cxx + bw / 2.0, by + th[i]], radius=2,
                            fill=GOLD + (215,))
        lf = bf(max(7.2, min(h * 0.052, w * 0.021)), 620, 100)
        ww = tw(lf, names[i], 0.25)
        draw_tr(d, cxx - ww / 2.0, by + h * 0.115, names[i], lf, 0.25, BODY)
    lay.paste(im, (x, y), top_mask(w, h, radius))


def crest(canvas, cxp, top, size):
    ic = Image.open(SRC_ICON).convert("RGBA")
    ic = ic.resize((size, size), Image.NEAREST)
    canvas.alpha_composite(ic, (int(cxp - size / 2), int(top)))


def keycap(d, x, cy, size, label):
    d.rounded_rectangle([x, cy - size / 2.0, x + size, cy + size / 2.0], radius=9,
                        fill=(13, 27, 46, 235), outline=GOLD + (215,), width=2)
    f = bf(size * 0.56, 700, 92)
    d.text((x + size / 2.0, cy + 1), label, font=f, fill=GOLD_HI, anchor="mm")


BLOCKS_EN = [
    ("Five books, one ledger",
     "Every coin moves through one ledger, audited each year.",
     ("ledger", (145, 236, 425, 130), (150, 166, 300, 200))),
    ("Seven-page kingdom panel",
     "Overview, economy, cities, people, policy, army, diplomacy.",
     ("tabs", None, None)),
    ("Four-estate tax per city",
     "Tax nobles, soldiers, citizens, commoners. City by city.",
     ("taxs", None, None)),
    ("Caravans you can watch",
     "Real caravans haul goods between cities and come back.",
     ("map", (860, 560, 1000, 303), (1560, 610, 300, 200))),
    ("Smooth province borders",
     "Province edges fade smoothly instead of stair-stepping.",
     ("map", (1180, 720, 1000, 303), (990, 560, 300, 200))),
    ("Six major mods compatible",
     "Six big mods supported. We yield first, keep the ledger.",
     ("compat", None, None)),
]

BLOCKS_ZH = [
    ("五本账一本账本", "每笔钱走同一本账，年底自动对账。",
     ("ledger", (145, 268, 425, 130), (130, 250, 300, 200))),
    ("七页王国面板", "概况到外交七页，一窗看全一国。",
     ("panel", (500, 18, 575, 175), (610, 14, 300, 190))),
    ("逐城四阶层税", "贵族士兵市民平民，各城单拉税率。",
     ("tax", (496, 272, 505, 154), (517, 258, 486, 316), 54)),
    ("看得见的商队", "商队真跑图，带货去，结算完回程。",
     ("map", (1490, 640, 660, 200), (1560, 610, 300, 200))),
    ("平滑边境", "省界不再是锯齿，接缝自然过渡。",
     ("map", (930, 600, 660, 200), (990, 560, 300, 200))),
    ("兼容六大模组", "冲突处主动让位，账本遗产保留。",
     ("compat", None, None)),
]


def shot(kind):
    return os.path.join(SHOTS, {
        "ledger": "07-ledger-audit.png",
        "panel": "02-kingdom-panel.png",
        "tax": "03-economy.png",
        "map": "01-overview.png",
    }[kind])


def draw_card(canvas, rect, idx, title, line, media, lang, rounds=700):
    x, y, w, h = rect
    lay = card_base(canvas, rect)
    img_h = 180
    kind, box = media[0], media[1]
    if kind == "compat":
        compat_art(lay, (x, y, w, img_h))
    elif kind == "tabs":
        tabs_art(lay, (x, y, w, img_h))
    elif kind == "taxs":
        tax_art(lay, (x, y, w, img_h))
    else:
        fade = media[3] if len(media) > 3 else 96
        tone = 0.74 if (kind == "map" and lang == "en") else 0.88
        photo(lay, (x, y, w, img_h), shot(kind), box, fade=fade, tone=tone)
    border(lay, rect)
    canvas.alpha_composite(lay)

    d = ImageDraw.Draw(canvas)
    pad = 30
    ix = x + pad
    num_f = af(19)
    num_s = "%02d" % (idx + 1)
    nw = tw(num_f, num_s, 1.6)
    draw_tr(d, ix, y + img_h + 32, num_s, num_f, 1.6, GOLD)
    tx = ix + nw + 16
    if lang == "en":
        tf_ = bf(31, 680, 96)
        d.text((tx, y + img_h + 32), title, font=tf_, fill=IVORY, anchor="lm")
        body_f = af(22)
        lines = wrap(body_f, line, w - 2 * pad, 0.2)
        while tw(body_f, max(lines, key=len), 0.0) > (w - 2 * pad) and body_f.size > 17:
            body_f = af(body_f.size - 1)
            lines = wrap(body_f, line, w - 2 * pad, 0.2)
        ly = y + img_h + 76
        step = 33
    else:
        tf_ = zf(33)
        draw_tr(d, tx, y + img_h + 32, title, tf_, 1.5, IVORY)
        body_f = zf(22, False)
        lines = wrap(body_f, line, w - 2 * pad, 0.6)
        ly = y + img_h + 78
        step = 34
    for i, ln in enumerate(lines):
        if lang == "en":
            d.text((ix, ly + i * step), ln, font=body_f, fill=BODY, anchor="lm")
        else:
            draw_tr(d, ix, ly + i * step, ln, body_f, 0.6, BODY)
    return {"idx": idx + 1, "title": title, "chars": len(line),
            "title_chars": len(title), "lines": len(lines),
            "line_w": round(max(tw(body_f, l, 0.0) for l in lines), 1),
            "box": w - 2 * pad}


def footer(canvas, cy, lang):
    d = ImageDraw.Draw(canvas)
    if lang == "en":
        f = bf(30, 640, 100)
        text = "to claim a kingdom"
    else:
        f = zf(30)
        text = "认领一个国家"
    tw_ = tw(f, text, 1.2)
    ks = 46
    total = ks + 18 + tw_
    x = (canvas.size[0] - total) / 2.0
    keycap(d, x, cy, ks, "K")
    if lang == "en":
        d.text((x + ks + 18, cy), text, font=f, fill=IVORY, anchor="lm")
    else:
        draw_tr(d, x + ks + 18, cy, text, f, 1.2, IVORY)


def wide(lang, blocks, out_name, W=1920, H=1080):
    canvas = plate(W, H)
    d = ImageDraw.Draw(canvas)
    crest(canvas, W / 2.0, 34, 56)
    d = ImageDraw.Draw(canvas)
    if lang == "en":
        tf_ = bf(64, 700, 94)
        s = "WHAT THIS MOD ACTUALLY DOES"
        w_ = tw(tf_, s, 3.4)
        draw_tr(d, (W - w_) / 2.0, 132, s, tf_, 3.4, IVORY, stroke=1, stroke_fill=(8, 14, 26))
    else:
        tf_ = zf(60)
        s = "这个模组到底做了什么"
        w_ = tw(tf_, s, 5.0)
        draw_tr(d, (W - w_) / 2.0, 134, s, tf_, 5.0, IVORY)
    d.rectangle([W / 2.0 - 130, 186, W / 2.0 + 130, 189], fill=GOLD + (170,))

    margin, gut = 96, 36
    cw = (W - 2 * margin - 2 * gut) // 3
    ch = 344
    y0 = 238
    stats = []
    for i, (title, line, media) in enumerate(blocks):
        cx = margin + (i % 3) * (cw + gut)
        cy = y0 + (i // 3) * (ch + gut)
        stats.append(draw_card(canvas, (cx, cy, cw, ch), i, title, line, media, lang))
    footer(canvas, 1012, lang)
    out = os.path.join(HERE, out_name)
    canvas.convert("RGB").save(out, "PNG")
    return out, stats


def tall(blocks, out_name, W=1080, H=1920):
    canvas = plate(W, H)
    d = ImageDraw.Draw(canvas)
    crest(canvas, W / 2.0, 96, 64)
    d = ImageDraw.Draw(canvas)
    tf_ = bf(60, 700, 94)
    s1 = "WHAT THIS MOD"
    s2 = "ACTUALLY DOES"
    w1 = tw(tf_, s1, 3.2)
    w2 = tw(tf_, s2, 3.2)
    draw_tr(d, (W - w1) / 2.0, 224, s1, tf_, 3.2, IVORY, stroke=1, stroke_fill=(8, 14, 26))
    draw_tr(d, (W - w2) / 2.0, 300, s2, tf_, 3.2, IVORY, stroke=1, stroke_fill=(8, 14, 26))
    d.rectangle([W / 2.0 - 110, 352, W / 2.0 + 110, 355], fill=GOLD + (170,))

    margin = 56
    cw = W - 2 * margin
    ch = 200
    y0 = 396
    stats = []
    for i, (title, line, media) in enumerate(blocks):
        cy = y0 + i * (ch + 22)
        x = margin
        lay = card_base(canvas, (x, cy, cw, ch))
        kind = media[0]
        box = media[2] if (len(media) > 2 and media[2]) else media[1]
        if kind == "compat":
            compat_art(lay, (x, cy, 300, ch))
        elif kind == "tabs":
            tabs_art(lay, (x, cy, 300, ch))
        elif kind == "taxs":
            tax_art(lay, (x, cy, 300, ch))
        else:
            photo(lay, (x, cy, 300, ch), shot(kind), box, radius=16, fade=84,
                  corners=(True, False, False, True),
                  tone=(0.74 if kind == "map" else 0.88))
        ImageDraw.Draw(lay).line([x + 300, cy + 16, x + 300, cy + ch - 16], fill=GOLD + (110,), width=2)
        border(lay, (x, cy, cw, ch))
        canvas.alpha_composite(lay)

        dd = ImageDraw.Draw(canvas)
        num_f = af(19)
        num_s = "%02d" % (i + 1)
        dd.text((x + 332, cy + 76), num_s, font=num_f, fill=GOLD, anchor="lm")
        tt = bf(30, 680, 96)
        dd.text((x + 396, cy + 76), title, font=tt, fill=IVORY, anchor="lm")
        body_f = af(22)
        lines = wrap(body_f, line, cw - 332 - 40, 0.2)
        for j, ln in enumerate(lines):
            dd.text((x + 332, cy + 126 + j * 33), ln, font=body_f, fill=BODY, anchor="lm")
        stats.append({"idx": i + 1, "title": title, "chars": len(line),
                      "lines": len(lines), "box": cw - 332 - 40})
    footer(canvas, 1804, "en")
    out = os.path.join(HERE, out_name)
    canvas.convert("RGB").save(out, "PNG")
    return out, stats


def main():
    o1, s1 = wide("en", BLOCKS_EN, "overview_en.png")
    o2, s2 = wide("zh", BLOCKS_ZH, "overview_zh.png")
    o3, s3 = tall(BLOCKS_EN, "overview_tall_en.png")
    for tag, stats in (("EN", s1), ("ZH", s2), ("TALL", s3)):
        for st in stats:
            print("%s %02d ch=%3d lines=%d title=%2d w=%6.1f/%6.1f  %s" % (
                tag, st["idx"], st["chars"], st["lines"],
                st.get("title_chars", 0), st["line_w"] if "line_w" in st else 0.0,
                st["box"], st["title"]))
    print("wrote", o1, os.path.getsize(o1))
    print("wrote", o2, os.path.getsize(o2))
    print("wrote", o3, os.path.getsize(o3))


if __name__ == "__main__":
    main()
