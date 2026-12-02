# -*- coding: utf-8 -*-
from PIL import Image, ImageDraw, ImageFont
from pathlib import Path
import os, math

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / 'docs' / 'mockups'
OUT.mkdir(parents=True, exist_ok=True)
W, H = 1440, 900

def font(sz):
    for p in ('C:/Windows/Fonts/msyh.ttc', 'C:/Windows/Fonts/simhei.ttf'):
        if os.path.exists(p):
            try:
                return ImageFont.truetype(p, sz)
            except Exception:
                pass
    return ImageFont.load_default()

INK = (46, 40, 32, 255)
INK2 = (96, 88, 74, 255)
RED = (132, 32, 30, 255)
GOLD = (128, 88, 26, 255)
CYAN = (20, 84, 100, 255)
BROWN = (110, 70, 30, 255)

plate = Image.open(ROOT / 'GameResources' / 'ui' / 'panels' / 'kingdom_plate_v2.png').convert('RGBA').resize((W, H), Image.LANCZOS)
ov = Image.new('RGBA', (W, H), (0, 0, 0, 0))
d = ImageDraw.Draw(ov, 'RGBA')

# ── 书页主体（打开的一本账册） ──
BX0, BY0, BX1, BY1 = 96, 108, 1344, 812
d.rounded_rectangle([BX0 + 8, BY0 + 10, BX1 + 8, BY1 + 10], radius=8, fill=(0, 0, 0, 110))
d.rounded_rectangle([BX0, BY0, BX1, BY1], radius=8, fill=(238, 231, 210, 255), outline=(150, 138, 110, 255), width=2)
# 纸纹
for y in range(BY0 + 10, BY1 - 8, 11):
    d.line([BX0 + 10, y, BX1 - 10, y], fill=(214, 204, 178, 55), width=1)
# 书脊（中缝）
gx = (BX0 + BX1) // 2
for i in range(22):
    a = int(70 * (1 - i / 22.0))
    d.line([gx - 11 + i, BY0 + 8, gx - 11 + i, BY1 - 8], fill=(120, 108, 86, a), width=1)
d.line([gx, BY0 + 10, gx, BY1 - 10], fill=(150, 138, 110, 200), width=1)
# 右侧书口（页边叠层）
for i in range(5):
    d.line([BX1 - 6 - i * 2, BY0 + 14, BX1 - 6 - i * 2, BY1 - 14], fill=(206, 196, 170, 200), width=1)

# ── 标题与印章 ──
d.text((W / 2 - 40, 40), '内 阁', font=font(30), fill=RED)
d.rectangle([W / 2 - 150, 34, W / 2 - 112, 72], outline=(168, 40, 36, 255), width=3)
d.text((W / 2 - 143, 44), '凌', font=font(20), fill=(168, 40, 36, 255))
d.text((BX0 + 26, 122), '第 18 年 · 冬', font=font(12), fill=INK2)
d.text((BX1 - 190, 122), '结算：第 12 年 已完成', font=font(12), fill=CYAN)

# ── 左页：君主 + 账目 ──
LX = BX0 + 60
d.rounded_rectangle([LX, 152, LX + 64, 216], radius=5, fill=(228, 219, 196, 255), outline=(150, 138, 110, 255), width=2)
d.ellipse([LX + 16, 162, LX + 48, 194], fill=(196, 176, 132, 255))
d.rectangle([LX + 20, 188, LX + 44, 206], fill=(120, 96, 60, 255))
d.text((LX + 78, 156), '毛竹', font=font(22), fill=RED)
d.text((LX + 78, 184), '在位 12 年 · 军国主义 · 凌国', font=font(12), fill=INK2)
d.text((LX + 78, 204), '换国冷却 8 年', font=font(11), fill=BROWN)
d.line([LX, 226, gx - 40, 226], fill=(150, 138, 110, 200), width=2)

def ledger(y, label, value, color=INK, indent=0, size=15, value_x=None):
    lx = LX + indent
    vx = (value_x if value_x is not None else gx - 60)
    d.text((lx, y), label, font=font(12), fill=INK2)
    tw = d.textlength(value, font=font(size))
    d.text((vx - tw, y - 3), value, font=font(size), fill=color)
    lw = d.textlength(label, font=font(12))
    x = lx + lw + 8
    while x < vx - tw - 10:
        d.point((x, y + 8), fill=(150, 138, 110, 200))
        x += 6

d.text((LX, 238), '本 年 账 目', font=font(15), fill=RED)
d.line([LX, 262, gx - 40, 262], fill=(150, 138, 110, 180), width=1)
ledger(276, '收入', '+2,120 金', CYAN, 0, 18)
ledger(306, '支出', '-1,308 金', BROWN, 0, 18)
ledger(336, '净额', '+812 金', GOLD, 0, 18)
d.line([LX, 368, gx - 40, 368], fill=(150, 138, 110, 140), width=1)
for i, (l, v) in enumerate([('税收', '1,420'), ('贸易', '540'), ('垄断', '160'), ('损耗', '-48')]):
    ledger(384 + i * 26, l, v, CYAN if i < 3 else RED, 10, 13, LX + 300)
