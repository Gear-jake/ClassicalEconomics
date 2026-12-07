

# ------------------------------------------------------------- 图像工具
def cover_fit(img, tw, th, fx=0.5, fy=0.5):
    iw, ih = img.size
    s = max(tw / iw, th / ih)
    im = img.resize((int(math.ceil(iw * s)), int(math.ceil(ih * s))), LANC)
    x = int((im.width - tw) * fx)
    y = int((im.height - th) * fy)
    return im.crop((x, y, x + tw, y + th))


VIG = None


def vignette():
    global VIG
    if VIG is None:
        yy, xx = np.mgrid[0:SH, 0:SW].astype(np.float32)
        rx = (xx - SW / 2) / (SW / 2)
        ry = (yy - SH / 2) / (SH / 2)
        r = np.sqrt(rx * rx + ry * ry) / math.sqrt(2)
        VIG = (1.0 - 0.50 * np.clip((r - 0.30) / 0.70, 0, 1) ** 1.5)[:, :, None]
    return VIG


SRC = {}


def load_src():
    if SRC:
        return SRC
    SRC["ov"] = Image.open(SHOTS / "01-overview.png").convert("RGB")
    SRC["zo"] = Image.open(SHOTS / "01b-map-zoomout.png").convert("RGB")
    SRC["kb"] = Image.open(SHOTS / "02-kingdom-panel.png").convert("RGB")
    SRC["eco"] = Image.open(SHOTS / "03-economy.png").convert("RGB")
    SRC["led"] = Image.open(SHOTS / "07-ledger-audit.png").convert("RGB")
    SRC["pol"] = Image.open(SHOTS2 / "14-policy-page.png").convert("RGB")
    SRC["brd"] = Image.open(ART / "overview" / "overview_zh.png").convert("RGB")
    SRC["cov"] = Image.open(ART / "cover_source.png").convert("RGB")
    return SRC


def _base(kind, blur, dark, sat, fx, fy):
    s = load_src()
    if kind == "map":
        src = s["ov"].crop((380, 60, 2560, 1290))
    elif kind == "zoom":
        src = s["zo"].crop((150, 170, 2440, 1230))
    elif kind == "pol":
        src = s["pol"]
    else:
        src = s["cov"]
    b = cover_fit(src, SW, SH, fx, fy).filter(ImageFilter.GaussianBlur(blur))
    a = np.asarray(b).astype(np.float32)
    g = a.mean(axis=2, keepdims=True)
    a = g + (a - g) * sat
    a = a * dark * vignette()
    return Image.fromarray(np.clip(a, 0, 255).astype(np.uint8), "RGB").convert("RGBA")


_BG = {}


def backdrop(kind, blur=16, dark=0.36, sat=0.55, fx=0.5, fy=0.45):
    key = (kind, blur, dark, sat, fx, fy)
    if key not in _BG:
        _BG[key] = _base(kind, blur, dark, sat, fx, fy)
    return _BG[key]


def card(src, screen_h, rect=None, gain=1.0):
    im = src if rect is None else src.crop(rect)
    th = int(round(screen_h * SS))
    s = th / im.height
    c = im.convert("RGB").resize((max(1, int(round(im.width * s))), th), LANC)
    if gain != 1.0:
        g = np.asarray(c).astype(np.float32) * gain
        c = Image.fromarray(np.clip(g, 0, 255).astype(np.uint8), "RGB")
    sharp = 60 + int(max(0.0, s - 1.0) * 55)
    c = c.filter(ImageFilter.UnsharpMask(radius=1.3, percent=min(sharp, 175), threshold=2))
    return c.convert("RGBA")


