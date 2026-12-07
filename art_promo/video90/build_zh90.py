#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""古典经济学 90 秒中文宣传片（骨架版 v1）—— 一键重出。

    python build_zh90.py tts     # 配音：edge-tts zh-CN-YunxiNeural rate -4%，失败退 SAPI
    python build_zh90.py check   # 校验每句配音是否塞得进它的镜头窗口
    python build_zh90.py probe   # 22 镜探针图（_probe/）
    python build_zh90.py render  # 2700 帧 -> _tmp/video_raw.mp4
    python build_zh90.py audio   # 配乐 + 混音 + -16 LUFS / -1.5 dBTP
    python build_zh90.py mux     # 合流 + zh.srt + qc 抽帧 + 响度实测
    python build_zh90.py all     # 全流程

只读引用 art_promo/shots、shots_v2、overview、cover_source、video60；
本脚本只写 art_promo/video90/。
"""
import asyncio, json, math, os, subprocess, sys, wave
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
ART = ROOT / "art_promo"
SHOTS = ART / "shots"
SHOTS2 = ART / "shots_v2"
TMP = HERE / "_tmp"
QC = HERE / "qc"
VO = TMP / "vo"
FF, FP = "ffmpeg", "ffprobe"

W, H, FPS = 1920, 1080, 30
SS = 1.3
SW, SH = int(W * SS), int(H * SS)
LANC = Image.Resampling.LANCZOS
TOTAL = 90.0
XF = 0.30                      # 只允许 300ms 交叉淡化
FREEZE_AT = 88.0               # 片尾 2 秒定格
SAFE = 950                     # 字幕安全区上沿
NL = chr(10)

FB = "C:/Windows/Fonts/msyhbd.ttc"
FR = "C:/Windows/Fonts/msyh.ttc"
GOLD = (232, 198, 122)
GOLD_D = (196, 158, 92)
WHITE = (253, 251, 245)

VOICE = "zh-CN-YunxiNeural"
RATE = "-4%"

# ------------------------------------------------------------------ 时间轴
# (镜号, 起, 止)  合计 90.000 s；片尾 88.0-90.0 定格
SHOTS_TBL = [
    ("S01", 0.0, 4.5), ("S02", 4.5, 9.0),          # 钩子
    ("S03", 9.0, 13.5), ("S04", 13.5, 18.0),       # 地图显示：边境
    ("S05", 18.0, 22.0), ("S06", 22.0, 25.0),      # 地图显示：商队
    ("S07", 25.0, 30.0), ("S08", 30.0, 35.0),      # 国家操作：认领 / 信息条
    ("S09", 35.0, 39.5), ("S10", 39.5, 43.5),      # 国家操作：税率
    ("S11", 43.5, 47.5), ("S12", 47.5, 51.5),      # 国家操作：五本账
    ("S13", 51.5, 55.5), ("S14", 55.5, 59.5),      # 国家操作：年度对账
    ("S15", 59.5, 63.5),                           # 操控：政策（实拍）
    ("S16", 63.5, 68.0),                           # 操控：外交（占位卡）
    ("S17", 68.0, 72.5),                           # 军事：军团（占位卡）
    ("S18", 72.5, 77.0),                           # 军事：列装/动员/行军（占位卡）
    ("S19", 77.0, 81.5),                           # 内容总览板
    ("S20", 81.5, 86.0),                           # 片名
    ("S21", 86.0, 88.0),                           # 行动卡（创意工坊）
    ("S22", 88.0, 90.0),                           # 定格
]

# (句号, 配音文本, 起, 窗口止)
LINES = [
    ("L01", "你的国家有 42 座城，", 0.35, 4.40),
    ("L02", "但你说得出，国库那 26 金是从哪来的吗？", 4.80, 8.90),
    ("L03", "原版的边界，是方块拼出来的锯齿。", 9.30, 13.40),
    ("L04", "这里的边界，是一笔一笔画出来的。", 13.85, 17.90),
    ("L05", "商队走真实寻路：陆路红线，海路紫线。", 18.30, 22.60),
    ("L06", "拉近看，标记跟着放大。", 22.40, 25.10),
    ("L07", "鼠标停在哪块领土上，按 K，这个国家就归你。", 25.35, 30.20),
    ("L08", "国名、人口、军队、稳定，都在这条上。", 30.40, 35.20),
    ("L09", "每座城四个阶层，税率你一条一条拉。", 35.35, 39.40),
    ("L10", "收得多，动荡跟着涨。", 39.90, 43.50),
    ("L11", "五本账：国库、城市金库、国王私帑、你的私库。", 43.80, 49.30),
    ("L12", "还有居民钱包。", 49.45, 51.40),
    ("L13", "年底自动对账，", 51.90, 54.70),
    ("L14", "账实不符，会被标出来。", 54.90, 59.30),
    ("L15", "政策能开、能升级、也能停，每一档都写清成本。", 59.55, 64.40),
    ("L16", "宣战、议和、结盟、条约、赠礼。", 64.60, 68.40),
    ("L17", "军团、统领、驻地、兵种、战绩。", 68.60, 72.50),
    ("L18", "列装、动员、行军，一步步落在地图上。", 72.70, 77.10),
    ("L19", "古典经济学，给 WorldBox 一本真账。", 77.30, 81.60),
    ("L20", "按 K，认领一个国家。", 81.90, 85.90),
    ("L21", "创意工坊搜索：古典经济学。", 86.20, 89.30),
]


def duraf(p):
    r = subprocess.run([FP, "-v", "error", "-show_entries", "format=duration",
                        "-of", "default=nw=1:nk=1", str(p)], capture_output=True, text=True)
    return float(r.stdout.strip())


def sh(cmd):
    return subprocess.run(cmd, check=True, capture_output=True, text=True)


# -------------------------------------------------------------------- 配音
def sapi(text, wav):
    ps = ("Add-Type -AssemblyName System.Speech;"
          "$s=New-Object System.Speech.Synthesis.SpeechSynthesizer;"
          "$s.SelectVoice('Microsoft Huihui Desktop');"
          "$s.SetOutputToWaveFile('%s');" % str(wav).replace("/", "\\") +
          "$s.Speak('%s');$s.Dispose()" % text.replace("'", ""))
    subprocess.run(["powershell", "-NoProfile", "-Command", ps], check=True)


async def tts_one(text, idx):
    import edge_tts
    mp3 = VO / ("vo%02d.mp3" % idx)
    raw = VO / ("raw%02d.wav" % idx)
    wav = VO / ("vo%02d.wav" % idx)
    src = "edge"
    try:
        await edge_tts.Communicate(text, VOICE, rate=RATE).save(str(mp3))
        src = "edge"
    except Exception as e:
        print("edge-tts 失败 L%02d: %s" % (idx, e), flush=True)
        sapi(text, raw)
        src = "sapi"
        mp3 = raw
    subprocess.run([FF, "-y", "-v", "error", "-i", str(mp3), "-ac", "1", "-ar", "48000",
                    "-c:a", "pcm_s16le", str(raw)], check=True)
    tf = ("silenceremove=start_periods=1:start_silence=0.04:start_threshold=-45dB,"
          "areverse,silenceremove=start_periods=1:start_silence=0.08:start_threshold=-45dB,areverse")
    subprocess.run([FF, "-y", "-v", "error", "-i", str(raw), "-af", tf, str(wav)], check=True)
    return src, duraf(wav)


async def do_tts(force=True):
    VO.mkdir(parents=True, exist_ok=True)
    for i, (tag, text, _a, _b) in enumerate(LINES, 1):
        wav = VO / ("vo%02d.wav" % i)
        if wav.exists() and not force:
            print("%s  %.3fs  (cached)  %s" % (tag, duraf(wav), text), flush=True)
            continue
        src, d = await tts_one(text, i)
        print("%s  %.3fs  %s  %s" % (tag, d, src, text), flush=True)
    tot = sum(duraf(VO / ("vo%02d.wav" % i)) for i in range(1, len(LINES) + 1))
    print("配音总长 %.2fs / 90.0s" % tot, flush=True)


def check_fit():
    bad = 0
    for i, (tag, text, a, b) in enumerate(LINES, 1):
        wav = VO / ("vo%02d.wav" % i)
        if not wav.exists():
            print("%s  缺 wav" % tag)
            continue
        d = duraf(wav)
        over = a + d - b
        flag = "OK " if over <= 0.05 else "超时"
        if over > 0.05:
            bad += 1
        nxt = LINES[i][2] if i < len(LINES) else TOTAL
        coll = (a + d) - nxt
        print("%s  %5.2f→%5.2f  %5.2fs  %s  超窗口 %+.2fs  压下一句 %+.2fs  %d字  %s"
               % (tag, a, a + d, d, flag, over, coll, len(text), text))
    print("超窗句数 %d / %d" % (bad, len(LINES)))
    return bad


def timeline():
    durs = [duraf(VO / ("vo%02d.wav" % i)) for i in range(1, len(LINES) + 1)]
    starts = [a for (_t, _x, a, _b) in LINES]
    return durs, starts


def cuts():
    return [(k, a, b) for (k, a, b) in SHOTS_TBL]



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
    SRC["v1"] = Image.open(ART / "_verify2" / "V1-kingdom-7tabs.png").convert("RGB")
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
    return stage.crop(box).resize((W, H), Image.Resampling.BOX)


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


def tag_layer(main, sub=None, y_top=660):
    """左下角标签：一条金线 + 主行 + 次行。"""
    lay = layer_frame()
    fm = ImageFont.truetype(FR, 34)
    fs = ImageFont.truetype(FR, 25)
    tmp = ImageDraw.Draw(Image.new("RGBA", (8, 8)))
    wmax = max(tmp.textlength(main, font=fm), tmp.textlength(sub or "", font=fs))
    w = int(wmax) + 120
    x0, y0 = 132, y_top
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


def ph_card_layer(label, head, words):
    """占位卡（骨架版）：标题 + 功能名。只写功能名，不写「在研／即将上线」。"""
    lay = layer_frame()
    cw, ch = 1420, 404
    x0, y0 = (W - cw) // 2, 288
    sc = layer_frame()
    ImageDraw.Draw(sc).rounded_rectangle((x0 - 6, y0 + 12, x0 + cw + 6, y0 + ch + 14),
                                         radius=20, fill=(0, 0, 0, 150))
    lay.alpha_composite(sc.filter(ImageFilter.GaussianBlur(26)))
    d = ImageDraw.Draw(lay)
    d.rounded_rectangle((x0, y0, x0 + cw, y0 + ch), radius=18,
                        fill=(9, 12, 18, 214), outline=(232, 198, 122, 120), width=2)
    d.rectangle((x0 + 44, y0 + 40, x0 + 44 + 62, y0 + 44), fill=GOLD + (235,))
    fk = ImageFont.truetype(FR, 29)
    fh = ImageFont.truetype(FB, 78)
    fw = ImageFont.truetype(FB, 46)
    fd = ImageFont.truetype(FR, 25)
    draw_sp(d, (x0 + 120, y0 + 26), label, fk, (236, 210, 160, 240), sp=7)
    d.text((x0 + 50, y0 + 92), head, font=fh, fill=(252, 250, 244, 252))
    gap = 42
    widths = [d.textlength(w, font=fw) for w in words]
    total = sum(widths) + gap * (len(words) - 1)
    while total > cw - 120 and fw.size > 26:
        fw = ImageFont.truetype(FB, fw.size - 2)
        widths = [d.textlength(w, font=fw) for w in words]
        total = sum(widths) + gap * (len(words) - 1)
    x = x0 + (cw - total) / 2
    ytxt = y0 + ch - 116
    d.rectangle((x0 + 50, ytxt - 36, x0 + cw - 50, ytxt - 34), fill=(232, 198, 122, 55))
    for i, w in enumerate(words):
        d.text((x, ytxt), w, font=fw, fill=(236, 216, 176, 250))
        x += widths[i]
        if i < len(words) - 1:
            d.text((x + gap / 2 - 7, ytxt + 14), "·", font=fd, fill=GOLD + (210,))
            x += gap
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



# --------------------------------------------------------------- 分镜舞台
ROAD_RED = (214, 84, 66)
ROAD_PURPLE = (168, 122, 226)

# 商队路线（舞台归一化坐标，示意 A* 折线；后期合成，非游戏内截图）
ROAD_LAND = [(0.10, 0.72), (0.24, 0.60), (0.38, 0.52), (0.52, 0.46), (0.67, 0.37), (0.81, 0.28)]
ROAD_SEA = [(0.46, 0.20), (0.58, 0.34), (0.68, 0.47), (0.78, 0.58), (0.88, 0.66)]

CARD_ECO = None
CARD_KB = None


def ring_on_stage(stage, rect, src_rect, cell, pad=6):
    """在卡片上圈出一格（stage 坐标，随相机一起缩放）。"""
    x0, y0, w, h = rect
    sx0, sy0, sx1, sy1 = src_rect
    sc = h / float(sy1 - sy0)
    cx0 = x0 + (cell[0] - sx0) * sc - pad
    cy0 = y0 + (cell[1] - sy0) * sc - pad
    cx1 = x0 + (cell[2] - sx0) * sc + pad
    cy1 = y0 + (cell[3] - sy0) * sc + pad
    ImageDraw.Draw(stage).rounded_rectangle((cx0, cy0, cx1, cy1), radius=12,
                                           outline=(178, 96, 32, 225), width=5)


def build_stages():
    s = load_src()
    ov, zo, kb, eco, led, pol, brd, cov = (s["ov"], s["zo"], s["kb"], s["eco"],
                                           s["led"], s["pol"], s["brd"], s["cov"])
    st = {}

    # S01 钩子：满幅地图
    st["S01"] = cover_fit(ov.crop((380, 60, 2560, 1290)), SW, SH).convert("RGBA")

    # S02 王国信息条：圈住「26 金库」
    stg = backdrop("map", blur=17, dark=0.32).copy()
    r2 = place(stg, card(kb, 350, rect=(10, 0, 1030, 208), gain=1.05), 0.520, 0.440)
    ring_on_stage(stg, r2, (10, 0, 1030, 208), (148, 22, 396, 110))
    st["S02"] = stg

    # S03 边界 / S04 铭牌
    st["S03"] = cover_fit(ov.crop((700, 180, 2300, 1080)), SW, SH).convert("RGBA")
    st["S04"] = cover_fit(ov.crop((1000, 170, 2400, 958)), SW, SH).convert("RGBA")

    # S05 商队 · 陆路 / S06 商队 · 海路
    stg = cover_fit(ov.crop((520, 180, 2360, 1215)), SW, SH).convert("RGBA")
    st["S05"] = bake_route(stg, route_points(ROAD_LAND), ROAD_RED)
    stg = cover_fit(ov.crop((900, 150, 2360, 971)), SW, SH).convert("RGBA")
    st["S06"] = bake_route(stg, route_points(ROAD_SEA), ROAD_PURPLE)

    # S07 按 K 认领
    st["S07"] = cover_fit(ov.crop((700, 200, 2340, 1122)), SW, SH).convert("RGBA")

    # S08 王国面板（拟真化 UI · 7 页签）：去掉标题栏与金框，只留面板本体
    # 面板本体约 1.99:1，硬裁 16:9 会切掉「城市 / 富足」与「外交·战争」页签，
    # 故按本片既有卡片语法放在压暗地图上 —— 成片仍是 16:9。
    stg = backdrop("map", blur=20, dark=0.30).copy()
    place(stg, card(s["v1"], 740, rect=(322, 424, 2226, 1332), gain=1.02), 0.500, 0.460)
    st["S08"] = stg

    # S09 御前页 + 阶层圈选
    stg = backdrop("map", blur=18, dark=0.30).copy()
    r9 = place(stg, card(eco, 720, rect=(0, 0, 1008, 692)), 0.480, 0.420)
    ring_on_stage(stg, r9, (0, 0, 1008, 692), (486, 286, 1006, 424), pad=10)
    st["S09"] = stg

    # S10 阶层区放大
    stg = backdrop("map", blur=20, dark=0.34).copy()
    place(stg, card(eco, 520, rect=(496, 268, 1004, 434)), 0.500, 0.430)
    st["S10"] = stg

    # S11 / S12 五本账版式
    st["S11"] = backdrop("zoom", blur=18, dark=0.34)
    st["S12"] = backdrop("map", blur=20, dark=0.30)

    # S13 抉择事件卡
    stg = backdrop("zoom", blur=16, dark=0.34).copy()
    place(stg, card(led, 700, rect=(14, 120, 694, 700)), 0.430, 0.400)
    st["S13"] = stg

    # S14 对账：小卡 + 右侧引文
    stg = backdrop("map", blur=18, dark=0.36).copy()
    place(stg, card(led, 520, rect=(14, 120, 694, 700)), 0.270, 0.420)
    st["S14"] = stg

    # S15 法令页（整幅实拍）
    st["S15"] = cover_fit(pol.crop((180, 120, 2420, 1380)), SW, SH).convert("RGBA")

    st["S16"] = backdrop("map", blur=20, dark=0.24, fx=0.50, fy=0.42)
    st["S17"] = backdrop("zoom", blur=20, dark=0.24, fx=0.46, fy=0.50)
    st["S18"] = backdrop("map", blur=22, dark=0.22, fx=0.54, fy=0.46)

    st["S19"] = cover_fit(brd, SW, SH).convert("RGBA")

    art = backdrop("art", blur=6, dark=0.48, sat=0.80, fx=0.50, fy=0.42).copy()
    a = np.asarray(art.convert("RGB")).astype(np.float32)
    xs = np.linspace(0.0, 1.0, SW, dtype=np.float32)[None, :, None]
    a = a * (0.98 - 0.70 * np.clip((0.74 - xs) / 0.74, 0, 1) ** 1.4)
    art = Image.fromarray(np.clip(a, 0, 255).astype(np.uint8), "RGB").convert("RGBA")
    st["S20"] = art
    st["S21"] = art
    st["S22"] = art
    return st


CAM = {
    "S01": ((1.00, 0.50, 0.50), (1.08, 0.52, 0.47)),
    "S02": ((1.00, 0.52, 0.44), (1.05, 0.53, 0.43)),
    "S03": ((1.04, 0.50, 0.50), (1.16, 0.53, 0.47)),
    "S04": ((1.06, 0.50, 0.46), (1.00, 0.49, 0.49)),
    "S05": ((1.00, 0.47, 0.52), (1.05, 0.50, 0.50)),
    "S06": ((1.00, 0.50, 0.50), (1.06, 0.52, 0.48)),
    "S07": ((1.06, 0.48, 0.52), (1.14, 0.53, 0.50)),
    "S08": ((1.00, 0.50, 0.460), (1.03, 0.51, 0.460)),
    "S09": ((1.00, 0.48, 0.42), (1.05, 0.49, 0.43)),
    "S10": ((1.02, 0.50, 0.43), (1.08, 0.52, 0.44)),
    "S11": ((1.00, 0.50, 0.50), (1.04, 0.50, 0.50)),
    "S12": ((1.04, 0.50, 0.50), (1.08, 0.51, 0.49)),
    "S13": ((1.00, 0.43, 0.40), (1.05, 0.44, 0.40)),
    "S14": ((1.00, 0.44, 0.42), (1.05, 0.45, 0.42)),
    "S15": ((1.00, 0.48, 0.45), (1.06, 0.49, 0.45)),
    "S16": ((1.00, 0.50, 0.50), (1.03, 0.50, 0.50)),
    "S17": ((1.00, 0.50, 0.50), (1.03, 0.50, 0.50)),
    "S18": ((1.00, 0.50, 0.50), (1.03, 0.50, 0.50)),
    "S19": ((1.00, 0.50, 0.50), (1.05, 0.51, 0.49)),
    "S20": ((1.00, 0.50, 0.48), (1.02, 0.50, 0.48)),
    "S21": ((1.00, 0.50, 0.50), (1.00, 0.50, 0.50)),
    "S22": ((1.00, 0.50, 0.50), (1.00, 0.50, 0.50)),
}

KICKER = {}
for _k in ("S03", "S04", "S05", "S06"):
    KICKER[_k] = "地图显示"
for _k in ("S07", "S08", "S09", "S10", "S11", "S12", "S13", "S14"):
    KICKER[_k] = "国家操作"
for _k in ("S15", "S16", "S17", "S18"):
    KICKER[_k] = "维多利亚式操控"


def cam_state(k, t, t0, t1):
    u = ease((max(t0, min(t1, t)) - t0) / max(1e-6, (t1 - t0)))
    (z0, x0, y0), (z1, x1, y1) = CAM[k]
    return (z0 + (z1 - z0) * u, x0 + (x1 - x0) * u, y0 + (y1 - y0) * u)


def to_scr(x, y, z, cx, cy):
    bx, by, cw, ch = cam_box(z, cx, cy)
    return ((x - bx) * (W / cw), (y - by) * (H / ch))


def fadeio(tl, dur, a=0.22, b=0.22):
    return max(0.0, min(1.0, tl / a, (dur - tl) / b))


def decor(k, img, tl, dur, t_abs, z, cx, cy):
    lay = layer_frame()
    if k == "S01":
        lay.alpha_composite(stat_layer("42", "座城", fadeio(tl, dur, 0.35, 0.30)))
    elif k == "S03":
        lay.alpha_composite(fade(tag_layer("地图 · 重画的边界", "原版那种方块锯齿不见了"),
                                 fadeio(tl, dur, 0.45, 0.30)))
    elif k == "S04":
        lay.alpha_composite(fade(tag_layer("国名顺着领土排开", "整串落在本国境内"),
                                 fadeio(tl, dur, 0.45, 0.30)))
    elif k in ("S05", "S06"):
        pts = ROAD_LAND if k == "S05" else ROAD_SEA
        col = ROAD_RED if k == "S05" else ROAD_PURPLE
        name = "陆路 · 红线" if k == "S05" else "海路 · 紫线"
        sp = [to_scr(x * SW, y * SH, z, cx, cy) for (x, y) in pts]
        seg = path_len(sp)
        tot = sum(seg)
        s_l = [((tl * 96.0) % max(1.0, tot), 0.0),
               ((tl * 96.0 + 0.45 * tot) % max(1.0, tot), 0.5)]
        lay.alpha_composite(marker_layer(sp, seg, s_l, col))
        lay.alpha_composite(fade(tag_layer(name, "标记跟着缩放变大"), fadeio(tl, dur, 0.45, 0.30)))
    elif k == "S07":
        gx, gy = to_scr(SW * 0.545, SH * 0.520, z, cx, cy)
        lay.alpha_composite(fade(glow_layer(gx, gy, 260, 200, 78), fadeio(tl, dur, 0.5, 0.3)))
        lay.alpha_composite(fade(claim_chip_layer(tl), fadeio(tl, dur, 0.5, 0.3)))
    elif k == "S10":
        lay.alpha_composite(fade(tag_layer("四个阶层，四条税率", "收得多，动荡跟着涨", 762),
                                 fadeio(tl, dur, 0.45, 0.30)))
    elif k in ("S11", "S12"):
        lay.alpha_composite(ledger5_layer(tl + (0.0 if k == "S11" else 2.6)))
    elif k == "S13":
        lay.alpha_composite(fade(tag_layer("库蠹为患", "账实不符会被摆到台面上", 788),
                                 fadeio(tl, dur, 0.45, 0.30)))
    elif k == "S14":
        lay.alpha_composite(fade(quote_layer(), fadeio(tl, dur, 0.45, 0.25)))
    elif k == "S15":
        lay.alpha_composite(fade(tag_layer("政策 · 法令", "每条都标着花费与效果", 726),
                                 fadeio(tl, dur, 0.45, 0.30)))
    elif k == "S16":
        lay.alpha_composite(fade(ph_card_layer("外交", "一页之内",
                                               ["宣战", "议和", "结盟", "条约", "赠礼"]),
                                 fadeio(tl, dur, 0.40, 0.28)))
    elif k == "S17":
        lay.alpha_composite(fade(ph_card_layer("军事 · 军团", "军团有名有姓",
                                               ["军团", "统领", "驻地", "兵种", "战绩"]),
                                 fadeio(tl, dur, 0.40, 0.28)))
    elif k == "S18":
        lay.alpha_composite(fade(ph_card_layer("军事 · 行军", "一步接一步",
                                               ["列装", "动员", "行军"]),
                                 fadeio(tl, dur, 0.40, 0.28)))
    elif k in ("S20", "S21", "S22"):
        lay.alpha_composite(end_card_layer(t_abs))
    return lay


def quote_layer():
    """S14：右侧引文块（原文来自「库蠹为患」抉择事件，不加注释）。"""
    lay = layer_frame()
    x0, y0 = 1010, 470
    sc = layer_frame()
    ImageDraw.Draw(sc).rectangle((x0 - 46, y0 - 46, x0 + 720, y0 + 300), fill=(6, 9, 15, 120))
    lay.alpha_composite(sc.filter(ImageFilter.GaussianBlur(60)))
    d = ImageDraw.Draw(lay)
    fk = ImageFont.truetype(FR, 26)
    fq = ImageFont.truetype(FB, 48)
    fn = ImageFont.truetype(FR, 26)
    draw_sp(d, (x0, y0), "年度对账", fk, GOLD + (240,), sp=6)
    d.text((x0, y0 + 52), "账实不符", font=fq, fill=(252, 248, 240, 250))
    d.text((x0, y0 + 128), "管库蠹吏上下其手，亏空如滚雪", font=fn, fill=(212, 214, 220, 226))
    d.text((x0, y0 + 168), "—— 库蠹为患 · 抉择事件原文", font=fn, fill=(176, 178, 186, 190))
    d.rectangle((x0, y0 + 216, x0 + 300, y0 + 219), fill=(232, 198, 122, 200))
    return lay


def frame(t, stages, shots, cues):
    act = []
    for i, (k, t0, t1) in enumerate(shots):
        a = t0 - (XF if i > 0 else 0.0)
        b = t1 + (XF if i < len(shots) - 1 else 0.0)
        if a <= t <= b:
            act.append((i, k, t0, t1))
    img = None
    for i, k, t0, t1 in act:
        z, cx, cy = cam_state(k, t, t0, t1)
        img2 = camera(stages[k], z, cx, cy)
        img2.alpha_composite(decor(k, img2, t - t0, t1 - t0, t, z, cx, cy))
        if img is None:
            img = img2
        else:
            al = min(1.0, max(0.0, (t - t0) / XF))
            img = Image.blend(img, img2, al)
    for k, t0, t1 in shots:
        if t0 <= t <= t1:
            seg = KICKER.get(k)
            if seg:
                fa = min(1.0, (t - t0) / 0.30, (t1 - t) / 0.25)
                if fa > 0:
                    img.alpha_composite(fade(kicker_layer(seg), fa))
            break
    img.alpha_composite(bottom_scrim())
    for a, b, txt, ly in cues:
        if a <= t <= b:
            img.alpha_composite(ly)
            break
    return img.convert("RGB")


# ------------------------------------------------------- 性能层：静态层缓存
# 2700 帧逐帧重建高斯模糊不现实；静态覆盖层按参数缓存一次，逐帧只做 alpha 合成。
_MEMO = {}

_tag_impl = tag_layer


def tag_layer(main, sub=None, y_top=660):
    k = ("tag", main, sub, y_top)
    v = _MEMO.get(k)
    if v is None:
        v = _tag_impl(main, sub, y_top)
        _MEMO[k] = v
    return v


_kick_impl = kicker_layer


def kicker_layer(text):
    k = ("kick", text)
    v = _MEMO.get(k)
    if v is None:
        v = _kick_impl(text)
        _MEMO[k] = v
    return v


_stat_impl = stat_layer


def stat_layer(num, unit, a=1.0):
    k = ("stat", num, unit)
    v = _MEMO.get(k)
    if v is None:
        v = _stat_impl(num, unit, 1.0)
        _MEMO[k] = v
    return fade(v, a)


_chip_impl = claim_chip_layer


def claim_chip_layer(t_local=0.0):
    v = _MEMO.get("chip")
    if v is None:
        v = _chip_impl(0.0)
        _MEMO["chip"] = v
    return v


_glow_impl = glow_layer


def glow_layer(cx, cy, rx, ry, alpha=70):
    k = ("glow", int(cx // 8), int(cy // 8), int(rx), int(ry), int(alpha))
    v = _MEMO.get(k)
    if v is None:
        v = _glow_impl(cx, cy, rx, ry, alpha)
        _MEMO[k] = v
    return v


_ph_impl = ph_card_layer


def ph_card_layer(label, head, words):
    k = ("ph", label, head, tuple(words))
    v = _MEMO.get(k)
    if v is None:
        v = _ph_impl(label, head, list(words))
        _MEMO[k] = v
    return v


_quote_impl = quote_layer


def quote_layer():
    v = _MEMO.get("quote")
    if v is None:
        v = _quote_impl()
        _MEMO["quote"] = v
    return v


_keycap_impl = keycap_layer


def keycap_layer(x, y, size=96, lab="K"):
    k = ("keycap", int(x), int(y), int(size), lab)
    v = _MEMO.get(k)
    if v is None:
        v = _keycap_impl(x, y, size, lab)
        _MEMO[k] = v
    return v


_L5 = {}
_L5_FONTS = None


def ledger5_layer(t_local):
    """五本账：模糊底色只做一次，逐行按 alpha 直接绘制。"""
    global _L5_FONTS
    if "scrim" not in _L5:
        sc = layer_frame()
        ImageDraw.Draw(sc).rectangle((0, 210, 1180, 930), fill=(6, 9, 15, 110))
        _L5["scrim"] = sc.filter(ImageFilter.GaussianBlur(70))
        _L5_FONTS = (ImageFont.truetype(FR, 30), ImageFont.truetype(FB, 54),
                     ImageFont.truetype(FR, 24), ImageFont.truetype(FR, 23))
    lay = _L5["scrim"].copy()
    d = ImageDraw.Draw(lay)
    fh, fn, fr_, fi = _L5_FONTS
    x0, y0, rh = 300, 292, 118
    a_h = max(0.0, min(1.0, (t_local - 0.10) / 0.35))
    if a_h > 0:
        d.rectangle((x0, y0 - 30, x0 + 1010, y0 - 28), fill=(232, 198, 122, int(120 * a_h)))
        d.text((x0, y0 - 78), "五本账", font=fh, fill=GOLD + (int(230 * a_h),))
    rows = [("国库", "王国金库：进贡与岁入汇到这里"),
            ("城市金库", "每座城自己的钱，逐城结算"),
            ("国王私帑", "国库年流入按比例划给国王"),
            ("你的私库", "认领之后，归你调遣"),
            ("个人钱包", "居民、城主、士兵手里的现金")]
    for i, (nm, role) in enumerate(rows):
        aa = max(0.0, min(1.0, (t_local - 0.45 - 0.52 * i) / 0.32))
        if aa <= 0:
            continue
        yy = y0 + i * rh + int((1 - aa) * 16)
        d.text((x0, yy + 14), "%02d" % (i + 1), font=fi, fill=GOLD_D + (int(200 * aa),))
        d.text((x0 + 58, yy), nm, font=fn, fill=(250, 248, 242, int(245 * aa)))
        d.text((x0 + 62, yy + 66), role, font=fr_, fill=(198, 200, 206, int(205 * aa)))
        d.rectangle((x0 + 62, yy + 100, x0 + 1010, yy + 101), fill=(232, 198, 122, int(44 * aa)))
    return lay


# ------------------------------------------------------------------ 字幕
_SUB = {}


def sub_layer(txt):
    if txt not in _SUB:
        _SUB[txt] = subtitle_layer(txt)
    return _SUB[txt]


def sub_cues(durs, starts):
    cues = []
    for i, (tag, text, a, b) in enumerate(LINES):
        d = durs[i]
        end = min(a + d, b + 0.35)
        if i + 1 < len(starts):
            end = min(end, starts[i + 1] - 0.06)
        if end - a < 0.8:
            end = a + 0.8
        cues.append((a, end, text, sub_layer(text)))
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


# ------------------------------------------------------------------ 音频
def make_bed(sr, n, hits):
    chords = [[261.63, 329.63, 392.00], [196.00, 246.94, 293.66],
              [220.00, 261.63, 329.63], [174.61, 220.00, 261.63],
              [233.08, 293.66, 349.23], [196.00, 246.94, 329.63],
              [174.61, 261.63, 349.23], [196.00, 261.63, 392.00],
              [220.00, 261.63, 329.63], [174.61, 220.00, 261.63]]
    seg = n // len(chords)
    out = np.zeros(n, dtype=np.float32)
    for ci, ch in enumerate(chords):
        a0 = ci * seg
        a1 = n if ci == len(chords) - 1 else (ci + 1) * seg
        ln = a1 - a0
        tt = np.arange(ln, dtype=np.float32) / sr
        env = np.minimum(1.0, tt / 2.2) * np.minimum(1.0, (ln / sr - tt) / 2.2)
        env = np.clip(env, 0, 1) ** 1.15
        acc = np.zeros(ln, dtype=np.float32)
        for f0 in ch:
            for h, amp in ((1.0, 1.0), (2.0, 0.26), (3.0, 0.08)):
                acc += amp * np.sin(2 * np.pi * f0 * h * tt + (ci * 1.7 + f0) % 6.283)
        acc = acc / len(ch)
        lfo = 0.82 + 0.18 * np.sin(2 * np.pi * 0.09 * tt - 1.1)
        out[a0:a1] += acc * env * lfo
    out = out * 0.050
    for si in hits:
        i0 = int(si * sr)
        ln = int(0.34 * sr)
        if i0 + ln >= n or i0 < 0:
            continue
        tt = np.arange(ln, dtype=np.float32) / sr
        f = 82.0 * np.exp(-3.2 * tt) + 46.0
        hit = np.sin(2 * np.pi * np.cumsum(f) / sr) * np.exp(-9.0 * tt)
        out[i0:i0 + ln] += hit.astype(np.float32) * 0.110
    fi, fo = int(1.4 * sr), int(2.4 * sr)
    out[:fi] *= np.linspace(0, 1, fi, dtype=np.float32)
    out[-fo:] *= np.linspace(1, 0, fo, dtype=np.float32)
    return out


def build_audio(durs, starts, out):
    sr = 48000
    n = int(TOTAL * sr)
    vo = np.zeros(n, dtype=np.float32)
    for i, (tag, text, a, _b) in enumerate(LINES):
        with wave.open(str(VO / ("vo%02d.wav" % (i + 1)))) as w:
            arr = np.frombuffer(w.readframes(w.getnframes()), dtype=np.int16).astype(np.float32) / 32768.0
        i0 = int(a * sr)
        seg_ = arr[: max(0, n - i0)]
        vo[i0:i0 + len(seg_)] += seg_
    pk = float(np.max(np.abs(vo))) or 1.0
    vo = vo / pk * 0.74
    bed = make_bed(sr, n, [0.0, 25.0, 59.5, 77.0, 86.0])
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


def loudnorm(inp, out):
    p = subprocess.run([FF, "-hide_banner", "-nostats", "-i", str(inp), "-af",
                        "loudnorm=I=-16:TP=-1.5:LRA=11:print_format=json", "-f", "null", "-"],
                       capture_output=True, text=True)
    s = p.stderr
    d = json.loads(s[s.rfind("{"): s.rfind("}") + 1])
    af = ("loudnorm=I=-16:TP=-2.0:LRA=11:measured_I=" + d["input_i"] +
          ":measured_LRA=" + d["input_lra"] + ":measured_TP=" + d["input_tp"] +
          ":measured_thresh=" + d["input_thresh"] + ":offset=" + d["target_offset"] + ":linear=true")
    sh([FF, "-y", "-v", "error", "-i", str(inp), "-af", af, "-ar", "48000", "-ac", "2", str(out)])
    return d


def measure(path):
    p = subprocess.run([FF, "-hide_banner", "-nostats", "-i", str(path), "-af",
                        "loudnorm=I=-16:TP=-1.5:print_format=json", "-f", "null", "-"],
                       capture_output=True, text=True)
    s = p.stderr
    return json.loads(s[s.rfind("{"): s.rfind("}") + 1])


# -------------------------------------------------------------------- 主
def main():
    mode = sys.argv[1] if len(sys.argv) > 1 else "all"
    TMP.mkdir(parents=True, exist_ok=True)
    QC.mkdir(parents=True, exist_ok=True)
    if mode == "tts":
        asyncio.run(do_tts())
        check_fit()
        return
    durs, starts = timeline()
    shots = cuts()
    all_cues = sub_cues(durs, starts)
    # 片尾卡本身写着「创意工坊搜索」，最后一句不再烧字幕，避免同屏重复
    cues = [c for c in all_cues if c[0] < 85.9]
    (TMP / "timeline.json").write_text(json.dumps(
        dict(shots=shots, lines=[(l[0], l[2], l[2] + durs[i]) for i, l in enumerate(LINES)],
             total=TOTAL, freeze=FREEZE_AT), ensure_ascii=False, indent=1), encoding="utf-8")
    for k, a, b in shots:
        print("  %s %6.2f -> %6.2f  (%.2fs)" % (k, a, b, b - a), flush=True)
    print("  镜数 %d  总长 %.2fs" % (len(shots), shots[-1][2]), flush=True)
    if mode == "check":
        check_fit()
        return
    if mode == "probe":
        stages = build_stages()
        pdir = HERE / "_probe"
        pdir.mkdir(exist_ok=True)
        for n, (k, a, b) in enumerate(shots, 1):
            img = frame((a + b) / 2, stages, shots, cues)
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
            if i % 120 == 0:
                print("frame %d / %d" % (i, nfr), flush=True)
        proc.stdin.close()
        proc.wait()
        print("render done", flush=True)
    if mode in ("all", "audio"):
        build_audio(durs, starts, TMP / "mix.wav")
        d = loudnorm(TMP / "mix.wav", TMP / "mix_norm.wav")
        print("loudnorm 前 %s LUFS / TP %s" % (d.get("input_i"), d.get("input_tp")), flush=True)
    if mode in ("all", "mux"):
        out = HERE / "zh_90s_v2.mp4"
        sh([FF, "-y", "-v", "error", "-i", str(TMP / "video_raw.mp4"), "-i", str(TMP / "mix_norm.wav"),
            "-c:v", "copy", "-c:a", "aac", "-b:a", "192k", "-ar", "48000", "-ac", "2",
            "-shortest", "-movflags", "+faststart", str(out)])
        write_srt(all_cues, HERE / "zh.srt")
        picks = [2.0, 27.5, 32.5, 37.0, 46.5, 56.5, 66.0, 88.5]
        for i, t in enumerate(picks, 1):
            sh([FF, "-y", "-v", "error", "-ss", "%.2f" % t, "-i", str(out),
                "-frames:v", "1", str(QC / ("qc_%02d_t%05.1f.png" % (i, t)))])
        m = measure(out)
        print("FINAL %.3fs  I=%s LUFS  TP=%s dBTP" % (duraf(out), m["input_i"], m["input_tp"]), flush=True)


if __name__ == "__main__":
    main()