for i, (l, v) in enumerate([('军费', '620'), ('建设', '380'), ('行政', '220'), ('救济', '88')]):
    ledger(384 + i * 26, l, v, INK, 330, 13, gx - 60)

d.text((LX, 500), '近 期 史 书', font=font(15), fill=RED)
d.line([LX, 524, gx - 40, 524], fill=(150, 138, 110, 180), width=1)
for i, (yr, s) in enumerate([('12', '与越国签订通商条约'), ('11', '颁布庆典诏令，稳定 +4'), ('9', '认领凌国，继承金库 3,200'), ('6', '麦酒垄断生效，年入 +160')]):
    y = 540 + i * 28
    d.text((LX, y), '第 ' + yr + ' 年', font=font(11), fill=INK2)
    d.text((LX + 96, y), s, font=font(13), fill=INK)
    d.point((LX + 88, y + 8), fill=(150, 138, 110, 200))

# ── 右页：朝局 + 诏令 + 退场 ──
RX = gx + 44
d.text((RX, 152), '朝 局', font=font(15), fill=RED)
d.line([RX, 176, BX1 - 60, 176], fill=(150, 138, 110, 180), width=1)
for i, (l, v, c) in enumerate([('稳定度', '100', GOLD), ('压力', '12', INK), ('军力', '8 支军团', INK), ('港口城', '3 座', INK), ('待决国事', '0 件（在朝议窗处理）', INK2)]):
    y = 190 + i * 26
    d.text((RX, y), l, font=font(12), fill=INK2)
    tw = d.textlength(v, font=font(13))
    d.text((BX1 - 60 - tw, y - 1), v, font=font(13), fill=c)

d.text((RX, 340), '诏 令', font=font(15), fill=RED)
d.line([RX, 364, BX1 - 60, 364], fill=(150, 138, 110, 180), width=1)
# 印章式按钮
stamps = [('召见枢臣', 380), ('巡视城防', 380), ('颁布庆典', 470), ('接见使节', 470)]
for i, (name, _) in enumerate(stamps):
    bx = RX + (i % 2) * 208
    by = 380 + (i // 2) * 92
    d.ellipse([bx + 26, by, bx + 122, by + 92], outline=(168, 40, 36, 235), width=3)
    d.ellipse([bx + 33, by + 7, bx + 115, by + 85], outline=(168, 40, 36, 120), width=1)
    tw = d.textlength(name[:2], font=font(16))
    d.text((bx + 74 - tw / 2, by + 26), name[:2], font=font(16), fill=(168, 40, 36, 255))
    tw2 = d.textlength(name[2:], font=font(12))
    d.text((bx + 74 - tw2 / 2, by + 50), name[2:], font=font(12), fill=(168, 40, 36, 255))

d.text((RX, 574), '治 理', font=font(15), fill=RED)
d.line([RX, 598, BX1 - 60, 598], fill=(150, 138, 110, 180), width=1)
d.rounded_rectangle([RX, 612, RX + 300, 656], radius=6, fill=(226, 206, 196, 255), outline=(168, 40, 36, 235), width=2)
d.text((RX + 22, 622), '退出国家扮演（需二次确认）', font=font(14), fill=(150, 36, 34, 255))
d.text((RX, 668), '退出后金库清零、政策解除，可随时重新认领', font=font(11), fill=INK2)

# ── 页签（右侧竖排） ──
tabs = ['御前', '政策', '法令', '外交', '经济线']
for i, t in enumerate(tabs):
    ty = BY0 + 60 + i * 92
    on = (i == 0)
    d.rounded_rectangle([BX1 - 4, ty, BX1 + 46, ty + 78], radius=5,
                        fill=(232, 220, 194, 255) if on else (216, 206, 182, 255),
                        outline=(150, 138, 110, 255), width=2 if on else 1)
    d.text((BX1 + 12, ty + 10), t[0], font=font(15), fill=RED if on else INK2)
    d.text((BX1 + 12, ty + 34), t[1] if len(t) > 1 else '', font=font(13), fill=RED if on else INK2)
    if on:
        d.line([BX1 - 4, ty + 6, BX1 - 4, ty + 72], fill=(168, 40, 36, 220), width=3)

# 底注
d.text((BX0 + 30, BY1 - 34), '御前 · 第 18 年账册', font=font(11), fill=INK2)
d.text((BX1 - 250, BY1 - 34), '第 3 页 / 共 5 页', font=font(11), fill=INK2)

# 关闭键（框外右上）
d.ellipse([W - 54, 12, W - 20, 46], fill=(120, 36, 38, 240), outline=(236, 210, 150, 255), width=2)
d.text((W - 45, 18), 'X', font=font(17), fill=(250, 244, 220, 255))

Image.alpha_composite(plate, ov).save(OUT / 'cabinet_ledger_preview.png')
print('LEDGER_OK')