def place(stage, c, cx, cy, border=True):
    x = int(cx * SW - c.width / 2)
    y = int(cy * SH - c.height / 2)
    pad = 90
    m = Image.new("L", (c.width + pad * 2, c.height + pad * 2), 0)
    ImageDraw.Draw(m).rectangle((pad, pad, pad + c.width, pad + c.height), fill=195)
    m = m.filter(ImageFilter.GaussianBlur(34))
    lay = Image.new("RGBA", m.size, (0, 0, 0, 0))
    lay.putalpha(m)
    stage.alpha_composite(lay, (x - pad, y - pad))
    stage.alpha_composite(c, (x, y))
    if border:
        b = Image.new("RGBA", (c.width + 2, c.height + 2), (0, 0, 0, 0))
        ImageDraw.Draw(b).rectangle((0, 0, c.width + 1, c.height + 1),
                                    outline=(232, 198, 122, 62), width=2)
        stage.alpha_composite(b, (x - 1, y - 1))
    return (x, y, c.width, c.height)


def cam_box(z, cx, cy):
    cw, ch = SW / z, SH / z
    x0 = max(0.0, min(SW - cw, cx * SW - cw / 2))
    y0 = max(0.0, min(SH - ch, cy * SH - ch / 2))
    return x0, y0, cw, ch


def camera(stage, z, cx, cy):
    x0, y0, cw, ch = cam_box(z, cx, cy)
    box = (int(round(x0)), int(round(y0)), int(round(x0 + cw)), int(round(y0 + ch)))
    return stage.crop(box).resize((W, H), LANC)


def ease(u):
    u = max(0.0, min(1.0, u))
    return 0.5 - 0.5 * math.cos(math.pi * u)


def fade(img, a):
    if a >= 0.999:
        return img
    im = img.copy()
    im.putalpha(im.getchannel("A").point(lambda v: int(v * a)))
    return im


def draw_sp(d, xy, text, font, fill, sp=0.0):
    x, y = xy
    for ch in text:
        d.text((x, y), ch, font=font, fill=fill)
        x += d.textlength(ch, font=font) + sp


def sp_w(d, text, font, sp):
    return sum(d.textlength(c, font=font) for c in text) + sp * max(0, len(text) - 1)


def layer_frame():
    return Image.new("RGBA", (W, H), (0, 0, 0, 0))


# --------------------------------------------------------------- 覆盖层
_SCRIM = None


def bottom_scrim():
    global _SCRIM
    if _SCRIM is None:
        ys = np.arange(H, dtype=np.float32)[:, None]
        v = np.clip((ys - 790.0) / 250.0, 0, 1) ** 1.35 * 104.0
        a = np.repeat(v, W, axis=1).astype(np.uint8)
        lay = Image.new("RGBA", (W, H), (0, 0, 0, 0))
        lay.putalpha(Image.fromarray(a, "L"))
        _SCRIM = lay
    return _SCRIM


def kicker_layer(text):
    lay = layer_frame()
    f = ImageFont.truetype(FR, 30)
    tmp = ImageDraw.Draw(Image.new("RGBA", (8, 8)))
    tw = int(sp_w(tmp, text, f, 6))
    x0, y0, x1, y1 = 136, 58, 200 + tw, 118
    sc = layer_frame()
    ImageDraw.Draw(sc).rounded_rectangle((x0, y0 + 6, x1, y1 + 8), radius=10, fill=(4, 6, 10, 120))
    lay.alpha_composite(sc.filter(ImageFilter.GaussianBlur(14)))
    d = ImageDraw.Draw(lay)
    d.rounded_rectangle((x0, y0, x1, y1), radius=10, fill=(8, 11, 17, 205),
                        outline=(232, 198, 122, 110), width=2)
    d.rectangle((x0 + 22, 87, x0 + 52, 90), fill=GOLD + (215,))
    draw_sp(d, (x0 + 68, 76), text, f, GOLD + (240,), sp=6)
    return lay


