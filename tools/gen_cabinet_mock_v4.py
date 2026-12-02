# -*- coding: utf-8 -*-
from PIL import Image, ImageDraw, ImageFont
from pathlib import Path
import os

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / 'docs' / 'mockups'
OUT.mkdir(parents=True, exist_ok=True)

def font(sz):
    for p in ('C:/Windows/Fonts/msyh.ttc', 'C:/Windows/Fonts/simhei.ttf'):
        if os.path.exists(p):
            try:
                return ImageFont.truetype(p, sz)
            except Exception:
                pass
    return ImageFont.load_default()

GOLD = (226, 196, 130, 255); CYAN = (94, 200, 216, 255); ORANGE = (232, 150, 76, 255)
RED = (226, 88, 90, 255); TXT = (238, 242, 232, 255); MUTED = (162, 174, 160, 255); SUB = (126, 138, 126, 255)

# ───────── A. 内阁（不含事件） ─────────
W, H = 1440, 880
plate = Image.open(ROOT / 'GameResources' / 'ui' / 'panels' / 'kingdom_plate_v2.png').convert('RGBA').resize((W, H), Image.LANCZOS)
ov = Image.new('RGBA', (W, H), (0, 0, 0, 0))
d = ImageDraw.Draw(ov, 'RGBA')

d.text((W / 2 - 40, 20), '内 阁', font=font(28), fill=GOLD)
d.ellipse([W - 52, 10, W - 18, 44], fill=(120, 36, 38, 240), outline=(236, 210, 150, 255), width=2)
d.text((W - 43, 16), 'X', font=font(17), fill=(250, 244, 220, 255))

ry = 64
d.rounded_rectangle([74, ry, W - 74, ry + 76], radius=6, fill=(14, 26, 28, 225), outline=(120, 132, 108, 210), width=1)
d.rounded_rectangle([88, ry + 8, 148, ry + 68], radius=6, fill=(38, 32, 24, 245), outline=(226, 196, 130, 220), width=2)
d.ellipse([102, ry + 18, 134, ry + 50], fill=(196, 176, 132, 255))
d.rectangle([106, ry + 46, 130, ry + 62], fill=(120, 96, 60, 255))
d.text((160, ry + 10), '毛竹', font=font(22), fill=GOLD)
d.text((208, ry + 18), '第 18 年 · 在位 12 年 · 军国主义', font=font(13), fill=MUTED)
d.text((160, ry + 42), '国库 12,340 金   ·   稳定度 100   ·   凌国', font=font(13), fill=TXT)
d.text((W - 380, ry + 12), '换国冷却', font=font(12), fill=SUB)
d.text((W - 380, ry + 28), '8 年后可再更换', font=font(14), fill=ORANGE)
d.text((W - 220, ry + 12), '结算', font=font(12), fill=SUB)
d.text((W - 220, ry + 28), '第 12 年 已完成', font=font(14), fill=CYAN)

nx, ny = 74, 156
d.rounded_rectangle([nx, ny, nx + 132, ny + 250], radius=6, fill=(10, 22, 24, 215), outline=(110, 122, 100, 180), width=1)
for i, n in enumerate(['御前', '政策', '法令', '外交', '经济线']):
    y = ny + 10 + i * 46
    on = (i == 0)
    d.rounded_rectangle([nx + 8, y, nx + 124, y + 38], radius=4,
                        fill=(104, 84, 44, 240) if on else (30, 44, 40, 120),
                        outline=(226, 196, 130, 255) if on else (90, 102, 86, 120), width=1)
    d.text((nx + 24, y + 9), n, font=font(16), fill=(250, 238, 198, 255) if on else (150, 162, 150, 255))

def card(x, y, w, h, title, tag=''):
    d.rounded_rectangle([x, y, x + w, y + h], radius=6, fill=(18, 32, 36, 232), outline=(116, 126, 102, 200), width=1)
    d.line([x + 8, y + 1, x + w - 8, y + 1], fill=(226, 196, 130, 150), width=1)
    d.text((x + 14, y + 9), title, font=font(15), fill=GOLD)
    if tag:
        tw = d.textlength(tag, font=font(12))
        d.text((x + w - 14 - tw, y + 11), tag, font=font(12), fill=SUB)

