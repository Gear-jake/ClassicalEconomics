#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""古典经济学 60 秒中文宣传片 — 一条命令重出成片。

    python build_zh60.py probe     # 16 张分镜探针
    python build_zh60.py render    # 1800 帧 -> _tmp/video_raw.mp4
    python build_zh60.py audio     # 配音拼轨 + 配乐 + -16 LUFS
    python build_zh60.py mux       # 合流 + zh60.srt + qc 抽帧
    python build_zh60.py all       # 全流程
"""
import json, math, subprocess, sys, wave
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
ART = ROOT / "art_promo"
SHOTS = ART / "shots"
TMP = HERE / "_tmp"
QC = HERE / "qc"
VO = TMP / "vo"
FF, FP = "ffmpeg", "ffprobe"

W, H, FPS = 1920, 1080, 30
SS = 1.5
SW, SH = int(W * SS), int(H * SS)
LANC = Image.Resampling.LANCZOS
TOTAL = 60.0
XF = 0.20
FREEZE_AT = 58.0
LEAD, GAP = 0.30, 1.05
SAFE = 950          # 底部 12% 安全区上沿 (1080*0.88)
NL = chr(10)

FB = "C:/Windows/Fonts/msyhbd.ttc"
FR = "C:/Windows/Fonts/msyh.ttc"
GOLD = (232, 198, 122)
GOLD_D = (196, 158, 92)
WHITE = (253, 251, 245)

# ------------------------------------------------------------------ 旁白
LINES = [
    "你的国家有 42 座城，但你说得出国库那 26 金是从哪来的吗？",
    "这个模组把每笔钱都记进五本账：国库、城库、王室私帑、你的私库、国债。年底自动对账，凭空冒出来的钱会被标出来。",
    "每座城四个阶层——贵族、士兵、市民、平民，税率你自己拉。收得多，动荡也跟着来。",
    "商队真的在地图上跑，装货、脱手、回程，路上看得见。",
    "王国面板一页看全：钱、人、兵、地、稳。",
    "装了春秋、帝盒、外交大修这些大模组也能跑，冲突的地方我们让位。",
    "古典经济学。给 WorldBox 一本真账。按 K 认领一个国家。",
]
# 每句拆成字幕小句（按字数比例分配时间）
CLAUSES = [
    ["你的国家有 42 座城，", "但你说得出国库那 26 金是从哪来的吗？"],
    ["这个模组把每笔钱都记进五本账：", "国库、城库、王室私帑、你的私库、国债。",
     "年底自动对账，", "凭空冒出来的钱会被标出来。"],
    ["每座城四个阶层——", "贵族、士兵、市民、平民，", "税率你自己拉。", "收得多，动荡也跟着来。"],
    ["商队真的在地图上跑，", "装货、脱手、回程，", "路上看得见。"],
    ["王国面板一页看全：", "钱、人、兵、地、稳。"],
    ["装了春秋、帝盒、外交大修这些大模组也能跑，", "冲突的地方我们让位。"],
    ["古典经济学。", "给 WorldBox 一本真账。", "按 K 认领一个国家。"],
]
KICKER = {"A": None, "B": "五本账", "C": "四阶层税率",
          "D": "看得见的商队", "E": "王国面板", "F": "兼容"}


def sh(cmd):
    return subprocess.run(cmd, check=True, capture_output=True, text=True)


def dur_of(p):
    r = subprocess.run([FP, "-v", "error", "-show_entries", "format=duration",
                        "-of", "default=nw=1:nk=1", str(p)], capture_output=True, text=True)
    return float(r.stdout.strip())


def timeline():
    durs = [dur_of(VO / ("vo%d.wav" % (i + 1))) for i in range(len(LINES))]
    starts, t = [], LEAD
    for d in durs:
        starts.append(round(t, 3))
        t += d + GAP
    return durs, starts


def cuts(S):
    s1, s2, s3, s4, s5, s6, s7 = S
    return [
        ("A1", 0.00, s1 + 2.80), ("A2", s1 + 2.80, s2),
        ("B1", s2, s2 + 3.30), ("B2", s2 + 3.30, s2 + 7.30), ("B3", s2 + 7.30, s3),
        ("C1", s3, s3 + 3.25), ("C2", s3 + 3.25, s3 + 6.35), ("C3", s3 + 6.35, s4),
        ("D1", s4, s4 + 3.20), ("D2", s4 + 3.20, s5),
        ("E1", s5, s5 + 2.95), ("E2", s5 + 2.95, s6),
        ("F1", s6, s6 + 3.60), ("F2", s6 + 3.60, s7),
        ("G1", s7, s7 + 3.35), ("G2", s7 + 3.35, TOTAL),
    ]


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


_BG = {}


def backdrop(kind, blur=16, dark=0.36, sat=0.55, fx=0.5, fy=0.45):
    key = (kind, blur, dark, sat)
    if key in _BG:
        return _BG[key]
    if kind == "map":
        src = Image.open(SHOTS / "01-overview.png").convert("RGB").crop((0, 40, 2560, 930))
    elif kind == "zoom":
        src = Image.open(SHOTS / "01b-map-zoomout.png").convert("RGB").crop((0, 40, 2560, 930))
    else:
        src = Image.open(ART / "cover_source.png").convert("RGB")
    b = cover_fit(src, SW, SH, fx, fy).filter(ImageFilter.GaussianBlur(blur))
    a = np.asarray(b).astype(np.float32)
    g = a.mean(axis=2, keepdims=True)
    a = g + (a - g) * sat
    a = a * dark * vignette()
    im = Image.fromarray(np.clip(a, 0, 255).astype(np.uint8), "RGB").convert("RGBA")
    _BG[key] = im
    return im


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


def camera(stage, z, cx, cy):
    cw, ch = SW / z, SH / z
    x0 = max(0.0, min(SW - cw, cx * SW - cw / 2))
    y0 = max(0.0, min(SH - ch, cy * SH - ch / 2))
    box = (int(round(x0)), int(round(y0)), int(round(x0 + cw)), int(round(y0 + ch)))
    return stage.crop(box).resize((W, H), LANC).convert("RGB")


def ease(u):
    u = max(0.0, min(1.0, u))
    return 0.5 - 0.5 * math.cos(math.pi * u)


# --------------------------------------------------------------- 覆盖层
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


def kicker_layer(text):
    lay = layer_frame()
    f = ImageFont.truetype(FR, 30)
    tmp = ImageDraw.Draw(Image.new("RGBA", (8, 8)))
    tw = int(sp_w(tmp, text, f, 6))
    x0, y0, x1, y1 = 136, 58, 200 + tw, 118
    sc = layer_frame()
    ImageDraw.Draw(sc).rounded_rectangle((x0, y0 + 6, x1, y1 + 8), radius=10,
                                         fill=(4, 6, 10, 120))
    lay.alpha_composite(sc.filter(ImageFilter.GaussianBlur(14)))
    d = ImageDraw.Draw(lay)
    d.rounded_rectangle((x0, y0, x1, y1), radius=10, fill=(8, 11, 17, 205),
                        outline=(232, 198, 122, 110), width=2)
    d.rectangle((x0 + 22, 87, x0 + 52, 90), fill=GOLD + (215,))
    draw_sp(d, (x0 + 68, 76), text, f, GOLD + (240,), sp=6)
    return lay


def subtitle_layer(text, size=56):
    f = ImageFont.truetype(FB, size)
    tmp = ImageDraw.Draw(Image.new("RGBA", (8, 8)))
    # 超宽自动折成两行
    lines = [text]
    if tmp.textlength(text, font=f) > 1460:
        for sep in ["，", "、", "：", "——"]:
            if sep in text:
                i = text.index(sep) + len(sep)
                lines = [text[:i], text[i:]]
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
    d.text((x, y), num, font=fn, fill=(255, 255, 255, 246),
           stroke_width=3, stroke_fill=(0, 0, 0, 150))
    d.text((x + bw + 18, y + 62), unit, font=fu, fill=GOLD + (240,))
    return fade(lay, a)


def ledger_plate(t_local):
    """五本账 逐行浮现。"""
    lay = layer_frame()
    scrim = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(scrim).rectangle((0, 250, 1010, 900), fill=(6, 9, 15, 105))
    lay.alpha_composite(scrim.filter(ImageFilter.GaussianBlur(70)))
    d = ImageDraw.Draw(lay)
    fh = ImageFont.truetype(FR, 32)
    fn = ImageFont.truetype(FB, 60)
    fi = ImageFont.truetype(FR, 25)
    x0, y0, rh = 350, 312, 112
    a_h = max(0.0, min(1.0, (t_local - 0.15) / 0.35))
    if a_h > 0:
        hl = layer_frame()
        dh = ImageDraw.Draw(hl)
        dh.rectangle((x0, y0 - 26, x0 + 1060, y0 - 24), fill=(232, 198, 122, 120))
        lay.alpha_composite(fade(hl, a_h))
    names = ["国库", "城库", "王室私帑", "你的私库", "国债"]
    for i, nm in enumerate(names):
        aa = max(0.0, min(1.0, (t_local - 0.55 - 0.62 * i) / 0.35))
        if aa <= 0:
            continue
        rl = layer_frame()
        dr = ImageDraw.Draw(rl)
        yy = y0 + i * rh + int((1 - aa) * 16)
        dr.text((x0, yy + 20), "%02d" % (i + 1), font=fi, fill=GOLD_D + (200,))
        dr.text((x0 + 62, yy), nm, font=fn, fill=(250, 248, 242, 245))
        dr.rectangle((x0 + 76, yy + 78, x0 + 1060, yy + 79), fill=(232, 198, 122, 46))
        lay.alpha_composite(fade(rl, aa))
    return lay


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


def title_layer():
    lay = layer_frame()
    d = ImageDraw.Draw(lay)
    fk = ImageFont.truetype(FR, 27)
    ft = ImageFont.truetype(FB, 138)
    fs = ImageFont.truetype(FR, 50)
    fj = ImageFont.truetype(FR, 31)
    fm = ImageFont.truetype(FR, 27)
    draw_sp(d, (172, 226), "WORLDBOX MOD · 中文", fk, GOLD + (240,), sp=8)
    d.text((168, 286), "古典经济学", font=ft, fill=(255, 255, 255, 250))
    d.rectangle((174, 486, 372, 491), fill=GOLD + (255,))
    d.text((172, 522), "给 WorldBox 一本真账", font=fs, fill=(230, 230, 234, 244))
    draw_sp(d, (172, 630), "按 K 认领一个国家", fj, (246, 236, 210, 235), sp=3)
    d.text((172, 700), "创意工坊搜索：古典经济学", font=fm, fill=(186, 190, 198, 190))
    draw_sp(d, (172, 846), "BY JAKE", fk, (200, 202, 208, 150), sp=8)
    return lay


# --------------------------------------------------------------- 分镜舞台
def build_stages():
    st = {}
    ov = Image.open(SHOTS / "01-overview.png").convert("RGB")
    zo = Image.open(SHOTS / "01b-map-zoomout.png").convert("RGB")
    hud = Image.open(SHOTS / "02-kingdom-panel.png").convert("RGB")
    eco = Image.open(SHOTS / "03-economy.png").convert("RGB")
    led = Image.open(SHOTS / "07-ledger-audit.png").convert("RGB")
    com = Image.open(SHOTS / "06-compat.png").convert("RGB")
    pos = Image.open(ART / "overview" / "overview_zh.png").convert("RGB")
    art = Image.open(ART / "cover_source.png").convert("RGB")

    # A1 满幅地图
    st["A1"] = cover_fit(ov.crop((800, 60, 2311, 910)), SW, SH).convert("RGBA")
    # A2 数字条
    s = backdrop("map").copy()
    place(s, card(hud, 280, rect=(12, 0, 1058, 206), gain=1.05), 0.600, 0.435)
    st["A2"] = s
    # B1 御前账页
    s = backdrop("map", blur=18, dark=0.32).copy()
    place(s, card(eco, 700), 0.560, 0.420)
    st["B1"] = s
    # B2 五本账板（纯覆盖层，舞台就是背景）
    st["B2"] = backdrop("map", blur=20, dark=0.28)
    # B3 抉择事件
    s = backdrop("zoom", blur=16, dark=0.34).copy()
    place(s, card(led, 700, rect=(18, 168, 688, 624)), 0.545, 0.420)
    st["B3"] = s
    # C1/C2 阶层税率
    for k in ("C1", "C2"):
        s = backdrop("map", blur=18, dark=0.32).copy()
        place(s, card(eco, 700), 0.560, 0.420)
        st[k] = s
    # C3 民众不满
    s = backdrop("map", blur=18, dark=0.30).copy()
    place(s, card(zo, 648, rect=(780, 96, 1780, 658), gain=1.04), 0.545, 0.428)
    st["C3"] = s
    # D1 / D2 商队艺术图
    s = cover_fit(art, SW, SH, 0.46, 0.44).convert("RGBA")
    st["D1"] = s
    s = cover_fit(art, SW, SH, 0.30, 0.52).convert("RGBA")
    st["D2"] = s
    # E1 / E2 王国面板左右半
    for k in ("E1", "E2"):
        s = backdrop("map").copy()
        place(s, card(hud, 320, rect=(12, 0, 1058, 206), gain=1.05), 0.545, 0.425)
        st[k] = s
    # F1 模组设置
    s = backdrop("zoom", blur=16, dark=0.34).copy()
    c = card(com, 736, rect=(8, 0, 792, 500))
    ImageDraw.Draw(c).rectangle((0, c.height - int(14 * c.height / 500.0), c.width, c.height),
                                fill=(72, 78, 66, 255))
    place(s, c, 0.545, 0.425)
    st["F1"] = s
    # F2 海报 06 格
    s = backdrop("map", blur=18, dark=0.30).copy()
    place(s, card(pos, 688, rect=(1266, 588, 1832, 988)), 0.560, 0.428)
    st["F2"] = s
    # G1 整张海报
    s = backdrop("art", blur=22, dark=0.30).copy()
    place(s, card(pos, 800), 0.500, 0.420)
    st["G1"] = s
    # G2 片尾
    s = backdrop("art", blur=14, dark=0.62, sat=0.86, fx=0.52, fy=0.40).copy()
    a = np.asarray(s.convert("RGB")).astype(np.float32)
    xs = np.linspace(0.0, 1.0, SW, dtype=np.float32)[None, :, None]
    a = a * (0.96 - 0.72 * np.clip((0.76 - xs) / 0.76, 0, 1) ** 1.5)
    s = Image.fromarray(np.clip(a, 0, 255).astype(np.uint8), "RGB").convert("RGBA")
    st["G2"] = s
    return st


# 每镜相机：((z,cx,cy) -> (z,cx,cy))
CAM = {
    "A1": ((1.02, 0.500, 0.470), (1.14, 0.520, 0.436)),
    "A2": ((1.00, 0.600, 0.435), (1.07, 0.632, 0.429)),
    "B1": ((1.03, 0.560, 0.470), (1.18, 0.520, 0.500)),
    "B2": ((1.00, 0.500, 0.500), (1.05, 0.505, 0.492)),
    "B3": ((1.00, 0.545, 0.425), (1.05, 0.552, 0.402)),
    "C1": ((1.10, 0.560, 0.470), (1.34, 0.600, 0.520)),
    "C2": ((1.42, 0.585, 0.500), (1.62, 0.600, 0.545)),
    "C3": ((1.00, 0.545, 0.428), (1.09, 0.552, 0.422)),
    "D1": ((1.00, 0.470, 0.500), (1.18, 0.512, 0.472)),
    "D2": ((1.24, 0.600, 0.455), (1.36, 0.632, 0.440)),
    "E1": ((1.00, 0.470, 0.425), (1.06, 0.500, 0.420)),
    "E2": ((1.18, 0.545, 0.435), (1.35, 0.560, 0.440)),
    "F1": ((1.00, 0.545, 0.425), (1.09, 0.556, 0.438)),
    "F2": ((1.02, 0.560, 0.428), (1.10, 0.551, 0.422)),
    "G1": ((1.00, 0.500, 0.420), (1.05, 0.500, 0.414)),
    "G2": ((1.00, 0.500, 0.500), (1.03, 0.500, 0.500)),
}

# 数字浮标：(数字, 单位, 起, 止) 相对本镜起点
STATS = {
    "A1": [("42", "座城", 0.60, 2.10)],
    "A2": [("26", "金", 0.15, 2.55)],
    "D2": [("152", "支商队在途", 0.30, 3.36)],
}


def frame(t, stages, shots, cues):
    act = []
    for i, (k, t0, t1) in enumerate(shots):
        a = t0 - (XF if i > 0 else 0.0)
        b = t1 + (XF if i < len(shots) - 1 else 0.0)
        if a <= t <= b:
            act.append((i, k, t0, t1))
    img = None
    for n, (i, k, t0, t1) in enumerate(act):
        u = ease((max(t0, min(t1, t)) - t0) / max(1e-6, (t1 - t0)))
        c0, c1 = CAM[k]
        z = c0[0] + (c1[0] - c0[0]) * u
        cx = c0[1] + (c1[1] - c0[1]) * u
        cy = c0[2] + (c1[2] - c0[2]) * u
        sub = camera(stages[k], z, cx, cy).convert("RGBA")
        if k == "B2":
            sub.alpha_composite(ledger_plate(t - t0))
        if k == "G2":
            sub.alpha_composite(title_layer())
        if k in STATS:
            for num, unit, sa, sb in STATS[k]:
                st_t = t - t0
                if sa <= st_t <= sb:
                    fa = min(1.0, (st_t - sa) / 0.22, (sb - st_t) / 0.22)
                    sub.alpha_composite(stat_layer(num, unit, fa))
        if img is None:
            img = sub
        else:
            al = min(1.0, max(0.0, (t - t0) / XF))
            img = Image.blend(img.convert("RGB"), sub.convert("RGB"), al).convert("RGBA")
    img = img.convert("RGB")
    for k, t0, t1 in shots:
        if t0 <= t <= t1:
            seg = KICKER.get(k[0])
            if seg:
                fa = min(1.0, (t - t0) / 0.30, (t1 - t) / 0.25)
                img = img.convert("RGBA")
                img.alpha_composite(fade(kicker_layer(seg), max(0.0, fa)))
                img = img.convert("RGB")
            break
    img = img.convert("RGBA")
    img.alpha_composite(bottom_scrim())
    for a, b, txt, lay in cues:
        if a <= t <= b:
            img.alpha_composite(lay)
            break
    img = img.convert("RGB")
    return img


_SUB = {}


def sub_layer(txt):
    if txt not in _SUB:
        _SUB[txt] = subtitle_layer(txt)
    return _SUB[txt]


def sub_cues(starts, durs):
    cues = []
    for li, cl in enumerate(CLAUSES):
        wt = [max(1, len(c)) for c in cl]
        tot = float(sum(wt))
        t = starts[li]
        for ci, c in enumerate(cl):
            d = durs[li] * wt[ci] / tot
            a = t
            b = min(starts[li] + durs[li], t + d - 0.05)
            cues.append((a, b, c, sub_layer(c)))
            t += d
    return cues


def ts(x):
    ms = int(round(x * 1000))
    h = ms // 3600000
    ms %= 3600000
    m = ms // 60000
    ms %= 60000
    s = ms // 1000
    ms %= 1000
    return "%02d:%02d:%02d,%03d" % (h, m, s, ms)


def write_srt(cues, path):
    blk = []
    for i, (a, b, txt, _ly) in enumerate(cues, 1):
        blk += ["%d" % i, ts(a) + " --> " + ts(b), txt, ""]
    Path(path).write_text(NL.join(blk), encoding="utf-8")


def build_audio(durs, starts, out):
    sr = 48000
    n = int(TOTAL * sr)
    vo = np.zeros(n, dtype=np.float32)
    for i, (d, st) in enumerate(zip(durs, starts)):
        with wave.open(str(VO / ("vo%d.wav" % (i + 1)))) as w:
            a = np.frombuffer(w.readframes(w.getnframes()), dtype=np.int16).astype(np.float32) / 32768.0
        i0 = int(st * sr)
        seg = a[: max(0, n - i0)]
        vo[i0:i0 + len(seg)] += seg
    pk = float(np.max(np.abs(vo))) or 1.0
    vo = vo / pk * 0.74
    bed = make_bed(sr, n, starts)
    mix = vo + bed
    pk2 = float(np.max(np.abs(mix)))
    if pk2 > 0.97:
        mix = mix / pk2 * 0.97
    data = (np.repeat(np.clip(mix, -1, 1)[:, None], 2, axis=1) * 32767).astype(np.int16)
    with wave.open(str(out), "wb") as w:
        w.setnchannels(2)
        w.setsampwidth(2)
        w.setframerate(sr)
        w.writeframes(data.tobytes())


def make_bed(sr, n, starts):
    t = np.arange(n, dtype=np.float32) / sr
    chords = [[261.63, 329.63, 392.00], [196.00, 246.94, 293.66],
              [220.00, 261.63, 329.63], [174.61, 220.00, 261.63],
              [233.08, 293.66, 349.23], [196.00, 246.94, 329.63],
              [174.61, 261.63, 349.23], [196.00, 261.63, 392.00]]
    seg = n // len(chords)
    out = np.zeros(n, dtype=np.float32)
    for ci, ch in enumerate(chords):
        a0 = ci * seg
        a1 = n if ci == len(chords) - 1 else (ci + 1) * seg
        ln = a1 - a0
        tt = np.arange(ln, dtype=np.float32) / sr
        env = np.minimum(1.0, tt / 2.0) * np.minimum(1.0, (ln / sr - tt) / 2.0)
        env = np.clip(env, 0, 1) ** 1.15
        acc = np.zeros(ln, dtype=np.float32)
        for f0 in ch:
            for h, amp in ((1.0, 1.0), (2.0, 0.26), (3.0, 0.08)):
                acc += amp * np.sin(2 * np.pi * f0 * h * tt + (ci * 1.7 + f0) % 6.283)
        acc = acc / len(ch)
        lfo = 0.82 + 0.18 * np.sin(2 * np.pi * 0.09 * tt - 1.1)
        out[a0:a1] += acc * env * lfo
    out = out * 0.050
    # 段落落点轻击
    for si in starts[1:]:
        i0 = int(si * sr)
        ln = int(0.34 * sr)
        if i0 + ln >= n:
            continue
        tt = np.arange(ln, dtype=np.float32) / sr
        f = 82.0 * np.exp(-3.2 * tt) + 46.0
        hit = np.sin(2 * np.pi * np.cumsum(f) / sr) * np.exp(-9.0 * tt)
        out[i0:i0 + ln] += hit.astype(np.float32) * 0.115
    fi, fo = int(1.4 * sr), int(2.6 * sr)
    out[:fi] *= np.linspace(0, 1, fi, dtype=np.float32)
    out[-fo:] *= np.linspace(1, 0, fo, dtype=np.float32)
    return out


def loudnorm(inp, out):
    p = subprocess.run([FF, "-hide_banner", "-nostats", "-i", str(inp), "-af",
                        "loudnorm=I=-16:TP=-1.5:LRA=11:print_format=json",
                        "-f", "null", "-"], capture_output=True, text=True)
    s = p.stderr
    d = json.loads(s[s.rfind("{"): s.rfind("}") + 1])
    af = ("loudnorm=I=-16:TP=-1.5:LRA=11:measured_I=" + d["input_i"] +
          ":measured_LRA=" + d["input_lra"] + ":measured_TP=" + d["input_tp"] +
          ":measured_thresh=" + d["input_thresh"] + ":offset=" + d["target_offset"] +
          ":linear=true")
    sh([FF, "-y", "-v", "error", "-i", str(inp), "-af", af, "-ar", "48000", "-ac", "2", str(out)])
    return d


def measure(path):
    p = subprocess.run([FF, "-hide_banner", "-nostats", "-i", str(path), "-af",
                        "loudnorm=I=-16:TP=-1.5:print_format=json", "-f", "null", "-"],
                       capture_output=True, text=True)
    s = p.stderr
    return json.loads(s[s.rfind("{"): s.rfind("}") + 1])


def main():
    mode = sys.argv[1] if len(sys.argv) > 1 else "all"
    TMP.mkdir(parents=True, exist_ok=True)
    QC.mkdir(parents=True, exist_ok=True)
    durs, starts = timeline()
    shots = cuts(starts)
    cues = sub_cues(starts, durs)
    (TMP / "timeline.json").write_text(json.dumps(
        dict(durs=durs, starts=starts, shots=shots, total=TOTAL), ensure_ascii=False, indent=1),
        encoding="utf-8")
    for i, (d, s) in enumerate(zip(durs, starts), 1):
        print("L%d  start %6.2f  dur %5.2f  end %6.2f" % (i, s, d, s + d), flush=True)
    for k, a, b in shots:
        print("  %s  %6.2f -> %6.2f  (%.2fs)" % (k, a, b, b - a), flush=True)
    if mode == "probe":
        stages = build_stages()
        pdir = HERE / "_probe"
        pdir.mkdir(exist_ok=True)
        for n, (k, a, b) in enumerate(shots, 1):
            mid = (a + b) / 2
            img = frame(mid, stages, shots, cues)
            img.save(pdir / ("shot%02d_%s.png" % (n, k)))
        print("probe done", flush=True)
        return
    if mode in ("all", "render"):
        stages = build_stages()
        nfr = int(round(TOTAL * FPS))
        cmd = [FF, "-y", "-v", "error", "-f", "rawvideo", "-pix_fmt", "rgb24",
               "-s", "%dx%d" % (W, H), "-r", str(FPS), "-i", "-",
               "-c:v", "libx264", "-profile:v", "high", "-level", "4.1",
               "-preset", "slow", "-crf", "17", "-pix_fmt", "yuv420p",
               "-movflags", "+faststart", str(TMP / "video_raw.mp4")]
        proc = subprocess.Popen(cmd, stdin=subprocess.PIPE)
        for i in range(nfr):
            t = min(i / FPS, FREEZE_AT)
            proc.stdin.write(frame(t, stages, shots, cues).tobytes())
            if i % 60 == 0:
                print("frame %d / %d" % (i, nfr), flush=True)
        proc.stdin.close()
        proc.wait()
        print("render done", flush=True)
    if mode in ("all", "audio"):
        build_audio(durs, starts, TMP / "mix.wav")
        d = loudnorm(TMP / "mix.wav", TMP / "mix_norm.wav")
        print("loudnorm in=%s out target -16 LUFS" % d.get("input_i"), flush=True)
    if mode in ("all", "mux"):
        sh([FF, "-y", "-v", "error", "-i", str(TMP / "video_raw.mp4"), "-i", str(TMP / "mix_norm.wav"),
            "-c:v", "copy", "-c:a", "aac", "-b:a", "192k", "-ar", "48000", "-ac", "2",
            "-shortest", "-movflags", "+faststart", str(HERE / "zh_60s.mp4")])
        write_srt(cues, HERE / "zh60.srt")
        for i, t in enumerate([1.8, 4.5, 12.5, 24.0, 33.0, 56.5], 1):
            sh([FF, "-y", "-v", "error", "-ss", "%.2f" % t, "-i", str(HERE / "zh_60s.mp4"),
                "-frames:v", "1", str(QC / ("qc_%02d_t%05.1f.png" % (i, t)))])
        m = measure(HERE / "zh_60s.mp4")
        print("FINAL %.3fs  I=%s LUFS  TP=%s" % (dur_of(HERE / "zh_60s.mp4"), m["input_i"], m["input_tp"]), flush=True)


if __name__ == "__main__":
    main()