def tag_layer(main, sub=None):
    """左下角标签：一条金线 + 主行 + 次行。"""
    lay = layer_frame()
    fm = ImageFont.truetype(FR, 34)
    fs = ImageFont.truetype(FR, 25)
    tmp = ImageDraw.Draw(Image.new("RGBA", (8, 8)))
    wmax = max(tmp.textlength(main, font=fm), tmp.textlength(sub or "", font=fs))
    w = int(wmax) + 120
    x0, y0 = 132, 660
    h = 78 if sub else 56
    sc = layer_frame()
    ImageDraw.Draw(sc).rounded_rectangle((x0 - 26, y0 - 18, x0 - 26 + w, y0 - 18 + h + 46),
                                         radius=12, fill=(4, 6, 10, 130))
    lay.alpha_composite(sc.filter(ImageFilter.GaussianBlur(18)))
    d = ImageDraw.Draw(lay)
    d.rectangle((x0, y0, x0 + 46, y0 + 3), fill=GOLD + (230,))
    d.text((x0, y0 + 18), main, font=fm, fill=(252, 250, 244, 246))
    if sub:
        d.text((x0, y0 + 66), sub, font=fs, fill=(206, 208, 214, 214))
    return lay


def stat_layer(num, unit, a=1.0):
    lay = layer_frame()
    fn = ImageFont.truetype(FB, 112)
    fu = ImageFont.truetype(FR, 34)
    tmp = ImageDraw.Draw(Image.new("RGBA", (8, 8)))
    bw0 = tmp.textlength(num, font=fn)
    uw0 = tmp.textlength(unit, font=fu)
    x, y = 116, 466
    sc = layer_frame()
    ImageDraw.Draw(sc).rounded_rectangle((x - 26, y - 56, x + max(bw0 + uw0 + 60, 190), y + 150),
                                         radius=18, fill=(5, 7, 12, 150))
    lay.alpha_composite(sc.filter(ImageFilter.GaussianBlur(20)))
    d = ImageDraw.Draw(lay)
    d.rectangle((x + 2, y - 44, x + 74, y - 41), fill=GOLD + (215,))
    bw = d.textlength(num, font=fn)
    d.text((x, y), num, font=fn, fill=(255, 255, 255, 246), stroke_width=3, stroke_fill=(0, 0, 0, 150))
    d.text((x + bw + 18, y + 62), unit, font=fu, fill=GOLD + (240,))
    return fade(lay, a)


def keycap_layer(x, y, size=96, lab="K"):
    lay = layer_frame()
    d = ImageDraw.Draw(lay)
    d.rounded_rectangle((x + 5, y + 8, x + size + 5, y + size + 8), radius=16, fill=(0, 0, 0, 130))
    d.rounded_rectangle((x, y, x + size, y + size), radius=16, fill=(20, 24, 32, 232),
                        outline=GOLD + (235,), width=3)
    f = ImageFont.truetype(FB, int(size * 0.58))
    bb = d.textbbox((0, 0), lab, font=f)
    d.text((x + (size - (bb[2] - bb[0])) / 2 - bb[0], y + (size - (bb[3] - bb[1])) / 2 - bb[1] - 4),
           lab, font=f, fill=(250, 246, 236, 250))
    return lay


def claim_chip_layer(t_local):
    """按 K 认领 的提示条（后期合成，非游戏 UI 截图）。"""
    lay = layer_frame()
    f = ImageFont.truetype(FR, 32)
    d0 = ImageDraw.Draw(Image.new("RGBA", (8, 8)))
    label = "认领这个国家"
    w = int(d0.textlength(label, font=f)) + 108 + 96
    x, y = 1180, 640
    sc = layer_frame()
    ImageDraw.Draw(sc).rounded_rectangle((x - 10, y + 10, x + w + 10, y + 96), radius=14, fill=(0, 0, 0, 140))
    lay.alpha_composite(sc.filter(ImageFilter.GaussianBlur(18)))
    lay.alpha_composite(keycap_layer(x, y, 84, "K"))
    d = ImageDraw.Draw(lay)
    d.text((x + 104, y + 22), label, font=f, fill=(252, 250, 244, 248))
    return lay