def kv(x, y, w, label, value, col=TXT):
    d.text((x, y), label, font=font(13), fill=MUTED)
    tw = d.textlength(value, font=font(14))
    d.text((x + w - tw, y - 1), value, font=font(14), fill=col)

cx1, cw = 222, 740
rail_x = cx1 + cw + 16
rail_w = W - 74 - rail_x

card(cx1, 156, cw, 130, '收支摘要', '本年')
for i, (n, v, c, s) in enumerate([('收入', '+2,120', CYAN, '较上年 +6%'), ('支出', '-1,308', ORANGE, '较上年 +2%'), ('净额', '+812', GOLD, '连续 3 年为正')]):
    bx = cx1 + 16 + i * 240
    d.rounded_rectangle([bx, 194, bx + 222, 272], radius=5, fill=(36, 52, 52, 200), outline=(120, 130, 108, 150), width=1)
    d.text((bx + 12, 202), n, font=font(12), fill=MUTED)
    d.text((bx + 12, 222), v, font=font(24), fill=c)
    d.text((bx + 12, 252), s, font=font(10), fill=SUB)

card(cx1, 298, cw, 150, '收支构成')
for i, (l, v, c) in enumerate([('税收', '1,420', TXT), ('贸易', '540', TXT), ('垄断', '160', GOLD), ('损耗', '-48', RED)]):
    kv(cx1 + 16, 336 + i * 26, 350, l, v, c)
for i, (l, v, c) in enumerate([('军费', '620', TXT), ('建设', '380', TXT), ('行政', '220', TXT), ('救济', '88', TXT)]):
    kv(cx1 + 390, 336 + i * 26, 330, l, v, c)

card(cx1, 460, cw, 168, '近期史书', '近 4 条')
for i, (yr, t) in enumerate([('第 12 年', '与越国签订通商条约'), ('第 11 年', '颁布庆典法令，稳定度 +4'), ('第 9 年', '认领凌国，继承金库 3,200 金'), ('第 6 年', '麦酒垄断生效，年入 +160')]):
    y = 496 + i * 30
    d.text((cx1 + 18, y), yr, font=font(12), fill=SUB)
    d.text((cx1 + 96, y), t, font=font(13), fill=TXT)

card(cx1, 640, cw, 132, '当前治理', '两步确认')
d.rounded_rectangle([cx1 + 16, 676, cx1 + 250, 712], radius=4, fill=(104, 34, 36, 235), outline=(226, 88, 90, 220), width=1)
d.text((cx1 + 34, 684), '退出国家扮演（需二次确认）', font=font(13), fill=(250, 226, 226, 255))
d.text((cx1 + 16, 722), '退出后金库清零、政策解除，可随时重新认领', font=font(11), fill=SUB)

card(rail_x, 156, rail_w, 210, '朝局')
for i, (l, v, c) in enumerate([('稳定度', '100', GOLD), ('压力', '12', TXT), ('军力', '8 支军团', TXT), ('港口城', '3 座', TXT), ('待决国事', '0 件', SUB)]):
    kv(rail_x + 16, 196 + i * 30, rail_w - 32, l, v, c)
d.text((rail_x + 16, 350), '国事在「朝议」独立窗口中裁决', font=font(10), fill=SUB)

