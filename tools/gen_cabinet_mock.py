# -*- coding: utf-8 -*-
from PIL import Image, ImageDraw, ImageFont
from pathlib import Path
import os

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / 'docs' / 'mockups'
OUT.mkdir(parents=True, exist_ok=True)
W, H = 1360, 820

def font(sz):
    for p in ('C:/Windows/Fonts/msyh.ttc', 'C:/Windows/Fonts/simhei.ttf'):
        if os.path.exists(p):
            try:
                return ImageFont.truetype(p, sz)
            except Exception:
                pass
    return ImageFont.load_default()

GOLD = (226, 196, 130, 255)
CYAN = (94, 200, 216, 255)
ORANGE = (232, 150, 76, 255)
RED = (226, 88, 90, 255)
TXT = (236, 240, 230, 255)
MUTED = (158, 170, 158, 255)
SUB = (128, 140, 128, 255)

plate = Image.open(ROOT / 'GameResources' / 'ui' / 'panels' / 'kingdom_plate_v2.png').convert('RGBA').resize((W, H), Image.LANCZOS)

def render(page):
    ov = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(ov, 'RGBA')

    d.text((40, 34), '结算中 · 第 12 年', font=font(15), fill=ORANGE)
    d.text((W / 2 - 44, 24), '内 阁', font=font(30), fill=GOLD)
    d.text((W / 2 + 46, 34), '凌国', font=font(18), fill=MUTED)
    d.ellipse([W - 52, 10, W - 18, 44], fill=(120, 36, 38, 240), outline=(236, 210, 150, 255), width=2)
    d.text((W - 43, 16), 'X', font=font(17), fill=(250, 244, 220, 255))

    sy = 76
    d.rounded_rectangle([26, sy, W - 26, sy + 64], radius=6, fill=(12, 24, 26, 225), outline=(120, 132, 108, 210), width=1)
    tiles = [('金库', '12,340 金', '+812 / 年', CYAN), ('人口', '1,204', '从业 812', TXT),
             ('稳定度', '100', '压力 12', TXT), ('国家垄断', '麦酒', '点击切换 >', GOLD), ('换国冷却', '就绪', '可认领', MUTED)]
    tx = 44
    for name, val, sub, col in tiles:
        d.rounded_rectangle([tx, sy + 10, tx + 24, sy + 34], radius=4, fill=(48, 62, 52, 235), outline=(140, 150, 120, 200), width=1)
        d.text((tx + 7, sy + 15), name[0], font=font(12), fill=GOLD)
        d.text((tx + 32, sy + 8), name, font=font(13), fill=MUTED)
        d.text((tx + 32, sy + 24), val, font=font(19), fill=col)
        d.text((tx + 32, sy + 47), sub, font=font(11), fill=SUB)
        tx += 262

    nx, ny = 26, 156
    d.rounded_rectangle([nx, ny, nx + 150, ny + 252], radius=6, fill=(10, 22, 24, 215), outline=(110, 122, 100, 180), width=1)
    for i, n in enumerate(['财政', '政策', '法令', '外交', '经济线']):
        y = ny + 10 + i * 46
        on = (i == page)
        d.rounded_rectangle([nx + 8, y, nx + 142, y + 38], radius=4,
                            fill=(104, 84, 44, 240) if on else (30, 44, 40, 120),
                            outline=(226, 196, 130, 255) if on else (90, 102, 86, 120), width=1)
        d.text((nx + 22, y + 9), n, font=font(16), fill=(250, 238, 198, 255) if on else (150, 162, 150, 255))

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

    cx1, cw = 196, 552
    cx2 = cx1 + cw + 16

    if page == 0:
        card(cx1, 156, cw, 134, '收支摘要', '本年')
        for i, (n, v, c, s) in enumerate([('收入', '+2,120', CYAN, '较上年 +6%'), ('支出', '-1,308', ORANGE, '较上年 +2%'), ('净额', '+812', GOLD, '连续 3 年为正')]):
            bx = cx1 + 16 + i * 176
            d.rounded_rectangle([bx, 194, bx + 158, 272], radius=5, fill=(36, 52, 52, 200), outline=(120, 130, 108, 150), width=1)
            d.text((bx + 12, 202), n, font=font(12), fill=MUTED)
            d.text((bx + 12, 222), v, font=font(24), fill=c)
            d.text((bx + 12, 252), s, font=font(10), fill=SUB)

        card(cx1, 302, cw, 152, '收支构成')
        for i, (l, v, c) in enumerate([('税收', '1,420', TXT), ('贸易', '540', TXT), ('垄断', '160', GOLD), ('损耗', '-48', RED)]):
            kv(cx1 + 16, 340 + i * 26, 250, l, v, c)
        for i, (l, v, c) in enumerate([('军费', '620', TXT), ('建设', '380', TXT), ('行政', '220', TXT), ('救济', '88', TXT)]):
            kv(cx1 + 300, 340 + i * 26, 236, l, v, c)

        card(cx1, 466, cw, 148, '认领国家', 'Top 4')
        for i, (n, g) in enumerate([('凌国', '1,204 金'), ('越国', '986 金'), ('宋国', '812 金'), ('陈国', '640 金')]):
            y = 502 + i * 26
            d.rounded_rectangle([cx1 + 14, y, cx1 + cw - 14, y + 22], radius=3,
                                fill=(255, 255, 255, 16) if i % 2 else (255, 255, 255, 8))
            d.text((cx1 + 24, y + 3), n, font=font(13), fill=TXT)
            tw = d.textlength(g, font=font(13))
            d.text((cx1 + cw - 24 - tw, y + 3), g, font=font(13), fill=GOLD)

        card(cx1, 626, cw, 96, '危险区')
        d.rounded_rectangle([cx1 + 16, 664, cx1 + 268, 700], radius=4, fill=(104, 34, 36, 235), outline=(226, 88, 90, 220), width=1)
        d.text((cx1 + 36, 672), '退出国家扮演（需二次确认）', font=font(13), fill=(250, 226, 226, 255))

        card(cx2, 156, cw, 168, '政策槽位', '3 / 5')
        for i, (n, s) in enumerate([('农本', '第 2 档 · 120/年'), ('重商', '第 1 档 · 90/年'), ('兵役', '第 1 档 · 60/年')]):
            bx = cx2 + 16 + i * 178
            d.rounded_rectangle([bx, 194, bx + 164, 250], radius=5, fill=(92, 74, 38, 235), outline=(226, 196, 130, 220), width=1)
            d.text((bx + 12, 200), n, font=font(15), fill=(250, 238, 198, 255))
            d.text((bx + 12, 222), s, font=font(11), fill=(226, 216, 180, 255))
        d.rounded_rectangle([cx2 + 16 + 3 * 178, 194, cx2 + 16 + 3 * 178 + 42, 250], radius=5, fill=(36, 50, 48, 200), outline=(140, 150, 120, 170), width=1)
        d.text((cx2 + 16 + 3 * 178 + 14, 210), '+', font=font(22), fill=MUTED)
        d.text((cx2 + 16, 262), '稳定度 100 · 本年挪用 0 金', font=font(12), fill=SUB)

        card(cx2, 342, cw, 200, '趋势', '近 40 年')
        pts = [(0, 150), (10, 128), (20, 140), (30, 96), (40, 88), (50, 104), (60, 72), (70, 60), (80, 66), (90, 44)]
        poly = [(cx2 + 30 + p[0] * 5.5, 384 + p[1]) for p in pts]
        d.line(poly, fill=CYAN, width=2)
        for p in poly:
            d.ellipse([p[0] - 2, p[1] - 2, p[0] + 2, p[1] + 2], fill=CYAN)
        d.line([cx2 + 30, 522, cx2 + cw - 30, 522], fill=(120, 130, 108, 190), width=1)
        for i, lab in enumerate(['-40', '-30', '-20', '-10', '今年']):
            d.text((cx2 + 30 + i * 112, 527), lab, font=font(10), fill=SUB)

        card(cx2, 558, cw, 164, '快捷动作')
        for i, (t, bg, fg) in enumerate([('认领一个国家', (52, 92, 62, 235), (238, 246, 226, 255)), ('查看经济线', (48, 58, 70, 235), TXT),
                                        ('外交关系', (48, 58, 70, 235), TXT), ('颁布法令', (48, 58, 70, 235), TXT)]):
            bx = cx2 + 16 + (i % 2) * 270
            by = 596 + (i // 2) * 56
            d.rounded_rectangle([bx, by, bx + 252, by + 44], radius=5, fill=bg, outline=(150, 160, 128, 180), width=1)
            tw = d.textlength(t, font=font(14))
            d.text((bx + (252 - tw) / 2, by + 12), t, font=font(14), fill=fg)
    else:
        card(cx1, 156, cw, 214, '政策槽位', '3 / 5')
        for i, (n, s, c) in enumerate([('农本', '第 2 档 · 120/年', GOLD), ('重商', '第 1 档 · 90/年', GOLD), ('兵役', '第 1 档 · 60/年', GOLD)]):
            y = 196 + i * 46
            d.rounded_rectangle([cx1 + 16, y, cx1 + cw - 16, y + 38], radius=4, fill=(92, 74, 38, 210), outline=(210, 184, 122, 200), width=1)
            d.text((cx1 + 28, y + 10), n, font=font(14), fill=(250, 238, 198, 255))
            d.text((cx1 + 150, y + 11), s, font=font(12), fill=(226, 216, 180, 255))
            d.text((cx1 + cw - 120, y + 11), '升档', font=font(12), fill=CYAN)
            d.text((cx1 + cw - 66, y + 11), '停用', font=font(12), fill=RED)
        d.text((cx1 + 16, 336), '稳定度 100 · 本年挪用 0 金 · 政策上限 5', font=font(12), fill=SUB)
        card(cx1, 386, cw, 150, '可加政策')
        for i, (n, d2) in enumerate([('海贸', '年费 80 · 海运收益 +6%'), ('科举', '年费 120 · 稳定度 +2')]):
            y = 424 + i * 46
            d.rounded_rectangle([cx1 + 16, y, cx1 + cw - 16, y + 38], radius=4, fill=(30, 44, 42, 220), outline=(120, 130, 108, 160), width=1)
            d.text((cx1 + 28, y + 9), n, font=font(14), fill=TXT)
            d.text((cx1 + 96, y + 11), d2, font=font(11), fill=SUB)
            d.text((cx1 + cw - 76, y + 10), '启用', font=font(13), fill=(158, 226, 176, 255))

        card(cx2, 156, cw, 214, '政策效果', '合计')
        for i, (l, v, c) in enumerate([('税收', '+12%', CYAN), ('贸易', '+8%', CYAN), ('军费', '-6%', CYAN), ('稳定度', '+4', GOLD), ('压力', '-10', GOLD)]):
            kv(cx2 + 16, 196 + i * 28, cw - 32, l, v, c)

        card(cx2, 386, cw, 336, '说明')
        for i, t in enumerate(['政策只能升档不能跳档；', '停用不退已缴年费；', '槽位 +1 需先解锁对应科技（已移除）；', '与「法令」共用同一国库。']):
            d.text((cx2 + 18, 424 + i * 30), '· ' + t, font=font(12), fill=MUTED)

    final = Image.alpha_composite(plate, ov)
    final.save(OUT / ('cabinet_v2_preview_%d.png' % page))

render(0)
render(1)
print('MOCK_OK')