def glow_layer(cx, cy, rx, ry, alpha=70):
    lay = layer_frame()
    xx = np.arange(W, dtype=np.float32)[None, :]
    yy = np.arange(H, dtype=np.float32)[:, None]
    d2 = ((xx - cx) / rx) ** 2 + ((yy - cy) / ry) ** 2
    a = np.clip(1.0 - d2, 0, 1) ** 1.6 * alpha
    im = Image.new("RGBA", (W, H), (255, 226, 160, 0))
    im.putalpha(Image.fromarray(a.astype(np.uint8), "L"))
    lay.alpha_composite(im)
    return lay


def ledger5_layer(t_local):
    """五本账：账名 + 一句话职责，逐行浮现。"""
    lay = layer_frame()
    scrim = layer_frame()
    ImageDraw.Draw(scrim).rectangle((0, 210, 1180, 930), fill=(6, 9, 15, 110))
    lay.alpha_composite(scrim.filter(ImageFilter.GaussianBlur(70)))
    d = ImageDraw.Draw(lay)
    fh = ImageFont.truetype(FR, 30)
    fn = ImageFont.truetype(FB, 54)
    fr_ = ImageFont.truetype(FR, 24)
    fi = ImageFont.truetype(FR, 23)
    x0, y0, rh = 300, 292, 118
    a_h = max(0.0, min(1.0, (t_local - 0.10) / 0.35))
    if a_h > 0:
        hl = layer_frame()
        dh = ImageDraw.Draw(hl)
        dh.rectangle((x0, y0 - 30, x0 + 1010, y0 - 28), fill=(232, 198, 122, 120))
        dh.text((x0, y0 - 78), "五本账", font=fh, fill=GOLD + (230,))
        lay.alpha_composite(fade(hl, a_h))
    rows = [("国库", "王国金库：进贡与岁入汇到这里"),
            ("城市金库", "每座城自己的钱，逐城结算"),
            ("国王私帑", "国库年流入按比例划给国王"),
            ("你的私库", "认领之后，归你调遣"),
            ("个人钱包", "居民、城主、士兵手里的现金")]
    for i, (nm, role) in enumerate(rows):
        aa = max(0.0, min(1.0, (t_local - 0.45 - 0.52 * i) / 0.32))
        if aa <= 0:
            continue
        rl = layer_frame()
        dr = ImageDraw.Draw(rl)
        yy = y0 + i * rh + int((1 - aa) * 16)
        dr.text((x0, yy + 14), "%02d" % (i + 1), font=fi, fill=GOLD_D + (200,))
        dr.text((x0 + 58, yy), nm, font=fn, fill=(250, 248, 242, 245))
        dr.text((x0 + 62, yy + 66), role, font=fr_, fill=(198, 200, 206, 205))
        dr.rectangle((x0 + 62, yy + 100, x0 + 1010, yy + 101), fill=(232, 198, 122, 44))
        lay.alpha_composite(fade(rl, aa))
    return lay