card(rail_x, 382, rail_w, 196, '快捷诏令')
for i, t in enumerate(['召见枢臣', '巡视城防', '颁布庆典', '接见使节']):
    bx = rail_x + 16 + (i % 2) * 178
    by = 420 + (i // 2) * 56
    d.rounded_rectangle([bx, by, bx + 168, by + 44], radius=5, fill=(48, 58, 70, 235), outline=(150, 160, 128, 180), width=1)
    tw = d.textlength(t, font=font(13))
    d.text((bx + (168 - tw) / 2, by + 12), t, font=font(13), fill=TXT)

card(rail_x, 594, rail_w, 178, '史书口径')
for i, t in enumerate(['御前：国事与财政大事', '政策：每次升降档', '法令：诏令与营建', '外交：条约与战和']):
    d.text((rail_x + 18, 632 + i * 30), '· ' + t, font=font(12), fill=MUTED)

Image.alpha_composite(plate, ov).save(OUT / 'cabinet_v4_preview.png')

# ───────── B. 朝议（事件独立窗） ─────────
EW, EH = 760, 860
paper = Image.open(ROOT / 'GameResources' / 'ui' / 'panels' / 'paper_9slice.png').convert('RGBA').resize((EW, EH), Image.LANCZOS)
eov = Image.new('RGBA', (EW, EH), (0, 0, 0, 0))
e = ImageDraw.Draw(eov, 'RGBA')
INK = (44, 40, 34, 255); HEAD = (128, 34, 32, 255); FADE = (104, 98, 88, 255)

e.text((EW / 2 - 62, 18), '朝 议', font=font(26), fill=HEAD)
e.line([40, 58, EW - 40, 58], fill=(96, 90, 80, 220), width=2)

e.text((44, 74), 'AFFAIRS OF STATE · 第 18 年', font=font(11), fill=FADE)
e.text((44, 96), '盐税之争', font=font(28), fill=HEAD)
e.text((44, 136), '凌国 · 第 18 年 · 事件 1 / 3', font=font(12), fill=FADE)

# 族别插图占位
e.rectangle([44, 164, EW - 44, 320], outline=(120, 112, 96, 200), width=1)
for x in range(44, EW - 44, 24):
    e.line([(x, 164), (x, 320)], fill=(140, 132, 112, 90), width=1)
e.text((EW / 2 - 96, 232), '族别插图（事件配图）', font=font(14), fill=FADE)

e.text((44, 340), '沿海盐商联名上书：近年盐课过重，请减盐税。若准，国库本年将少收 120 金；', font=font(13), fill=INK)
e.text((44, 362), '沿海三城的稳定度可回升 6 点，怨恨可降。若驳回，盐商或将罢市，压力 +4。', font=font(13), fill=INK)
e.text((44, 396), '尚有 2 年可裁决，逾期自动驳回。', font=font(12), fill=HEAD)
e.line([44, 424, EW - 44, 424], fill=(96, 90, 80, 200), width=1)

opts = [('准奏 · 减盐税', '国库 -120 金 · 沿海稳定度 +6', True),
        ('折中 · 减半', '国库 -60 金 · 稳定度 +3 · 盐商不满', True),
        ('驳回 · 维持旧制', '压力 +4 · 稳定度 -2 · 盐商罢市风险', False)]
for i, (name, effect, ok) in enumerate(opts):
    y = 444 + i * 104
    e.rounded_rectangle([44, y, EW - 44, y + 92], radius=4,
                        fill=(238, 232, 214, 255) if ok else (226, 220, 204, 255),
                        outline=(150, 140, 120, 255) if ok else (170, 150, 140, 255), width=2)
    e.rectangle([44, y, 52, y + 92], fill=(96, 140, 96, 255) if ok else (150, 96, 96, 255))
    e.text((66, y + 14), name, font=font(17), fill=INK)
    e.text((66, y + 44), effect, font=font(12), fill=FADE)
    if not ok:
        e.text((66, y + 66), '（不可行时置灰并说明原因）', font=font(10), fill=(150, 80, 80, 255))

e.line([44, 760, EW - 44, 760], fill=(96, 90, 80, 200), width=1)
e.text((44, 772), '事件队列', font=font(12), fill=FADE)
for i in range(3):
    x = 110 + i * 62
    e.rounded_rectangle([x, 770, x + 54, 796], radius=3,
                        fill=(196, 188, 168, 255) if i == 0 else (224, 218, 202, 255),
                        outline=(140, 132, 112, 255), width=1)
    e.text((x + 22, 776), str(i + 1), font=font(12), fill=INK if i == 0 else FADE)
e.text((330, 774), '处理完自动跳到下一件；全部处理完窗口自动关闭', font=font(10), fill=FADE)
e.text((EW - 190, 806), '[ 稍后再说 ]  [ 立即裁决 ]', font=font(12), fill=FADE)

Image.alpha_composite(paper, eov).save(OUT / 'event_choice_preview.png')
print('MOCK4_OK')