def ph_card_layer(label, words, note=None):
    """占位卡（骨架版）：只写功能名，不写「在研／即将上线」。"""
    lay = layer_frame()
    d = ImageDraw.Draw(lay)
    cw, ch = 1400, 470
    x0, y0 = (W - cw) // 2, 250
    sc = layer_frame()
    ImageDraw.Draw(sc).rounded_rectangle((x0 - 6, y0 + 12, x0 + cw + 6, y0 + ch + 14),
                                         radius=20, fill=(0, 0, 0, 150))
    lay.alpha_composite(sc.filter(ImageFilter.GaussianBlur(26)))
    ImageDraw.Draw(lay).rounded_rectangle((x0, y0, x0 + cw, y0 + ch), radius=18,
                                          fill=(9, 12, 18, 214), outline=(232, 198, 122, 120), width=2)
    d.rectangle((x0 + 44, y0 + 44, x0 + 44 + 62, y0 + 48), fill=GOLD + (235,))
    fk = ImageFont.truetype(FR, 30)
    fw = ImageFont.truetype(FB, 74)
    fd = ImageFont.truetype(FR, 26)
    draw_sp(d, (x0 + 122, y0 + 30), label, fk, (236, 210, 160, 240), sp=7)
    n = len(words)
    gap = 34
    widths = [d.textlength(w, font=fw) for w in words]
    dots = gap * (n - 1)
    total = sum(widths) + dots
    if total > cw - 160:
        fw = ImageFont.truetype(FB, 56)
        widths = [d.textlength(w, font=fw) for w in words]
        total = sum(widths) + dots
    x = x0 + (cw - total) / 2
    ytxt = y0 + 176
    for i, w in enumerate(words):
        d.text((x, ytxt), w, font=fw, fill=(252, 250, 244, 252))
        x += widths[i]
        if i < n - 1:
            d.text((x + gap / 2 - 5, ytxt + 32), "·", font=fd, fill=GOLD + (220,))
            x += gap
    if note:
        bb = d.textlength(note, font=fd)
        d.text((x0 + (cw - bb) / 2, y0 + ch - 86), note, font=fd, fill=(196, 198, 206, 190))
    return lay


def end_card_layer(t_abs):
    """片尾：古典经济学 · 按 K 认领一个国家 ＋ 创意工坊搜索：古典经济学。"""
    lay = layer_frame()
    d = ImageDraw.Draw(lay)
    fk = ImageFont.truetype(FR, 27)
    ft = ImageFont.truetype(FB, 132)
    fs = ImageFont.truetype(FR, 46)
    fm = ImageFont.truetype(FR, 34)
    fj = ImageFont.truetype(FR, 30)
    a1 = ease((t_abs - 81.9) / 0.7)
    if a1 <= 0:
        return lay
    blk = layer_frame()
    db = ImageDraw.Draw(blk)
    draw_sp(db, (176, 212), "WORLDBOX MOD · 中文", fk, GOLD + (240,), sp=8)
    db.text((172, 268), "古典经济学", font=ft, fill=(255, 255, 255, 252))
    db.rectangle((178, 470, 386, 475), fill=GOLD + (255,))
    lay.alpha_composite(fade(blk, a1))
    kb = layer_frame()
    dk = ImageDraw.Draw(kb)
    dk.text((176, 505), "按", font=fs, fill=(232, 232, 236, 244))
    dk.text((252, 561), "·", font=fm, fill=GOLD + (0,))
    kb.alpha_composite(keycap_layer(232, 486, 78, "K"))
    dk.text((330, 505), "认领一个国家", font=fs, fill=(232, 232, 236, 244))
    lay.alpha_composite(fade(kb, a1))
    a2 = ease((t_abs - 86.15) / 0.55)
    if a2 > 0:
        cb = layer_frame()
        dc = ImageDraw.Draw(cb)
        dc.rectangle((178, 700, 178 + 940, 701), fill=(232, 198, 122, 90))
        dc.text((176, 726), "创意工坊搜索：古典经济学", font=fm, fill=(246, 236, 210, 238))
        draw_sp(dc, (176, 850), "BY JAKE", fk, (200, 202, 208, 150), sp=8)
        lay.alpha_composite(fade(cb, a2))
    return lay


def subtitle_layer(text, size=56):
    f = ImageFont.truetype(FB, size)
    tmp = ImageDraw.Draw(Image.new("RGBA", (8, 8)))
    lines = [text]
    if tmp.textlength(text, font=f) > 1460:
        for sep in ["，", "、", "：", "——"]:
            if sep in text:
                i = text.index(sep) + len(sep)
                cand = [text[:i], text[i:]]
                if all(tmp.textlength(c, font=f) <= 1460 for c in cand):
                    lines = cand
                    break
        if len(lines) == 1:
            mid = len(text) // 2
            lines = [text[:mid], text[mid:]]
    lay = layer_frame()
    boxes = []
    for ln in lines:
        bb = tmp.textbbox((0, 0), ln, font=f, stroke_width=4)
        boxes.append((ln, bb))
    lh = int(size * 1.34)
    total = lh * len(boxes)
    base = SAFE - 6 - (total - lh)
    for k, (ln, bb) in enumerate(boxes):
        tw = bb[2] - bb[0]
        x = (W - tw) / 2 - bb[0]
        y = base + k * lh - bb[3]
        sh_ = Image.new("RGBA", (W, H), (0, 0, 0, 0))
        ImageDraw.Draw(sh_).text((x, y + 4), ln, font=f, fill=(0, 0, 0, 175),
                                 stroke_width=4, stroke_fill=(0, 0, 0, 175))
        lay.alpha_composite(sh_.filter(ImageFilter.GaussianBlur(7)))
        ImageDraw.Draw(lay).text((x, y), ln, font=f, fill=WHITE + (255,),
                                 stroke_width=4, stroke_fill=(0, 0, 0, 240))
    return lay


# --------------------------------------------------------------- 商队路线
def route_points(pts):
    return [(u * SW, v * SH) for (u, v) in pts]


def dash_polyline(d, pts, color, width=7, dash=26, gap=16):
    for i in range(len(pts) - 1):
        x0, y0 = pts[i]
        x1, y1 = pts[i + 1]
        ln = math.hypot(x1 - x0, y1 - y0)
        if ln < 1:
            continue
        ux, uy = (x1 - x0) / ln, (y1 - y0) / ln
        s = 0.0
        while s < ln:
            e = min(ln, s + dash)
            d.line([(x0 + ux * s, y0 + uy * s), (x0 + ux * e, y0 + uy * e)],
                   fill=color, width=width)
            s = e + gap


def bake_route(stage, pts, color):
    lay = layer_frame()
    d = ImageDraw.Draw(lay)
    d2 = Image.new("RGBA", (SW, SH), (0, 0, 0, 0))
    dash_polyline(ImageDraw.Draw(d2), pts, color + (230,), 8, 30, 18)
    lay.alpha_composite(d2.filter(ImageFilter.GaussianBlur(9)))
    lay.alpha_composite(d2)
    for p in pts:
        d.ellipse((p[0] - 9, p[1] - 9, p[0] + 9, p[1] + 9), fill=(255, 246, 226, 235))
        d.ellipse((p[0] - 4, p[1] - 4, p[0] + 4, p[1] + 4), fill=color + (255,))
    stage.alpha_composite(lay)
    return stage


def path_len(pts):
    return [math.hypot(pts[i + 1][0] - pts[i][0], pts[i + 1][1] - pts[i][1])
            for i in range(len(pts) - 1)]


def point_at(pts, seg_len, s):
    tot = sum(seg_len)
    s = max(0.0, min(tot, s))
    acc = 0.0
    for i, ln in enumerate(seg_len):
        if acc + ln >= s or i == len(seg_len) - 1:
            u = 0.0 if ln <= 0 else (s - acc) / ln
            return (pts[i][0] + (pts[i + 1][0] - pts[i][0]) * u,
                    pts[i][1] + (pts[i + 1][1] - pts[i][1]) * u)
        acc += ln
    return pts[-1]


def marker_layer(pts, seg_len, s_list, color, rad=17):
    lay = layer_frame()
    d = ImageDraw.Draw(lay)
    for s, pulse in s_list:
        p = point_at(pts, seg_len, s)
        r = rad + 6 * pulse
        d.ellipse((p[0] - r * 2.1, p[1] - r * 2.1, p[0] + r * 2.1, p[1] + r * 2.1),
                  fill=color + (34,))
        d.ellipse((p[0] - r, p[1] - r, p[0] + r, p[1] + r), fill=color + (60,))
        d.ellipse((p[0] - r * 0.52, p[1] - r * 0.52, p[0] + r * 0.52, p[1] + r * 0.52),
                  fill=(255, 248, 232, 250), outline=color + (255,), width=3)
    return lay
